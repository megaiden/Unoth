
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Core;

namespace Behaviors
{
    [System.Flags]
    public enum PlayerMovementLockReason
    {
        None = 0,
        LegacyAction = 1 << 0,
        Webbed = 1 << 1,
        Stunned = 1 << 2,
        Dead = 1 << 3,
        Cutscene = 1 << 4,
        Jump = 1 << 5,
        Map = 1 << 6
    }

    public class PlayerActionsBehaviour : MonoBehaviourPunCallbacks
    {
        [Header("Movement")]
        [SerializeField] public int playerId;
        [SerializeField] public float moveSpeed = 15f;

        [Header("Player Cameras")]
        [SerializeField] public Camera camera;
        [SerializeField] public Camera miniCamera;
        [SerializeField] public GameObject canvas;

        [Header("Legacy References")]
        [SerializeField] public GameObject beltPrefab;
        [SerializeField] public GameObject itemsEquippedUI;

        private static readonly int WalkLeft =
            Animator.StringToHash("walkLeft");

        private static readonly int WalkRight =
            Animator.StringToHash("walkRight");

        private static readonly int WalkUp =
            Animator.StringToHash("walkUp");

        private static readonly int WalkDown =
            Animator.StringToHash("walkDown");

        // Keep the existing Animator parameter spelling.
        private static readonly int IsIdle =
            Animator.StringToHash("isIddle");

        private static readonly int FacingDirectionParameter =
            Animator.StringToHash("facingDirection");

        private Rigidbody playerRigidbody;
        private Animator playerAnimator;

        private Vector3 moveVector;

        private PlayerMovementLockReason movementLocks;
        private PushableObject touchingPushable;
        private PushableObject grippedCube;
        private GameplayInputRouter inputRouter;
        private PlayerActionPresentation actionPresentation;
        private readonly Collider[] gripCandidates = new Collider[24];
        private Vector3 gripFacing;
        private Vector3 lastGripCubePosition;
        private bool gripHadAuthority;
        private bool gripEngaged;
        private float gripRequestedAt;

        public Rigidbody Body => playerRigidbody;
        public Collider BodyCollider { get; private set; }
        public bool IsGripping => gripEngaged;

        public bool IsGrippingCube(PushableObject cube) =>
            gripEngaged && grippedCube == cube;

        public bool IsGloveActionHeld =>
            GetComponent<PlayerInteractor>() != null &&
            GetComponent<PlayerInteractor>().GloveHeld;

        public bool IsActionRecovering =>
            actionPresentation != null &&
            actionPresentation.BlocksNewActions;

        public bool HasActiveGlove =>
            GetComponent<PlayerToolHolder>() != null &&
            GetComponent<PlayerToolHolder>().HasToolType(ToolType.Glove);

        public bool CanManipulate =>
            HasActiveGlove &&
            !IsMovementLocked &&
            (!IsActionRecovering ||
             (actionPresentation != null && actionPresentation.IsUsingLamp)) &&
            (GetComponent<PlayerStatusController>() == null ||
             !GetComponent<PlayerStatusController>().BlocksActions) &&
            (GetComponent<PlayerHealth>() == null ||
             !GetComponent<PlayerHealth>().IsDead);

        private bool IsLocalOwner =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        public Vector3 CurrentMoveDirection => moveVector;

        public Vector3 LastFacingWorldDirection
        {
            get
            {
                switch (lastFacingDirection)
                {
                    case FacingDirection.Up:
                        return Vector3.forward;

                    case FacingDirection.Down:
                        return Vector3.back;

                    case FacingDirection.Left:
                        return Vector3.left;

                    case FacingDirection.Right:
                        return Vector3.right;

                    default:
                        return Vector3.back;
                }
            }
        }

        public void SetMovementLocked(bool locked)
        {
            SetMovementLock(
                PlayerMovementLockReason.LegacyAction,
                locked);
        }

        public void SetMovementLock(
            PlayerMovementLockReason reason,
            bool locked)
        {
            if (reason == PlayerMovementLockReason.None)
                return;

            if (locked)
                movementLocks |= reason;
            else
                movementLocks &= ~reason;

            if (!IsMovementLocked)
                return;

            ReleaseGrip();
            moveVector = Vector3.zero;

            if (actionPresentation == null ||
                !actionPresentation.OwnsVisual)
            {
                currentAnimation = MovementAnimation.Idle;
                ApplyAnimationState(MovementAnimation.Idle);
            }
        }

        public bool IsMovementLocked =>
            movementLocks != PlayerMovementLockReason.None;

        public float StatusMovementMultiplier { get; private set; } = 1f;

