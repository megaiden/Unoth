using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Audio;

namespace Unoth.DemoGameplay.Combat
{
    // Opt-in structural target. Sword swing deduplication remains owned by PlayerSwordCombat.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public sealed class DestructibleStoneStructure : MonoBehaviourPunCallbacks, ISwordDamageable
    {
        [Min(1)] [SerializeField] private int maxStructuralHealth = 4;
        [Min(1)] [SerializeField] private int swordStructuralDamage = 1;
        [Min(1)] [SerializeField] private int bossChargeDamage = 2;
        [SerializeField] private Shader crackShader;
        [SerializeField] private Renderer[] stoneRenderers;
        [SerializeField] private Collider[] blockingColliders;
        [SerializeField] private LODGroup lodGroup;
        [SerializeField] private AudioMixerGroup fxMixer;
        [SerializeField] private AudioClip[] stoneHits;
        [SerializeField] private AudioClip[] stoneFractures;
        [SerializeField] private AudioClip stoneCollapse;
        [SerializeField] private AudioClip bossImpact;
        [Range(0,1)] [SerializeField] private float soundVolume = .7f;
        [Min(.2f)] [SerializeField] private float debrisLifetime = 2.8f;
        private int health, revision;
        private bool initialized;
        private Material[][] originalMaterials, damageMaterials;
        private AudioSource audioSource;
        private Bounds localBounds;
        private Matrix4x4 crackProjection;
        public int CurrentHealth => health;
        public int DamageStage => health <= 0 ? 4 : Mathf.Clamp(Mathf.CeilToInt(4f * (maxStructuralHealth-health)/maxStructuralHealth),0,3);
        public int PresentedImpactCount { get; private set; }
        public bool IsDestroyed => health <= 0;
        public int DamageTargetId => photonView.ViewID != 0 ? photonView.ViewID : GetInstanceID();
        public Transform DamageTransform => transform;
        public Object DamageDebugContext => this;
        public string DamageDisplayName => name;
        private bool Authority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake()
        {
            health = maxStructuralHealth;
            RepairLocalReferences();
            originalMaterials = new Material[stoneRenderers.Length][];
            damageMaterials = new Material[stoneRenderers.Length][];
            bool first = true;
            for (int i=0;i<stoneRenderers.Length;i++)
            {
                originalMaterials[i] = stoneRenderers[i].sharedMaterials;
                var filter = stoneRenderers[i].GetComponent<MeshFilter>();
                if(filter == null || filter.sharedMesh == null) continue;
                Bounds b = filter.sharedMesh.bounds;
                for(int corner=0;corner<8;corner++)
                {
                    Vector3 p=b.center+Vector3.Scale(b.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1));
                    p=transform.InverseTransformPoint(filter.transform.TransformPoint(p));
                    if(first){localBounds=new Bounds(p,Vector3.zero);first=false;}else localBounds.Encapsulate(p);
                }
            }
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake=false; audioSource.spatialBlend=1; audioSource.rolloffMode=AudioRolloffMode.Logarithmic;
            audioSource.minDistance=3; audioSource.maxDistance=28; audioSource.outputAudioMixerGroup=fxMixer;
            audioSource.volume=soundVolume;
            initialized=true;
        }

        private void OnValidate() { RepairLocalReferences(); }
        private void RepairLocalReferences()
        {
            // Prefab Apply can clear references that previously pointed to scene-only objects.
            // Rebind only invalid arrays, always to this instance's own hierarchy.
            if(stoneRenderers==null || stoneRenderers.Length==0 || System.Array.Exists(stoneRenderers,r=>r==null || !r.transform.IsChildOf(transform)))
                stoneRenderers=GetComponentsInChildren<MeshRenderer>(true);
            if(blockingColliders==null || blockingColliders.Length==0 || System.Array.Exists(blockingColliders,c=>c==null || !c.transform.IsChildOf(transform)))
                blockingColliders=GetComponentsInChildren<Collider>(true);
            if(lodGroup==null || !lodGroup.transform.IsChildOf(transform))lodGroup=GetComponent<LODGroup>();
        }
        private void Start() { RequestCurrentState(); }
        public override void OnEnable() { base.OnEnable(); if(initialized)RequestCurrentState(); }
        public override void OnJoinedRoom() { RequestCurrentState(); }
        private void RequestCurrentState()
        {
            if(PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient && photonView.ViewID!=0)
                photonView.RPC(nameof(RPC_RequestStoneState),RpcTarget.MasterClient);
        }
        public override void OnPlayerEnteredRoom(Photon.Realtime.Player player)
        {
            if(PhotonNetwork.IsMasterClient && photonView.ViewID!=0) SendSnapshot(player);
        }
        public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
        {
            // Each peer already holds the last reliable state. The promoted master publishes it;
            // snapshots are silent and cannot replay collapse/audio or reset surviving stones.
            if(PhotonNetwork.IsMasterClient && photonView.ViewID!=0)
                photonView.RPC(nameof(RPC_StoneState),RpcTarget.Others,health,revision,-1,Vector3.zero);
        }
        private void SendSnapshot(Photon.Realtime.Player player)
        {
            photonView.RPC(nameof(RPC_StoneState),player,health,revision,-1,Vector3.zero);
        }
        [PunRPC] private void RPC_RequestStoneState(PhotonMessageInfo info)
        {
            if(PhotonNetwork.IsMasterClient && info.Sender!=null)SendSnapshot(info.Sender);
        }
        [PunRPC] private void RPC_StoneState(int nextHealth,int nextRevision,int kind,Vector3 point,PhotonMessageInfo info)
        {
            if(info.Sender!=PhotonNetwork.MasterClient || nextRevision<=revision)return;
            health=Mathf.Clamp(nextHealth,0,maxStructuralHealth);revision=nextRevision;
            ApplyVisualState();
            if(kind>=0)PresentImpact(kind,point);
        }

