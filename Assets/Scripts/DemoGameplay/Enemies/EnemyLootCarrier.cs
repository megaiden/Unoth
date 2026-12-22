using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Tools;

namespace Unoth.DemoGameplay.Enemies
{
    [DisallowMultipleComponent]
    public sealed class EnemyLootCarrier : MonoBehaviourPunCallbacks
    {
        [SerializeField,Range(0,1)] private float bonusMaxHealth=.35f;
        [SerializeField,Range(0,1)] private float bonusSpeed=.2f;
        private NetworkHealth health;
        private EnemyAIController enemy;
        private int baseHealth;
        private bool empowered;
        private LineRenderer ring,accent,activation;
        private Material auraMaterial;
        private float activatedAt;
        public string LifeId {get;private set;}
        public int LootCount {get;private set;}
        public bool IsEmpowered => empowered;
        public float SpeedMultiplier => empowered?1+bonusSpeed:1;
        public bool CanSteal => isActiveAndEnabled&&enemy!=null&&enemy.IsAlive&&health!=null&&!health.IsDead&&(!PhotonNetwork.InRoom||photonView.ViewID>0);

        public override void OnEnable(){base.OnEnable();LifeId=System.Guid.NewGuid().ToString("N");if(health!=null)PublishLife();}
        void Start(){health=GetComponent<NetworkHealth>();enemy=GetComponent<EnemyAIController>();baseHealth=health.MaxHealth;health.Died+=ReleaseAll;PublishLife();RefreshLoot();}
        public override void OnJoinedRoom(){LifeId=System.Guid.NewGuid().ToString("N");PublishLife();}
        public override void OnMasterClientSwitched(Photon.Realtime.Player master){PublishLife();}
        void PublishLife(){
            if(!PhotonNetwork.InRoom||!PhotonNetwork.IsMasterClient||photonView.ViewID==0)return;
            PhotonNetwork.RemoveBufferedRPCs(photonView.ViewID,nameof(RPC_EnemyLife));
            photonView.RPC(nameof(RPC_EnemyLife),RpcTarget.OthersBuffered,LifeId);
        }
        [PunRPC] void RPC_EnemyLife(string value,PhotonMessageInfo info){if(info.Sender.IsMasterClient)LifeId=value;}
        void Update(){RefreshLoot();}
        public void RefreshLoot()
        {
            if(health==null)return;
            int count=0;foreach(var pickup in ToolPickup.ActivePickups)if(pickup!=null&&pickup.IsEnemyCarried&&pickup.Carrier==this)count++;
            LootCount=count;bool active=count>0&&!health.IsDead;
            if(active==empowered)return;
            empowered=active;
            health.SetCarrierMaximum(active?baseHealth*(1+bonusMaxHealth):baseHealth);
            if(active&&ring==null)CreateAura();
            if(active)activatedAt=Time.time;
            if(ring!=null)ring.enabled=active;if(accent!=null)accent.enabled=active;
            if(activation!=null)activation.enabled=active;
        }
        public void ReleaseAll()
        {
            if(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient)return;
            var items=new List<ToolPickup>();foreach(var pickup in ToolPickup.ActivePickups)if(pickup!=null&&pickup.Carrier==this)items.Add(pickup);
            foreach(var pickup in items)pickup.MasterReleaseFromCarrier();RefreshLoot();
        }
        public override void OnDisable(){ReleaseAll();base.OnDisable();}
        void OnDestroy(){if(health!=null)health.Died-=ReleaseAll;if(auraMaterial!=null)Destroy(auraMaterial);}
        void CreateAura()
        {
            auraMaterial=new Material(Shader.Find("Sprites/Default")){hideFlags=HideFlags.DontSave};
            ring=MakeRing("StolenEquipmentAura",new Color(.7f,.3f,1,.7f),.58f,.045f);
            accent=MakeRing("StolenEquipmentGold",new Color(1,.76f,.22f,.9f),.64f,.025f);
            activation=MakeRing("TheftActivationPulse",new Color(.9f,.55f,1,.9f),.2f,.08f);
        }
        LineRenderer MakeRing(string label,Color color,float radius,float width)
        {
            var obj=new GameObject(label);obj.transform.SetParent(transform,false);
            var line=obj.AddComponent<LineRenderer>();line.sharedMaterial=auraMaterial;line.useWorldSpace=true;line.loop=true;
            line.positionCount=32;line.startWidth=line.endWidth=width;line.startColor=line.endColor=color;line.sortingOrder=5;
            return line;
        }
        void LateUpdate()
        {
            if(!empowered||ring==null)return;
            float pulse=1+Mathf.Sin(Time.time*3)*.035f;
            float burst=Mathf.Clamp01((Time.time-activatedAt)/.65f);
            activation.enabled=burst<1;activation.startColor=activation.endColor=new Color(.9f,.55f,1,1-burst);
            for(int i=0;i<32;i++){
                float a=i*Mathf.PI*2/32;
                var direction=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                ring.SetPosition(i,transform.position+Vector3.up*.12f+direction*.58f*pulse);
                accent.SetPosition(i,transform.position+Vector3.up*.14f+direction*.66f*pulse);
                activation.SetPosition(i,transform.position+Vector3.up*(.15f+.6f*burst)+direction*Mathf.Lerp(.2f,1.05f,burst));
            }
        }
    }
}