        public float EffectiveMovementMultiplier =>
            StatusMovementMultiplier *
            (GetComponent<Unoth.DemoGameplay.Combat.PlayerBowCombat>()
                ?.MovementMultiplier ?? 1f);

        public void SetStatusMovementMultiplier(float multiplier) =>
            StatusMovementMultiplier = Mathf.Clamp(
                multiplier, .05f, 1f);

        public PlayerMovementLockReason ActiveMovementLocks =>
            movementLocks;

        private MovementAnimation currentAnimation =
            MovementAnimation.Unknown;

        private FacingDirection lastFacingDirection =
            FacingDirection.Down;

        private enum MovementAnimation
        {
            Unknown,
            Idle,
            Left,
            Right,
            Up,
            Down
        }

        private enum FacingDirection
        {
            Down = 0,
            Up = 1,
            Left = 2,
            Right = 3
        }

        private void Awake()
        {
            playerRigidbody = GetComponent<Rigidbody>();
            playerAnimator = GetComponent<Animator>();
            BodyCollider = GetComponent<Collider>();
            inputRouter = GetComponent<GameplayInputRouter>();
            actionPresentation = GetComponent<PlayerActionPresentation>();
        }

        private void Start()
        {
            ConfigureNetworkAuthority();

            if (!IsLocalOwner)
            {
                if (camera != null)
                    camera.enabled = false;

                if (miniCamera != null)
                    miniCamera.enabled = false;

                return;
            }

            lastFacingDirection = FacingDirection.Down;
            currentAnimation = MovementAnimation.Idle;

            ApplyAnimationState(MovementAnimation.Idle);
        }

        private void Update()
        {
            if (!IsLocalOwner)
            {
                if (IsGripping)
                    ReleaseGrip();

                return;
            }

            if (IsMovementLocked)
            {
                // Jump owns Rigidbody motion,
                // but still needs current steering.
                if (movementLocks == PlayerMovementLockReason.Jump)
                    ReadMovementInput();
                else
                    moveVector = Vector3.zero;

                return;
            }

            ReadMovementInput();

            if (IsGripping &&
                (!IsGloveActionHeld ||
                 grippedCube == null ||
                 !grippedCube.CanMaintainGrip(this, gripFacing) ||
                 (gripHadAuthority &&
                  !grippedCube.HasControl(this)) ||
                 (!gripHadAuthority &&
                  Time.time - gripRequestedAt > 1.5f)))
            {
                ReleaseGrip();
            }

            if (IsGripping)
                return;

            UpdateMovementAnimation();
        }

