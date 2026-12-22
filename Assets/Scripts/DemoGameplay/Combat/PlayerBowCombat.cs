using Behaviors;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.EventSystems;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Combat
{
    [DisallowMultipleComponent]
    public class PlayerBowCombat : MonoBehaviourPunCallbacks, IPunObservable, IOnPhotonViewOwnerChange, IOnPhotonViewControllerChange
    {
        [SerializeField] private PlayerToolHolder inventory;
        [SerializeField] private PlayerActionsBehaviour movement;
        [SerializeField] private GameplayInputRouter input;
        [SerializeField] private PlayerActionPresentation presentation;
        [SerializeField] private PlayerHealth health;
        [SerializeField] private PlayerStatusController statuses;
        [Header("Charge and projectile")]
        [Min(.1f)] [SerializeField] private float maximumCharge = 1.35f;
        [SerializeField] private Vector2 arrowSpeed = new Vector2(8,18);
        [SerializeField] private PlayerSwordCombat swordReference;
        [Tooltip("Fractions of the configured standard Sword hit; maximum is capped at one quarter.")]
        [SerializeField] private Vector2 swordDamageFraction = new Vector2(.10f,.25f);
        [Header("Arrow hit reaction")]
        [SerializeField] private Vector2 hitstunDuration = new Vector2(.10f,.22f);
        [Min(0f)] [SerializeField] private float hitstunReapplicationProtection = .65f;
        public float HitstunAtCharge(float charge) => Mathf.Lerp(Mathf.Max(0,hitstunDuration.x), Mathf.Max(0,hitstunDuration.y), Mathf.Clamp01(charge));
        [Min(.05f)] [SerializeField] private float recovery = .45f;
        [Min(.05f)] [SerializeField] private float fireInterval = .90f;
        [Range(.05f,1)] [SerializeField] private float chargingMovement = .50f;
        [SerializeField] private string projectileResource = "Prefabs/Enemies/Projectiles/PlayerArrow";
        [Tooltip("World offsets from body center: Down, Up, Left, Right; unaffected by sprite tilt.")]
        [SerializeField] private Vector3[] bowSockets = { new Vector3(.08f,.1f,-.5f), new Vector3(-.08f,.1f,.5f), new Vector3(-.5f,.1f,.06f), new Vector3(.5f,.1f,.06f) };
        [Header("Existing authored Naika art: Down, Up, Left, Right")]
        [SerializeField] private AnimationClip[] idle = new AnimationClip[4];
        [SerializeField] private AnimationClip[] walk = new AnimationClip[4];
        [SerializeField] private AnimationClip[] draw = new AnimationClip[4];
        [SerializeField] private AnimationClip[] hold = new AnimationClip[4];
        [SerializeField] private AnimationClip[] release = new AnimationClip[4];
        [SerializeField] private AnimationClip[] recover = new AnimationClip[4];
        public enum BowState { Ready, Drawing, Holding, Releasing, Recovery }
        public BowState State { get; private set; }
        public Vector3 Aim { get; private set; } = Vector3.back;
        public bool IsCharging => State == BowState.Drawing || State == BowState.Holding;
        public bool IsBusy => IsCharging || State == BowState.Releasing || State == BowState.Recovery;
        public float Charge => IsCharging ? Mathf.Clamp01((float)(Now - beganAt) / maximumCharge) : 0;
        public bool IsCarried => inventory != null && inventory.HasToolType(ToolType.Bow);
        private int CarriedPickupIdentity => IsCarried ? inventory.GetPickupViewIdAtSlot(inventory.FindSlotContainingTool(ToolType.Bow)) : int.MinValue;
        public bool IsEquipped => inventory != null && inventory.SelectedTool == ToolType.Bow;
        public bool CanPresent => isActiveAndEnabled && IsCarried && (IsEquipped || IsBusy) && health != null && !health.IsDead &&
            (GetComponent<PlayerSwordCombat>() == null || !GetComponent<PlayerSwordCombat>().IsAttacking);
        public int Facing => IsBusy ? AimFacing : locomotionFacing;
        private int AimFacing => Mathf.Abs(Aim.x) > Mathf.Abs(Aim.z) ? (Aim.x < 0 ? 2 : 3) : (Aim.z > 0 ? 1 : 0);
        public Vector3 Socket => BodyCenter + bowSockets[AimFacing];
        private Vector3 BodyCenter => movement.BodyCollider != null ? movement.BodyCollider.bounds.center : transform.position;
        private double Now => PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
        private bool Owner => !PhotonNetwork.InRoom || photonView.IsMine;
        private bool Authority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;
        private double beganAt, releasedAt, masterBegan, masterCooldown, nextLocalRelease;
        private int sequence, masterSequence, lastConsumedSequence, pickupIdentity = int.MinValue;
        private bool wasHeld, armedInput = true, focused = true, masterDrawing;
        private Vector3 previousPosition;
        private float walkPhase;
        private bool walking;
        private int locomotionFacing;
        public int ShotsSpawned { get; private set; }
        public bool CanStart => CanContinue && State == BowState.Ready && Now>=nextLocalRelease && (!Owner || focused);
        public float MovementMultiplier => !isActiveAndEnabled || !IsCarried || health == null || health.IsDead ||
            (swordReference != null && swordReference.IsAttacking) || (presentation != null && presentation.IsUsingLamp) ||
            (movement != null && movement.IsGripping) ? 1 : IsCharging ? chargingMovement : 1;

        public float DamageAtCharge(float charge)
        {
            float maximum = Mathf.Clamp(swordDamageFraction.y, 0f, 0.30f);
            float minimum = Mathf.Clamp(swordDamageFraction.x, 0f, maximum);

            return (swordReference != null ? swordReference.StandardDamage : 0)
                * Mathf.Lerp(minimum, maximum, Mathf.Clamp01(charge));
        }

        private bool CanContinue => IsCarried && health != null && !health.IsDead &&
            (statuses == null || (!statuses.BlocksActions && !statuses.IsWebbed)) && movement != null && !movement.IsMovementLocked && !movement.IsGripping &&
            (presentation == null || !presentation.HasTransientPose) &&
            (GetComponent<PlayerSwordCombat>() == null || !GetComponent<PlayerSwordCombat>().IsAttacking);

        private void Awake()
        {
            if (inventory == null) inventory = GetComponent<PlayerToolHolder>();
            if (movement == null) movement = GetComponent<PlayerActionsBehaviour>();
            if (input == null) input = GetComponent<GameplayInputRouter>();
            if (presentation == null) presentation = GetComponent<PlayerActionPresentation>();
            if (health == null) health = GetComponent<PlayerHealth>();
            if (statuses == null) statuses = GetComponent<PlayerStatusController>();
            if (swordReference == null) swordReference = GetComponent<PlayerSwordCombat>();
            previousPosition = transform.position;
        }
        private void Update()
        {
            if (inventory == null) return;
            int identity = CarriedPickupIdentity;
            if (identity != pickupIdentity) { CancelCharge(); pickupIdentity = identity; armedInput = false; }
            if (!CanContinue || (Owner && !focused)) { CancelCharge(); armedInput = false; }
            if (Authority && (!CanContinue || (masterDrawing && Now-masterBegan > maximumCharge+30))) masterDrawing = false;
            if (IsCharging && Charge >= 1) State = BowState.Holding;
            if (State == BowState.Releasing && Now-releasedAt >= .12) State = BowState.Recovery;
            if (State == BowState.Recovery && Now-releasedAt >= recovery) State = BowState.Ready;
            Vector3 delta = transform.position-previousPosition; delta.y=0;
            if (Owner)
            {
                Vector3 direction = movement.CurrentMoveDirection;
                walking = direction.sqrMagnitude > .01f;
                if (walking) UpdateLocomotionFacing(direction);
            }
            if (delta.sqrMagnitude>.00001f) walkPhase += delta.magnitude * .23f;
            previousPosition=transform.position;
            if (!Owner || input == null || !focused) return;
            bool held=input.ReadBowHeld();
            if (IsCharging) UpdateAim();
            ProcessBowButton(held,input.CurrentDevice == InputDeviceFamily.KeyboardMouse && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject());
        }
        // Shared edge processing for mouse and normalized RT/R2. Kept separate
        // from hardware polling so deterministic input tests exercise real edges.
        public void ProcessBowButton(bool held,bool pointerOverUI=false)
        {
            if(!Owner||!focused)return;
            if(input != null && input.CarriedActionHasPriority) { InterruptForAction();wasHeld=held;return; }
            if(!held)armedInput=true;
            if(held&&!wasHeld&&armedInput&&CanStart&&!pointerOverUI && BeginDraw() && input!=null)UpdateAim();
            if(!held&&wasHeld&&IsCharging)ReleaseShot();
            wasHeld=held;
        }
        private void UpdateLocomotionFacing(Vector3 direction)
        {
            float x=Mathf.Abs(direction.x), z=Mathf.Abs(direction.z);
            // Keep the previous dominant axis around diagonals to avoid flicker.
            bool horizontal = x>z*1.1f || (x>=z/1.1f && locomotionFacing>=2);
            locomotionFacing = horizontal ? (direction.x<0 ? 2 : 3) : (direction.z>0 ? 1 : 0);
        }
        public void AimFromStick(Vector2 stick)
        {
            if(stick.sqrMagnitude>.04f)SetAim(new Vector3(stick.x,0,stick.y));
        }
        private void UpdateAim()
        {
            if (input.CurrentDevice != InputDeviceFamily.KeyboardMouse)
            {
                Vector2 stick=input.ReadBowAim();
                AimFromStick(stick);
                return;
            }
            Camera cam=movement.camera;
            if (cam != null) AimAtScreen(cam,Input.mousePosition);
        }
        public void AimAtScreen(Camera cam, Vector2 point)
        {
            if (!Owner || cam == null) return;
            Ray ray=cam.ScreenPointToRay(point);
            // Prefer an actual enemy surface; ground projection is at muzzle height,
            // so clicking the floor never sends ordinary arrows into the floor.
            RaycastHit[] hits=Physics.RaycastAll(ray,150,~0,QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform)) continue;
                var target=hit.collider.GetComponentInParent<NetworkHealth>();
                if (target != null && !target.IsDead) { AimAtPoint(hit.point); return; }
                if (!hit.collider.isTrigger) break;
            }
            Plane plane=new Plane(Vector3.up,new Vector3(0,Socket.y,0));
            if (plane.Raycast(ray,out float distance)) AimAtPoint(ray.GetPoint(distance));
        }
        private void AimAtPoint(Vector3 point)
        {
            SetAim(point-BodyCenter); // Choose the new facing's socket first.
            SetAim(point-Socket);
        }
        public void SetAim(Vector3 direction)
        {
            if (!Owner || !Finite(direction) || new Vector2(direction.x,direction.z).sqrMagnitude < .0001f) return;
            Aim=direction.normalized;
        }
        public bool BeginDraw()
        {
            if (!Owner || !CanStart) return false;
            beganAt=Now; sequence++; State=BowState.Drawing;
            if (PhotonNetwork.InRoom) photonView.RPC(nameof(RPC_BeginDraw),RpcTarget.MasterClient,sequence,beganAt);
            else AcceptDraw(sequence,beganAt);
            return true;
        }
        private void AcceptDraw(int seq,double start)
        {
            if (!Authority || !CanContinue || seq<=lastConsumedSequence || seq<=masterSequence || Now<masterCooldown) return;
            masterSequence=seq; masterBegan=System.Math.Max(Now-.2,System.Math.Min(Now,start)); masterDrawing=true;
        }
        [PunRPC] private void RPC_BeginDraw(int seq,double start,PhotonMessageInfo info)
        { if (info.Sender==photonView.Owner && !double.IsNaN(start) && !double.IsInfinity(start)) AcceptDraw(seq,start); }
        public bool ReleaseShot()
        {
            if (!Owner || !IsCharging) return false;
            if (!CanContinue || Now<nextLocalRelease) { CancelCharge(); return false; }
            float held=(float)(Now-beganAt);
            State=BowState.Releasing; releasedAt=Now;
            nextLocalRelease=Now+Mathf.Max(fireInterval,recovery);
            // The first release sprite and authoritative spawn describe one release,
            // even for a tap shorter than the full draw animation.
            if (PhotonNetwork.InRoom) photonView.RPC(nameof(RPC_ReleaseBow),RpcTarget.MasterClient,sequence,Aim,held);
            else AcceptRelease(sequence,Aim,held);
            return true;
        }
        [PunRPC] private void RPC_ReleaseBow(int seq,Vector3 aim,float held,PhotonMessageInfo info)
        { if (info.Sender==photonView.Owner) AcceptRelease(seq,aim,held); }
        private void AcceptRelease(int seq,Vector3 aim,float held)
        {
            if (!Authority || !CanContinue || !masterDrawing || seq!=masterSequence || seq<=lastConsumedSequence || Now<masterCooldown ||
                !Finite(aim) || aim.sqrMagnitude<.01f || float.IsNaN(held) || float.IsInfinity(held)) return;
            masterDrawing=false;lastConsumedSequence=seq;masterCooldown=Now+Mathf.Max(fireInterval,recovery);
            float charge=Mathf.Clamp01(Mathf.Min(Mathf.Max(0,held),(float)(Now-masterBegan)+.15f)/maximumCharge);
            float speed=Mathf.Lerp(arrowSpeed.x,arrowSpeed.y,charge);
            float damage=DamageAtCharge(charge);
            aim.Normalize(); int f=Mathf.Abs(aim.x)>Mathf.Abs(aim.z)?(aim.x<0?2:3):(aim.z>0?1:0);
            Vector3 origin=BodyCenter+bowSockets[f];
            // Never spawn through a thin wall between the body and bow socket.
            foreach(var hit in Physics.RaycastAll(BodyCenter,origin-BodyCenter,(origin-BodyCenter).magnitude,~0,QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<PlayerHealth>()==null)
                { origin=hit.point-aim*.05f; break; }
            object[] data={origin,aim,speed,damage,photonView.ViewID,Now,HitstunAtCharge(charge),Mathf.Max(0,hitstunReapplicationProtection)};
            GameObject arrow=PhotonNetwork.InRoom ? PhotonNetwork.InstantiateRoomObject(projectileResource,origin,Quaternion.identity,0,data) :
                Instantiate(Resources.Load<GameObject>(projectileResource),origin,Quaternion.identity);
            arrow.GetComponent<PlayerArrowProjectile>().Initialize(data); ShotsSpawned++;
        }
        public void CancelCharge()
        {
            bool send=IsCharging;
            State=BowState.Ready;
            if (Authority) masterDrawing=false;
            if (send && Owner && PhotonNetwork.InRoom && photonView.ViewID!=0)
                photonView.RPC(nameof(RPC_CancelBow),RpcTarget.MasterClient,sequence);
        }
        public void OnEquipmentChanged()
        {
            CancelCharge();
            pickupIdentity=CarriedPickupIdentity;
            armedInput=false;
        }
        public void InterruptForAction() { CancelCharge();armedInput=false; }
        [PunRPC] private void RPC_CancelBow(int seq,PhotonMessageInfo info)
        { if (Authority && info.Sender==photonView.Owner && seq==masterSequence) masterDrawing=false; }
        private void OnApplicationFocus(bool value) { focused=value;if(!value){CancelCharge();armedInput=false;} }
        private void OnApplicationPause(bool value) { if(value){CancelCharge();armedInput=false;} }
        public override void OnEnable() { base.OnEnable();photonView.AddCallbackTarget(this); }
        public override void OnDisable() { CancelCharge();photonView.RemoveCallbackTarget(this);base.OnDisable(); }
        public void OnOwnerChange(Photon.Realtime.Player owner,Photon.Realtime.Player previous) { OnEquipmentChanged(); }
        public void OnControllerChange(Photon.Realtime.Player controller,Photon.Realtime.Player previous) { OnEquipmentChanged(); }
        public override void OnMasterClientSwitched(Photon.Realtime.Player player) { CancelCharge();armedInput=false; }
        public override void OnLeftRoom() { CancelCharge(); }
        public void SampleVisual(GameObject target)
        {
            AnimationClip[] clips=idle;float time=0;
            switch(State)
            {
                case BowState.Drawing: clips=draw;time=Mathf.Min((float)(Now-beganAt),.35f);break;
                case BowState.Holding: clips=hold;break;
                case BowState.Releasing: clips=release;time=(float)(Now-releasedAt);break;
                case BowState.Recovery: clips=recover;time=(float)(Now-releasedAt)-.12f;break;
                default:
                    if(walking) { clips=walk;time=walkPhase; }
                    break;
            }
            AnimationClip clip=clips[Facing];
            if(clip!=null)clip.SampleAnimation(target,clips==walk?Mathf.Repeat(time,clip.length):Mathf.Min(time,Mathf.Max(0,clip.length-.001f)));
        }
        private static bool Finite(Vector3 v) => !float.IsNaN(v.x)&&!float.IsNaN(v.y)&&!float.IsNaN(v.z)&&!float.IsInfinity(v.x)&&!float.IsInfinity(v.y)&&!float.IsInfinity(v.z);
        public void OnPhotonSerializeView(PhotonStream stream,PhotonMessageInfo info)
        {
            if(stream.IsWriting){stream.SendNext((byte)State);stream.SendNext(Aim);stream.SendNext(beganAt);stream.SendNext(releasedAt);stream.SendNext(walkPhase);stream.SendNext(locomotionFacing);stream.SendNext(walking);}
            else {
                byte state=(byte)stream.ReceiveNext();Vector3 aim=(Vector3)stream.ReceiveNext();double begin=(double)stream.ReceiveNext(),released=(double)stream.ReceiveNext();float phase=(float)stream.ReceiveNext();int moveFacing=(int)stream.ReceiveNext();bool moving=(bool)stream.ReceiveNext();
                if(info.Sender!=photonView.Owner||!Finite(aim)||state>(byte)BowState.Recovery||moveFacing<0||moveFacing>3)return;
                State=(BowState)state;Aim=aim;beganAt=begin;releasedAt=released;walkPhase=phase;locomotionFacing=moveFacing;walking=moving;
            }
        }
    }
}
