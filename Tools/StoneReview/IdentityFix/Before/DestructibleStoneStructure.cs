using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Audio;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace Unoth.DemoGameplay.Combat
{
    // Opt-in structural target. Sword swing deduplication remains owned by PlayerSwordCombat.
    [DisallowMultipleComponent]
    public sealed class DestructibleStoneStructure : MonoBehaviourPunCallbacks, ISwordDamageable
    {
        [SerializeField] private string structureId = "";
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
        private Material[][] originalMaterials, damageMaterials;
        private AudioSource audioSource;
        private Bounds localBounds;
        public int CurrentHealth => health;
        public int DamageStage => health <= 0 ? 4 : Mathf.Clamp(Mathf.CeilToInt(4f * (maxStructuralHealth-health)/maxStructuralHealth),0,3);
        public int PresentedImpactCount { get; private set; }
        public bool IsDestroyed => health <= 0;
        public int DamageTargetId => GetInstanceID();
        public Transform DamageTransform => transform;
        public Object DamageDebugContext => this;
        public string DamageDisplayName => name;
        private string StateKey => "stone:" + structureId;
        private bool Authority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake()
        {
            health = maxStructuralHealth;
            if (stoneRenderers == null || stoneRenderers.Length == 0) stoneRenderers = GetComponentsInChildren<MeshRenderer>(true);
            if (blockingColliders == null || blockingColliders.Length == 0) blockingColliders = GetComponentsInChildren<Collider>(true);
            if (lodGroup == null) lodGroup = GetComponent<LODGroup>();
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
        }

        private void Start() { RestoreRoomState(); }
        public override void OnJoinedRoom() { RestoreRoomState(); }
        public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient) { RestoreRoomState(); }
        private void RestoreRoomState()
        {
            if(PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(StateKey,out var state)) ApplySnapshot(state,false);
        }
        public override void OnRoomPropertiesUpdate(Hashtable changed)
        {
            if(changed.TryGetValue(StateKey,out var state)) ApplySnapshot(state,true);
        }
        private void ApplySnapshot(object state,bool feedback)
        {
            var data=state as object[];
            if(data==null || data.Length!=6 || !(data[0] is int) || !(data[1] is int)) return;
            int nextRevision=(int)data[1];
            if(nextRevision<=revision)return;
            health=Mathf.Clamp((int)data[0],0,maxStructuralHealth); revision=nextRevision;
            ApplyVisualState();
            if(feedback) PresentImpact((int)data[2],new Vector3((float)data[3],(float)data[4],(float)data[5]));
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
            if(PhotonNetwork.InRoom && string.IsNullOrEmpty(structureId)) { Debug.LogError("Stone structure needs a unique scene ID.",this); return; }
            health=Mathf.Max(0,health-amount);revision++;
            ApplyVisualState(); PresentImpact(kind,point);
            // Room-owned state survives the attacking actor/master leaving. No per-frame networking.
            if(PhotonNetwork.InRoom) PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable {
                [StateKey]=new object[]{health,revision,kind,point.x,point.y,point.z}
            });
        }

        private void ApplyVisualState()
        {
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
                    material.SetMatrix("_StoneWorldToLocal",transform.worldToLocalMatrix);
                    material.SetVector("_StoneBoundsMin",localBounds.min);
                    material.SetVector("_StoneBoundsSize",localBounds.size);
                }
            }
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