        private void FixedUpdate()
        {
            // Consume contacts from the previous physics step.
            bool onStair = stairContact;
            stairContact = false;

            if (!IsLocalOwner || playerRigidbody == null)
                return;

            Vector3 platformStep = Vector3.zero;

            bool canRidePlatform = (movementLocks &
                (PlayerMovementLockReason.Jump |
                 PlayerMovementLockReason.Dead)) == 0;

            // Sinking platforms and elevators use the same
            // local-player transport pattern.
            bool onSinkingCube =
                canRidePlatform &&
                standingSinkingPlatform != null &&
                standingSinkingPlatform.isActiveAndEnabled &&
                Time.fixedTime - lastSinkingContactTime <=
                Time.fixedDeltaTime * 2.1f;

            if (onSinkingCube)
            {
                platformStep =
                    standingSinkingPlatform.FixedStepDelta;
            }
            else
            {
                standingSinkingPlatform = null;
            }

            if (!onSinkingCube &&
                canRidePlatform &&
                standingElevator != null &&
                Time.fixedTime - lastElevatorContactTime <=
                Time.fixedDeltaTime * 2.1f)
            {
                platformStep = standingElevator.FixedStepDelta;
            }
            else if (!onSinkingCube)
            {
                standingElevator = null;
            }

            if (platformStep.y > 0f &&
                playerRigidbody.velocity.y < 0f)
            {
                Vector3 velocity = playerRigidbody.velocity;
                velocity.y = 0f;
                playerRigidbody.velocity = velocity;
            }

            // Locked input must not stop platforms carrying Naika.
            if (IsMovementLocked)
            {
                if ((movementLocks &
                    (PlayerMovementLockReason.Jump |
                     PlayerMovementLockReason.Dead)) == 0 &&
                    platformStep.sqrMagnitude > 0.00000001f)
                {
                    playerRigidbody.MovePosition(
                        playerRigidbody.position + platformStep);
                }

                return;
            }

            if (IsGripping)
            {
                if (grippedCube == null)
                {
                    ReleaseGrip();
                    return;
                }

                if (!CanManipulate || !IsGloveActionHeld)
                {
                    ReleaseGrip();
                    return;
                }

                if (gripHadAuthority &&
                    !grippedCube.HasControl(this))
                {
                    ReleaseGrip();
                    return;
                }

                // Grip owns planar movement.
                playerRigidbody.velocity = new Vector3(
                    0f,
                    playerRigidbody.velocity.y,
                    0f);

                Vector3 cubePosition =
                    grippedCube.GetComponent<Rigidbody>().position;

                float actualSpeed =
                    Vector3.Distance(
                        cubePosition,
                        lastGripCubePosition) /
                    Time.fixedDeltaTime;

                lastGripCubePosition = cubePosition;

                Vector3 moved =
                    grippedCube.TryMoveGripped(
                        this,
                        moveVector,
                        gripFacing,
                        Time.fixedDeltaTime);

                gripHadAuthority |= grippedCube.HasControl(this);

                actionPresentation?.SetGrip(
                    gripFacing,
                    moved == Vector3.zero ? 0f : actualSpeed,
                    Vector3.Dot(moveVector, gripFacing));

                return;
            }

            if (onStair)
            {
                playerRigidbody.velocity = Vector3.zero;

                if (moveVector.sqrMagnitude <= 0.0001f &&
                    playerRigidbody.useGravity)
                {
                    playerRigidbody.AddForce(
                        -Physics.gravity,
                        ForceMode.Acceleration);
                }
            }

            if (moveVector.sqrMagnitude <= 0.0001f)
            {
                if (platformStep.sqrMagnitude > 0.00000001f)
                {
                    playerRigidbody.MovePosition(
                        playerRigidbody.position + platformStep);
                }

                return;
            }

            Vector3 movementDirection = moveVector;

            if (onStair)
            {
                movementDirection =
                    Vector3.ProjectOnPlane(
                        moveVector,
                        stairNormal).normalized *
                    moveVector.magnitude;
            }

            float activeMoveSpeed =
                moveSpeed * EffectiveMovementMultiplier;

            // ---------------------------------------------
            // FIX: WALK ON TOP OF PUSHABLE CUBES
            // ---------------------------------------------
            // A cube blocks Naika only when she walks
            // into its SIDE. Standing ON TOP must not
            // cancel her walking movement.

            Collider pushableCollider =
                touchingPushable != null
                    ? touchingPushable.GetComponent<Collider>()
                    : null;

            if (pushableCollider != null &&
                BodyCollider != null)
            {
                Bounds cubeBounds =
                    pushableCollider.bounds;

                Bounds playerBounds =
                    BodyCollider.bounds;

                // Small penetration tolerance for
                // Unity physics contacts on the top face.
                bool standingOnTop =
                    playerBounds.min.y >=
                    cubeBounds.max.y - 0.12f;

                if (!standingOnTop)
                {
                    Vector3 towardCube =
                        cubeBounds.center -
                        playerBounds.center;

                    towardCube.y = 0f;

                    if (Vector3.Dot(
                        towardCube,
                        movementDirection) > 0f)
                    {
                        // Prevent walking into the side.
                        // The contextual glove still works.
                        return;
                    }
                }
            }

            // Normal movement, including on top of cubes.
            Vector3 targetPosition =
                playerRigidbody.position +
                platformStep +
                movementDirection *
                activeMoveSpeed *
                Time.fixedDeltaTime;

            playerRigidbody.MovePosition(targetPosition);
        }

        public bool TryBeginGrip()
        {
            if (!IsLocalOwner ||
                !CanManipulate ||
                !IsGloveActionHeld ||
                IsGripping)
            {
                return IsGripping;
            }

            PushableObject best = GripTarget;

            if (best == null)
                return false;

            grippedCube = best;
            gripEngaged = true;
            gripHadAuthority = false;
            gripRequestedAt = Time.time;
            gripFacing = LastFacingWorldDirection;

            lastGripCubePosition =
                best.GetComponent<Rigidbody>().position;

            ApplyAnimationState(MovementAnimation.Idle);

            actionPresentation?.SetGrip(gripFacing, 0f);

            return true;
        }

        public PushableObject GripTarget =>
            !CanManipulate
                ? null
                : IsGripping
                    ? (grippedCube != null &&
                       grippedCube.CanMaintainGrip(this, gripFacing)
                        ? grippedCube
                        : null)
                    : FindGripCandidate();

        public bool HasGripOpportunity => GripTarget != null;

