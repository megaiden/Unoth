using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Combat
{
    [RequireComponent(typeof(PhotonView))]
    public class PlayerArrowProjectile : MonoBehaviourPun, IPunInstantiateMagicCallback
    {
        [SerializeField] private SpriteRenderer arrowRenderer;
        [SerializeField] private float radius=.055f;
        [SerializeField] private float lifetime=4f;
        private Vector3 origin,direction;
        private float speed;
        private float damage, hitstun, protection;
        public float Hitstun => hitstun;
        private int source;
        private double launched;
        private bool initialized,impacted;
        private float screenAngle;
        public Vector3 Direction=>direction;
        public float Speed=>speed;
        public float Damage=>damage;
        private bool Authority=>!PhotonNetwork.InRoom||PhotonNetwork.IsMasterClient;
        private double Now=>PhotonNetwork.InRoom?PhotonNetwork.Time:Time.timeAsDouble;
        public void OnPhotonInstantiate(PhotonMessageInfo info) { Initialize(photonView.InstantiationData); }
        public void Initialize(object[] data)
        {
            if(initialized||data==null||(data.Length!=6 && data.Length!=8))return;
            origin=(Vector3)data[0];direction=((Vector3)data[1]).normalized;speed=(float)data[2];damage=(float)data[3];source=(int)data[4];launched=(double)data[5];
            if(data.Length==8){hitstun=(float)data[6];protection=(float)data[7];}
            transform.position=origin;initialized=true;
        }
        private bool Valid(Collider c)
        {
            if(c==null||c.transform.IsChildOf(transform)||c.GetComponentInParent<PlayerHealth>()!=null)return false;
            // Other projectiles, loot and puzzle sensors do not absorb arrows.
            return !c.isTrigger;
        }
        private void Update()
        {
            if(!initialized||impacted)return;
            float age=Mathf.Max(0,(float)(Now-launched));
            Vector3 next=origin+direction*(speed*age),step=next-transform.position;
            if(Authority)
            {
                Collider closest=null;float distance=float.MaxValue;
                foreach(var c in Physics.OverlapSphere(transform.position,radius,~0,QueryTriggerInteraction.Ignore))
                    if(Valid(c)){closest=c;distance=0;break;}
                if(step.sqrMagnitude>0)
                    foreach(var hit in Physics.SphereCastAll(transform.position,radius,step.normalized,step.magnitude,~0,QueryTriggerInteraction.Ignore))
                        if(Valid(hit.collider)&&hit.distance<distance){closest=hit.collider;distance=hit.distance;}
                if(closest!=null){transform.position+=step.normalized*distance;Impact(closest);return;}
                if(age>=lifetime){Finish();return;}
            }
            transform.position=next;
        }
        private void Impact(Collider hit)
        {
            if(impacted||!Authority)return;
            impacted=true;
            // Existing health gate includes the BattleShip protected/vulnerable states.
            var enemy=hit.GetComponentInParent<NetworkHealth>();
            if(enemy!=null&&!enemy.IsDead)enemy.MasterTakeBowDamage(damage,hitstun,protection);
            Finish();
        }
        private void Finish()
        {
            impacted=true;
            if(PhotonNetwork.InRoom&&photonView.ViewID!=0)PhotonNetwork.Destroy(gameObject);else Destroy(gameObject);
        }
        private void LateUpdate()
        {
            if(arrowRenderer==null||!initialized)return;
            Camera cam=PlayerTargetRegistry.LocalGameplayCamera;if(cam==null)return;
            Vector3 a=cam.WorldToScreenPoint(transform.position),b=cam.WorldToScreenPoint(transform.position+direction);
            Vector2 delta=new Vector2(b.x-a.x,b.y-a.y);
            if(delta.sqrMagnitude>.0001f)screenAngle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
            arrowRenderer.transform.rotation=cam.transform.rotation*Quaternion.Euler(0,0,screenAngle);
        }
    }
}