        public bool CanReceiveCharge(Collider contact) => enabled && !IsDestroyed && contact!=null && contact.enabled && !contact.isTrigger && System.Array.IndexOf(blockingColliders,contact)>=0;
        public void MasterChargeImpact(Collider contact,Vector3 point)
        {
            if(CanReceiveCharge(contact)) Damage(bossChargeDamage,1,point);
        }
        public void MasterTakeDamage(int damage) { if(damage>0) MasterSwordImpact(transform.TransformPoint(localBounds.center)); }
        public void MasterSwordImpact(Vector3 point) { Damage(swordStructuralDamage,0,point); }
        private void Damage(int amount,int kind,Vector3 point)
        {
            if(!Authority || !enabled || IsDestroyed || amount<=0) return;
            if(PhotonNetwork.InRoom && photonView.ViewID==0) { Debug.LogError("Stone PhotonView has no scene identity. Save the scene with PUN enabled.",this); return; }
            health=Mathf.Max(0,health-amount);revision++;
            ApplyVisualState(); PresentImpact(kind,point);
            // One reliable message per damage event. Joining peers request a silent snapshot,
            // so there is no buffered RPC history to grow or vanish with the old master.
            if(PhotonNetwork.InRoom)photonView.RPC(nameof(RPC_StoneState),RpcTarget.Others,health,revision,kind,point);
        }

        private void ApplyVisualState()
        {
            crackProjection=transform.worldToLocalMatrix;
            foreach(var c in blockingColliders) if(c!=null)c.enabled=!IsDestroyed;
            if(lodGroup!=null)lodGroup.enabled=!IsDestroyed;
            for(int i=0;i<stoneRenderers.Length;i++)
            {
                var renderer=stoneRenderers[i]; if(renderer==null)continue;
                if(IsDestroyed){renderer.enabled=false;continue;}
                if(DamageStage==0)continue;
                if(damageMaterials[i]==null)
                {
                    damageMaterials[i]=new Material[originalMaterials[i].Length];
                    for(int j=0;j<damageMaterials[i].Length;j++)
                    {
                        var material=new Material(originalMaterials[i][j]);
                        material.shader=crackShader;
                        damageMaterials[i][j]=material;
                    }
                    renderer.sharedMaterials=damageMaterials[i];
                }
                foreach(var material in damageMaterials[i])
                {
                    material.SetFloat("_DamageStage",DamageStage);
                    material.SetMatrix("_StoneWorldToLocal",crackProjection);
                    material.SetVector("_StoneBoundsMin",localBounds.min);
                    material.SetVector("_StoneBoundsSize",localBounds.size);
                }
            }
        }
        private void LateUpdate()
        {
            // Keep the existing root-space cracks attached when an already damaged stone falls.
            // This updates presentation only; no Rigidbody, collider or network operations.
            if(IsDestroyed || DamageStage==0 || damageMaterials==null)return;
            var matrix=transform.worldToLocalMatrix;if(matrix==crackProjection)return;
            crackProjection=matrix;
            foreach(var group in damageMaterials)if(group!=null)foreach(var material in group)
                material.SetMatrix("_StoneWorldToLocal",matrix);
        }
        private void PresentImpact(int kind,Vector3 point)
        {
            PresentedImpactCount++;
            audioSource.pitch=1f + ((revision*17%7)-3)*.012f;
            AudioClip main=IsDestroyed?stoneCollapse:kind==1?bossImpact:Pick(stoneHits);
            if(main!=null)audioSource.PlayOneShot(main,1);
            if(!IsDestroyed && DamageStage>=2)
            {
                var fracture=Pick(stoneFractures);if(fracture!=null)audioSource.PlayOneShot(fracture,.5f);
            }
            StoneImpactDebris.Spawn(transform,localBounds,point,IsDestroyed,DamageStage,
                originalMaterials.Length>0&&originalMaterials[0].Length>0?originalMaterials[0][0]:null,debrisLifetime);
        }
        private AudioClip Pick(AudioClip[] clips) => clips!=null && clips.Length>0 ? clips[revision%clips.Length] : null;
        private void OnDestroy()
        {
            if(damageMaterials!=null)foreach(var group in damageMaterials)if(group!=null)foreach(var m in group)if(m!=null)Destroy(m);
        }
    }
}