        private PushableObject FindGripCandidate()
        {
            if (!CanManipulate || BodyCollider == null)
                return null;

            int count = Physics.OverlapSphereNonAlloc(
                Unoth.DemoGameplay.World.PlanarCollisionProbe
                    .PhysicsBounds(BodyCollider).center,
                3f,
                gripCandidates,
                Physics.AllLayers,
                QueryTriggerInteraction.Ignore);

            PushableObject best = null;
            float nearest = float.MaxValue;

            Vector3 facing = LastFacingWorldDirection;

            for (int i = 0; i < count; i++)
            {
                PushableObject cube =
                    gripCandidates[i].GetComponentInParent<PushableObject>();

                if (cube == null ||
                    !cube.CanGrip(this, facing))
                    continue;

                float distance =
                    (cube.GetComponent<Rigidbody>().position -
                     Body.position).sqrMagnitude;

                if (distance < nearest)
                {
                    nearest = distance;
                    best = cube;
                }
            }

            return best;
        }

        public void ReleaseGrip()
        {
            if (gripEngaged &&
                playerRigidbody != null &&
                !playerRigidbody.isKinematic)
            {
                playerRigidbody.velocity = new Vector3(
                    0f,
                    playerRigidbody.velocity.y,
                    0f);
            }

            if (grippedCube != null)
                grippedCube.ReleaseControl(this);

            grippedCube = null;
            gripEngaged = false;
            gripHadAuthority = false;

            actionPresentation?.EndGrip();

            currentAnimation = MovementAnimation.Unknown;
        }

        public override void OnDisable()
        {
            stairContact = false;
            standingElevator = null;
            standingSinkingPlatform = null;

            ReleaseGrip();

            base.OnDisable();
        }

        public override void OnLeftRoom()
        {
            ReleaseGrip();
            base.OnLeftRoom();
        }

        public override void OnDisconnected(
            Photon.Realtime.DisconnectCause cause)
        {
            ReleaseGrip();
            base.OnDisconnected(cause);
        }

        private void OnCollisionEnter(Collision collision)
        {
            CacheElevatorContact(collision);
            CacheSinkingPlatformContact(collision);
            CacheStairContact(collision);
            CachePushableFromCollision(collision);
        }

        private void OnCollisionStay(Collision collision)
        {
            CacheElevatorContact(collision);
            CacheSinkingPlatformContact(collision);
            CacheStairContact(collision);
            CachePushableFromCollision(collision);
        }

        private void OnCollisionExit(Collision collision)
        {
            if (collision != null &&
                standingElevator != null &&
                collision.collider.GetComponentInParent
                    <Unoth.DemoGameplay.Dungeon.DungeonPitElevator>()
                    == standingElevator)
            {
                standingElevator = null;
            }

            if (collision != null &&
                standingSinkingPlatform != null &&
                collision.collider.GetComponentInParent
                    <Unoth.DemoGameplay.Dungeon.WeightSinkingPlatform>()
                    == standingSinkingPlatform)
            {
                standingSinkingPlatform = null;
            }

            if (touchingPushable == null ||
                collision == null)
                return;

            PushableObject exitedPushable =
                collision.collider.GetComponentInParent<PushableObject>();

            if (exitedPushable == touchingPushable)
                touchingPushable = null;
        }

        private bool stairContact;
        private Vector3 stairNormal;

        private Unoth.DemoGameplay.Dungeon.DungeonPitElevator
            standingElevator;

        private float lastElevatorContactTime;

        private Unoth.DemoGameplay.Dungeon.WeightSinkingPlatform
            standingSinkingPlatform;

        private float lastSinkingContactTime;

        private void CacheElevatorContact(Collision collision)
        {
            if (!IsLocalOwner ||
                collision == null ||
                IsGripping ||
                (movementLocks &
                (PlayerMovementLockReason.Jump |
                 PlayerMovementLockReason.Dead)) != 0)
                return;

            var elevator =
                collision.collider.GetComponentInParent<
                    Unoth.DemoGameplay.Dungeon.DungeonPitElevator>();

            if (elevator == null)
                return;

            for (int i = 0; i < collision.contactCount; i++)
            {
                if (collision.GetContact(i).normal.y < .55f)
                    continue;

                standingElevator = elevator;
                lastElevatorContactTime = Time.fixedTime;
                break;
            }
        }

