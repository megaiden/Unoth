using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    public enum DemonChargePhase { Protected, Anticipation, Charging, Impact, Vulnerable, Recovery, Dead }

    [RequireComponent(typeof(NetworkHealth),typeof(Rigidbody))]
    public class SpikesDemonCharge : MonoBehaviourPun, IPunObservable
    {
        [Min(1f)] [SerializeField] private float chargeSpeed = 8f;
        [Min(.1f)] [SerializeField] private float windup = .7f;
        [Min(.1f)] [SerializeField] private float chargeCooldown = 4f;
        [Min(.2f)] [SerializeField] private float maximumChargeTime = 2f;
        [Min(.1f)] [SerializeField] private float vulnerableDuration = 2.75f;
        [Min(.05f)] [SerializeField] private float impactDuration = .3f;
        [Min(.05f)] [SerializeField] private float recoveryDuration = .45f;
        [Min(1)] [SerializeField] private int contactDamage = 2;
        [SerializeField] private GameObject weakPointVisual;
        [SerializeField] private LayerMask wallLayers = 18433;
        [SerializeField] private AudioClip impactSound;
        [SerializeField] private UnityEngine.Audio.AudioMixerGroup impactMixerGroup;
        private AudioSource impactAudio;
        private DemonChargePhase lastPresentedPhase;

        private NetworkHealth health;
        private EnemyAIController ai;
        private Rigidbody body;
        private EnemySpriteAnimator frameAnimator;
        private Vector3 chargeDirection = Vector3.back;
        private double nextCharge, phaseStarted, phaseEnds;
        private DemonChargePhase phase;
        private bool hadAuthority;
        private SpikesWeakPointDamageable weakPointReceiver;
        private DizzyStarsPresentation dizzyStars;
        private readonly HashSet<int> contactedPlayers = new HashSet<int>();
        private bool HasAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;
        public DemonChargePhase Phase => phase;
        public bool ControlsMovement => phase != DemonChargePhase.Protected;
        public bool IsVulnerable => phase == DemonChargePhase.Vulnerable && !health.IsDead;

        private void Awake()
        {
            health=GetComponent<NetworkHealth>();ai=GetComponent<EnemyAIController>();body=GetComponent<Rigidbody>();
            hadAuthority=HasAuthority;
            frameAnimator=GetComponentInChildren<EnemySpriteAnimator>(true);
            weakPointReceiver=GetComponentInChildren<SpikesWeakPointDamageable>(true);
            dizzyStars=GetComponent<DizzyStarsPresentation>();
            if(dizzyStars==null)dizzyStars=gameObject.AddComponent<DizzyStarsPresentation>();
            dizzyStars.SetHeight(1.45f);
            // Real solver contacts, including thin walls, decide wall impacts.
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            health.Died+=EnterDeath;
            impactAudio=gameObject.AddComponent<AudioSource>();impactAudio.playOnAwake=false;
            impactAudio.spatialBlend=1f;impactAudio.outputAudioMixerGroup=impactMixerGroup;
        }

        private void EnterDeath()
        {
            if(phase==DemonChargePhase.Dead)return;
            phase=DemonChargePhase.Dead;phaseStarted=EnemySpriteAnimator.Clock;
            phaseEnds=0;nextCharge=double.MaxValue;
            if(body!=null)body.velocity=Vector3.zero;
            ApplyPhase();
        }
        private void OnDestroy(){if(health!=null)health.Died-=EnterDeath;}

        public void ConfigureRuntime(GameObject weakPoint)
        {
            weakPointVisual=weakPoint;
            weakPointReceiver=weakPoint!=null?weakPoint.GetComponent<SpikesWeakPointDamageable>():null;
            // Authored exposed-core frames provide the visual; retain the real receiver.
            if(ai!=null&&ai.UsesAuthoredSprites&&weakPoint!=null)
            {
                foreach(var renderer in weakPoint.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
            }
        }

        private void Start(){ConfigureRuntime(weakPointVisual);ApplyPhase();}

        private void Update()
        {
            if(health.IsDead)
            {
                EnterDeath();
                return;
            }
            if(!HasAuthority){hadAuthority=false;return;}
            // Health's damage gate is local, so a promoted master must rebuild
            // it from the received phase without restarting the phase clock.
            if(!hadAuthority){hadAuthority=true;ApplyPhase();}
            double now=EnemySpriteAnimator.Clock;
            if(phase==DemonChargePhase.Anticipation&&ai!=null&&ai.State==EnemyAIState.Hurt)
            {SetPhase(DemonChargePhase.Recovery,recoveryDuration);return;}
            if(phase==DemonChargePhase.Protected)
            {
                PlayerHealth target=ai!=null?ai.CurrentTarget:null;
                if(target==null||target.IsDead||now<nextCharge)return;
                chargeDirection=target.transform.position-transform.position;chargeDirection.y=0;
                chargeDirection=chargeDirection.sqrMagnitude>.001f?chargeDirection.normalized:Vector3.back;
                contactedPlayers.Clear();
                SetPhase(DemonChargePhase.Anticipation,windup);
            }
            else if(now>=phaseEnds)
            {
                switch(phase)
                {
                    case DemonChargePhase.Anticipation:SetPhase(DemonChargePhase.Charging,maximumChargeTime);break;
                    case DemonChargePhase.Charging:SetPhase(DemonChargePhase.Recovery,recoveryDuration);break;
                    case DemonChargePhase.Impact:SetPhase(DemonChargePhase.Vulnerable,vulnerableDuration);break;
                    case DemonChargePhase.Vulnerable:SetPhase(DemonChargePhase.Recovery,recoveryDuration);break;
                    case DemonChargePhase.Recovery:
                        nextCharge=now+chargeCooldown;SetPhase(DemonChargePhase.Protected,0);break;
                }
            }
        }

        private void FixedUpdate()
        {
            if(!HasAuthority||health.IsDead)return;
            if(phase==DemonChargePhase.Charging)
            {
                if(ai!=null&&!ai.SupportsExternalStep(body.position+chargeDirection*chargeSpeed*Time.fixedDeltaTime))
                {SetPhase(DemonChargePhase.Recovery,recoveryDuration);return;}
                body.velocity=chargeDirection*chargeSpeed + Vector3.up*body.velocity.y;
            }
            else if(ControlsMovement)StopPlanarMotion();
        }

        private void SetPhase(DemonChargePhase value,float duration)
        {
            phase=value;phaseStarted=EnemySpriteAnimator.Clock;phaseEnds=phaseStarted+duration;
            StopPlanarMotion();
            ApplyPhase();
        }

        private void StopPlanarMotion(){if(body!=null)body.velocity=new Vector3(0,body.velocity.y,0);}

        private void OnCollisionEnter(Collision collision)=>HandleContact(collision);
        private void OnCollisionStay(Collision collision)=>HandleContact(collision);
        private void HandleContact(Collision collision)
        {
            if(!HasAuthority||phase!=DemonChargePhase.Charging||health.IsDead||collision==null)return;
            var player=collision.collider.GetComponentInParent<PlayerHealth>();
            if(player!=null)
            {
                var view=player.GetComponent<PhotonView>();
                int id=view!=null&&view.ViewID!=0?view.ViewID:player.GetInstanceID();
                if(contactedPlayers.Add(id))player.MasterTakeDamage(contactDamage,GetComponent<EnemyAIController>());
                return; // characters never open the armor
            }
            var door=collision.collider.GetComponentInParent<Unoth.DemoGameplay.Dungeon.ChargeBreakableDoor>();
            bool breakableDoor=door!=null&&door.CanReceiveCharge(collision.collider);
            var stone=collision.collider.GetComponentInParent<DestructibleStoneStructure>();
            bool breakableStone=stone!=null&&stone.CanReceiveCharge(collision.collider);
            if(!breakableDoor&&!breakableStone&&collision.collider.GetComponentInParent<NetworkHealth>()!=null)return;
            if(collision.collider.isTrigger||(!breakableDoor&&!breakableStone&&(wallLayers.value&(1<<collision.gameObject.layer))==0))return;
            for(int i=0;i<collision.contactCount;i++)
            {
                Vector3 normal=collision.GetContact(i).normal;
                if(Mathf.Abs(normal.y)<.7f&&Vector3.Dot(chargeDirection,normal)<-.45f)
                {
                    // Consume Charging before damage/collider callbacks can reenter.
                    SetPhase(DemonChargePhase.Impact,impactDuration);
                    if(breakableDoor)door.MasterChargeImpact(collision.collider,contactDamage);
                    if(breakableStone)stone.MasterChargeImpact(collision.collider,collision.GetContact(i).point);
                    return;
                }
            }
        }

        private void ApplyPhase()
        {
            bool exposed=IsVulnerable;
            if(HasAuthority&&!health.IsDead)health.MasterSetDamageable(exposed);
            if(weakPointVisual!=null)weakPointVisual.SetActive(exposed);
            if(weakPointReceiver!=null)weakPointReceiver.SetVulnerable(exposed);
            if(dizzyStars!=null)dizzyStars.SetVisible(exposed);
            if(phase==DemonChargePhase.Impact&&lastPresentedPhase!=phase&&impactSound!=null)
                impactAudio.PlayOneShot(impactSound);
            lastPresentedPhase=phase;
            Present(frameAnimator);
        }

        public bool Present(EnemySpriteAnimator driver)
        {
            if(driver==null||phase==DemonChargePhase.Protected||health.IsDead)return false;
            EnemySpriteAction action=phase==DemonChargePhase.Anticipation?EnemySpriteAction.Anticipation:
                phase==DemonChargePhase.Charging?EnemySpriteAction.Charge:
                phase==DemonChargePhase.Impact?EnemySpriteAction.WallImpact:
                phase==DemonChargePhase.Vulnerable?EnemySpriteAction.Vulnerable:EnemySpriteAction.Recovery;
            driver.PresentAction(action,new Vector2(chargeDirection.x,chargeDirection.z),phaseStarted);
            return true;
        }

        private void OnDisable()
        {
            if(body!=null&&HasAuthority)body.velocity=Vector3.zero;
            if(weakPointReceiver!=null)weakPointReceiver.SetVulnerable(false);
            if(weakPointVisual!=null)weakPointVisual.SetActive(false);
            if(dizzyStars!=null)dizzyStars.SetVisible(false);
            if(health!=null&&HasAuthority&&!health.IsDead)
            {
                health.MasterSetDamageable(false);phase=DemonChargePhase.Protected;
                phaseEnds=0;nextCharge=EnemySpriteAnimator.Clock+chargeCooldown;
            }
        }

        public void OnPhotonSerializeView(PhotonStream stream,PhotonMessageInfo info)
        {
            if(stream.IsWriting)
            {
                stream.SendNext((int)phase);stream.SendNext(chargeDirection);
                stream.SendNext(phaseStarted);stream.SendNext(phaseEnds);stream.SendNext(nextCharge);
                var hitIds=new int[contactedPlayers.Count];contactedPlayers.CopyTo(hitIds);stream.SendNext(hitIds);
            }
            else
            {
                phase=(DemonChargePhase)(int)stream.ReceiveNext();chargeDirection=(Vector3)stream.ReceiveNext();
                phaseStarted=(double)stream.ReceiveNext();phaseEnds=(double)stream.ReceiveNext();nextCharge=(double)stream.ReceiveNext();
                contactedPlayers.Clear();foreach(int id in (int[])stream.ReceiveNext())contactedPlayers.Add(id);
                if(health.IsDead){EnterDeath();return;}
                ApplyPhase();
                Present(GetComponentInChildren<EnemySpriteAnimator>(true));
            }
        }
    }
}
