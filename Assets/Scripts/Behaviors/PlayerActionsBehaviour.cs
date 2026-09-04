using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Interactables;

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
        Cutscene = 1 << 4
    }

    public class PlayerActionsBehaviour : MonoBehaviourPunCallbacks
    {
        [Header("Movement")]
        [SerializeField] public int playerId;
        [SerializeField] public float moveSpeed = 15f;

        [Header("Pushing")]
        [Min(0.05f)]
        [SerializeField] private float pushMoveSpeed = 1.1f;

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

        // Se conserva el nombre mal escrito porque as� est� creado
        // actualmente en tu Animator.
        private static readonly int IsIdle =
            Animator.StringToHash("isIddle");

        private static readonly int FacingDirectionParameter =
            Animator.StringToHash("facingDirection");

        private Rigidbody playerRigidbody;
        private Animator playerAnimator;

        private Vector3 moveVector;

        private PlayerMovementLockReason movementLocks;
        private PushableObject touchingPushable;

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
            SetMovementLock(PlayerMovementLockReason.LegacyAction, locked);
        }

        public void SetMovementLock(PlayerMovementLockReason reason, bool locked)
        {
            if (reason == PlayerMovementLockReason.None)
                return;

            if (locked)
                movementLocks |= reason;
            else
                movementLocks &= ~reason;

            if (!IsMovementLocked)
                return;

            moveVector = Vector3.zero;
            currentAnimation = MovementAnimation.Idle;
            ApplyAnimationState(MovementAnimation.Idle);
        }

        public bool IsMovementLocked => movementLocks != PlayerMovementLockReason.None;
        public PlayerMovementLockReason ActiveMovementLocks => movementLocks;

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
        }

        private void Start()
        {
            ConfigureNetworkAuthority();

            if (!photonView.IsMine)
            {
                if (camera != null)
                    camera.enabled = false;

                if (miniCamera != null)
                    miniCamera.enabled = false;

                return;
            }

            // El personaje comienza quieto mirando hacia abajo.
            lastFacingDirection = FacingDirection.Down;
            currentAnimation = MovementAnimation.Idle;

            ApplyAnimationState(MovementAnimation.Idle);
        }

        private void Update()
        {
            if (!photonView.IsMine)
                return;

            if (IsMovementLocked)
            {
                moveVector = Vector3.zero;
                return;
            }

            ReadMovementInput();
            UpdateMovementAnimation();
        }

        private void FixedUpdate()
        {
            if (!photonView.IsMine || playerRigidbody == null)
                return;

            if (IsMovementLocked)
                return;

            if (moveVector.sqrMagnitude <= 0.0001f)
                return;

            Vector3 movementDirection = moveVector;
            float activeMoveSpeed = moveSpeed;

            if (
                touchingPushable != null &&
                touchingPushable.TryPush(
                    this,
                    moveVector,
                    Time.fixedDeltaTime,
                    out Vector3 pushDirection
                )
            )
            {
                movementDirection = pushDirection;
                activeMoveSpeed = pushMoveSpeed;
            }

            Vector3 targetPosition =
                playerRigidbody.position +
                movementDirection * activeMoveSpeed * Time.fixedDeltaTime;

            playerRigidbody.MovePosition(targetPosition);
        }


        private void OnCollisionEnter(Collision collision)
        {
            CachePushableFromCollision(collision);
        }

        private void OnCollisionStay(Collision collision)
        {
            CachePushableFromCollision(collision);
        }

        private void OnCollisionExit(Collision collision)
        {
            if (touchingPushable == null || collision == null)
                return;

            PushableObject exitedPushable =
                collision.collider.GetComponentInParent<PushableObject>();

            if (exitedPushable == touchingPushable)
                touchingPushable = null;
        }

        private void CachePushableFromCollision(Collision collision)
        {
            if (collision == null)
                return;

            PushableObject pushable = null;

            if (collision.rigidbody != null)
                pushable = collision.rigidbody.GetComponent<PushableObject>();

            if (pushable == null)
                pushable = collision.collider.GetComponentInParent<PushableObject>();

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
                // The player controlled on this computer uses real physics.
                playerRigidbody.isKinematic = false;
                playerRigidbody.useGravity = true;

                playerRigidbody.interpolation =
                    RigidbodyInterpolation.Interpolate;

                playerRigidbody.collisionDetectionMode =
                    CollisionDetectionMode.ContinuousDynamic;
            }
            else
            {
                // Remote copies are positioned by PhotonTransformViewClassic.
                playerRigidbody.isKinematic = true;
                playerRigidbody.useGravity = false;

                playerRigidbody.interpolation =
                    RigidbodyInterpolation.None;

                playerRigidbody.collisionDetectionMode =
                    CollisionDetectionMode.Discrete;
            }
        }

        private void ReadMovementInput()
        {
            moveVector = new Vector3(
                Input.GetAxisRaw("Horizontal"),
                0f,
                Input.GetAxisRaw("Vertical")
            );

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
            else if (
                Mathf.Abs(moveVector.x) >
                Mathf.Abs(moveVector.z)
            )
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

            // Siempre conserva la �ltima direcci�n v�lida.
            playerAnimator.SetInteger(
                FacingDirectionParameter,
                (int)lastFacingDirection
            );

            playerAnimator.SetBool(IsIdle, isIdle);

            // Al estar en idle, todas las variables walk quedan apagadas.
            playerAnimator.SetBool(
                WalkLeft,
                animation == MovementAnimation.Left
            );

            playerAnimator.SetBool(
                WalkRight,
                animation == MovementAnimation.Right
            );

            playerAnimator.SetBool(
                WalkUp,
                animation == MovementAnimation.Up
            );

            playerAnimator.SetBool(
                WalkDown,
                animation == MovementAnimation.Down
            );
        }
    }
}