        private void CacheSinkingPlatformContact(Collision collision)
        {
            if (!IsLocalOwner ||
                collision == null ||
                IsGripping ||
                (movementLocks &
                (PlayerMovementLockReason.Jump |
                 PlayerMovementLockReason.Dead)) != 0)
                return;

            var platform =
                collision.collider.GetComponentInParent<
                    Unoth.DemoGameplay.Dungeon.WeightSinkingPlatform>();

            if (platform == null ||
                !platform.isActiveAndEnabled)
                return;

            for (int i = 0; i < collision.contactCount; i++)
            {
                if (collision.GetContact(i).normal.y < .55f)
                    continue;

                standingSinkingPlatform = platform;
                lastSinkingContactTime = Time.fixedTime;
                break;
            }
        }

        private void CacheStairContact(Collision collision)
        {
            if (!IsLocalOwner ||
                IsMovementLocked ||
                IsGripping ||
                !collision.collider.TryGetComponent<
                    Unoth.DemoGameplay.World.StairWalkSurface>(out _))
                return;

            for (int i = 0; i < collision.contactCount; i++)
            {
                Vector3 normal = collision.GetContact(i).normal;

                if (normal.y < 0.65f ||
                    normal.y > 0.95f)
                    continue;

                stairNormal = normal;
                stairContact = true;
                break;
            }
        }

        private void CachePushableFromCollision(Collision collision)
        {
            if (collision == null)
                return;

            PushableObject pushable = null;

            if (collision.rigidbody != null)
            {
                pushable =
                    collision.rigidbody.GetComponent<PushableObject>();
            }

            if (pushable == null)
            {
                pushable =
                    collision.collider.GetComponentInParent<PushableObject>();
            }

            if (pushable != null)
                touchingPushable = pushable;
        }

        private void ConfigureNetworkAuthority()
        {
            if (playerRigidbody == null)
                return;

            playerRigidbody.constraints =
                RigidbodyConstraints.FreezeRotationX |
                RigidbodyConstraints.FreezeRotationY |
                RigidbodyConstraints.FreezeRotationZ;

            bool ownsPlayer =
                !PhotonNetwork.InRoom || photonView.IsMine;

            if (ownsPlayer)
            {
                playerRigidbody.isKinematic = false;
                playerRigidbody.useGravity = true;

                playerRigidbody.interpolation =
                    RigidbodyInterpolation.Interpolate;

                playerRigidbody.collisionDetectionMode =
                    CollisionDetectionMode.ContinuousDynamic;
            }
            else
            {
                playerRigidbody.isKinematic = true;
                playerRigidbody.useGravity = false;

                playerRigidbody.interpolation =
                    RigidbodyInterpolation.None;

                playerRigidbody.collisionDetectionMode =
                    CollisionDetectionMode.Discrete;
            }
        }

        public void ReadMovementInput()
        {
            moveVector = new Vector3(
                Input.GetAxisRaw("Horizontal"),
                0f,
                Input.GetAxisRaw("Vertical"));

            if (moveVector.sqrMagnitude > 1f)
                moveVector.Normalize();
        }

        private void UpdateMovementAnimation()
        {
            MovementAnimation nextAnimation;

            if (moveVector.sqrMagnitude <= 0.0001f)
            {
                nextAnimation = MovementAnimation.Idle;
            }
            else if (Mathf.Abs(moveVector.x) >
                     Mathf.Abs(moveVector.z))
            {
                if (moveVector.x > 0f)
                {
                    nextAnimation = MovementAnimation.Right;
                    lastFacingDirection = FacingDirection.Right;
                }
                else
                {
                    nextAnimation = MovementAnimation.Left;
                    lastFacingDirection = FacingDirection.Left;
                }
            }
            else
            {
                if (moveVector.z > 0f)
                {
                    nextAnimation = MovementAnimation.Up;
                    lastFacingDirection = FacingDirection.Up;
                }
                else
                {
                    nextAnimation = MovementAnimation.Down;
                    lastFacingDirection = FacingDirection.Down;
                }
            }

            if (nextAnimation == currentAnimation)
                return;

            currentAnimation = nextAnimation;
            ApplyAnimationState(nextAnimation);
        }

        private void ApplyAnimationState(MovementAnimation animation)
        {
            if (playerAnimator == null)
                return;

            bool isIdle =
                animation == MovementAnimation.Idle;

            playerAnimator.SetInteger(
                FacingDirectionParameter,
                (int)lastFacingDirection);

            playerAnimator.SetBool(IsIdle, isIdle);

            playerAnimator.SetBool(
                WalkLeft,
                animation == MovementAnimation.Left);

            playerAnimator.SetBool(
                WalkRight,
                animation == MovementAnimation.Right);

            playerAnimator.SetBool(
                WalkUp,
                animation == MovementAnimation.Up);

            playerAnimator.SetBool(
                WalkDown,
                animation == MovementAnimation.Down);
        }
    }
}
