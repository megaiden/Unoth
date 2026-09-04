using Behaviors;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;

namespace Unoth.DemoGameplay.Player
{
    [RequireComponent(typeof(Rigidbody))]
    public class PlayerJumpAbility : MonoBehaviourPun
    {
        [Header("Input")]
        [SerializeField] private KeyCode jumpKey = KeyCode.Space;

        [Header("Zelda-style Jump")]
        [Min(0.1f)]
        [SerializeField] private float jumpDistance = 2.25f;

        [Min(0.1f)]
        [SerializeField] private float jumpHeight = 1.2f;

        [Min(0f)]
        [SerializeField] private float jumpCooldown = 0.15f;

        [Tooltip("Safety timeout so controls can never remain locked forever.")]
        [Min(0.5f)]
        [SerializeField] private float maximumJumpStateTime = 2.5f;

        [Header("Ground Detection")]
        [Tooltip("Include floors, platforms and stairs. Exclude Player, Pickups and Interactable triggers.")]
        [SerializeField] private LayerMask groundLayers = ~0;

        [Min(0.02f)]
        [SerializeField] private float groundCheckDistance = 0.18f;

        [Range(0f, 1f)]
        [SerializeField] private float minimumGroundNormalY = 0.45f;

        [Header("Optional Hard Block Protection")]
        [Tooltip("Optional. Put closed doors and walls on layers included here. Leave Nothing to rely only on Rigidbody collisions.")]
        [SerializeField] private LayerMask hardBlockLayers;

        [Tooltip("Checks the intended horizontal jump path before takeoff.")]
        [SerializeField] private bool rejectJumpWhenPathIsBlocked = true;

        [Header("References")]
        [SerializeField] private Rigidbody playerRigidbody;
        [SerializeField] private Collider bodyCollider;
        [SerializeField] private PlayerActionsBehaviour movementController;
        [SerializeField] private PlayerToolHolder toolHolder;
        [SerializeField] private GameplayInputRouter inputRouter;

        private float jumpStartedAt;
        private float nextAllowedJumpTime;
        private bool hasLeftGround;

        public bool IsJumping { get; private set; }

        private bool IsLocalOwner =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            if (playerRigidbody == null)
                playerRigidbody = GetComponent<Rigidbody>();

            if (bodyCollider == null)
                bodyCollider = GetComponent<Collider>();

            if (movementController == null)
                movementController = GetComponent<PlayerActionsBehaviour>();

            if (toolHolder == null)
                toolHolder = GetComponent<PlayerToolHolder>();

            if (inputRouter == null)
                inputRouter = GetComponent<GameplayInputRouter>();
        }

        private void Update()
        {
            if (!IsLocalOwner)
                return;

            bool pressed = inputRouter != null
                ? inputRouter.WasPressed(GameplayAction.Jump)
                : Input.GetKeyDown(jumpKey);

            if (pressed)
                TryJump();
        }

        private void FixedUpdate()
        {
            if (!IsLocalOwner || !IsJumping)
                return;

            if (!hasLeftGround && !IsGrounded())
                hasLeftGround = true;

            bool landed =
                hasLeftGround &&
                playerRigidbody.velocity.y <= 0.1f &&
                IsGrounded();

            bool safetyTimeout =
                Time.time - jumpStartedAt >= maximumJumpStateTime;

            if (landed || safetyTimeout)
                FinishJump();
        }

        public bool TryJump()
        {
            if (!IsLocalOwner || IsJumping)
                return false;

            if (Time.time < nextAllowedJumpTime)
                return false;

            if (toolHolder == null ||
                !toolHolder.HasToolType(ToolType.Jump))
            {
                return false;
            }

            if (playerRigidbody == null ||
                movementController == null ||
                bodyCollider == null)
            {
                Debug.LogError(
                    "PlayerJumpAbility is missing Rigidbody, Collider, " +
                    "PlayerActionsBehaviour or PlayerToolHolder references."
                );

                return false;
            }

            if (playerRigidbody.isKinematic)
            {
                Debug.LogError(
                    "The local player's Rigidbody is Kinematic. " +
                    "Local players must be dynamic for a physics jump."
                );

                return false;
            }

            if (!IsGrounded())
                return false;

            Vector3 jumpDirection = GetJumpDirection();

            if (jumpDirection.sqrMagnitude <= 0.001f)
                return false;

            if (IsHardPathBlocked(jumpDirection))
                return false;

            StartPhysicsJump(jumpDirection);
            return true;
        }

        private void StartPhysicsJump(Vector3 jumpDirection)
        {
            // Never disable gravity, never disable the collider, never make
            // the local player kinematic and never write transform.position.
            playerRigidbody.useGravity = true;
            playerRigidbody.collisionDetectionMode =
                CollisionDetectionMode.ContinuousDynamic;
            playerRigidbody.interpolation =
                RigidbodyInterpolation.Interpolate;

            float gravityMagnitude = Mathf.Abs(Physics.gravity.y);

            if (gravityMagnitude < 0.01f)
                gravityMagnitude = 9.81f;

            float verticalVelocity = Mathf.Sqrt(
                2f * gravityMagnitude * jumpHeight
            );

            float estimatedAirTime =
                (2f * verticalVelocity) / gravityMagnitude;

            float horizontalSpeed =
                jumpDistance / Mathf.Max(0.05f, estimatedAirTime);

            Vector3 currentVelocity = playerRigidbody.velocity;
            Vector3 horizontalVelocity =
                jumpDirection.normalized * horizontalSpeed;

            playerRigidbody.velocity = new Vector3(
                horizontalVelocity.x,
                verticalVelocity,
                horizontalVelocity.z
            );

            movementController.SetMovementLocked(true);

            IsJumping = true;
            hasLeftGround = false;
            jumpStartedAt = Time.time;
            nextAllowedJumpTime =
                Time.time + estimatedAirTime + jumpCooldown;
        }

        private void FinishJump()
        {
            if (!IsJumping)
                return;

            Vector3 velocity = playerRigidbody.velocity;

            // Stop leftover horizontal sliding while preserving any tiny
            // downward velocity so gravity/ground contact remains natural.
            playerRigidbody.velocity = new Vector3(
                0f,
                Mathf.Min(velocity.y, 0f),
                0f
            );

            movementController.SetMovementLocked(false);

            IsJumping = false;
            hasLeftGround = false;
        }

        private Vector3 GetJumpDirection()
        {
            Vector3 direction =
                movementController.CurrentMoveDirection;

            direction.y = 0f;

            if (direction.sqrMagnitude <= 0.001f)
            {
                direction =
                    movementController.LastFacingWorldDirection;
                direction.y = 0f;
            }

            return direction.normalized;
        }

        private bool IsGrounded()
        {
            Bounds bounds = bodyCollider.bounds;

            float radius = Mathf.Max(
                0.05f,
                Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.65f
            );

            Vector3 origin = new Vector3(
                bounds.center.x,
                bounds.min.y + radius + 0.03f,
                bounds.center.z
            );

            RaycastHit[] hits = Physics.SphereCastAll(
                origin,
                radius,
                Vector3.down,
                groundCheckDistance + 0.05f,
                groundLayers,
                QueryTriggerInteraction.Ignore
            );

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null)
                    continue;

                if (hit.collider.transform.root == transform.root)
                    continue;

                if (hit.normal.y < minimumGroundNormalY)
                    continue;

                return true;
            }

            return false;
        }

        private bool IsHardPathBlocked(Vector3 direction)
        {
            if (!rejectJumpWhenPathIsBlocked ||
                hardBlockLayers.value == 0)
            {
                return false;
            }

            Bounds bounds = bodyCollider.bounds;

            Vector3 halfExtents = bounds.extents * 0.85f;
            halfExtents.y = Mathf.Max(0.1f, halfExtents.y - 0.08f);

            Vector3 center = bounds.center + Vector3.up * 0.06f;

            RaycastHit[] hits = Physics.BoxCastAll(
                center,
                halfExtents,
                direction.normalized,
                Quaternion.identity,
                jumpDistance,
                hardBlockLayers,
                QueryTriggerInteraction.Ignore
            );

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null)
                    continue;

                if (hit.collider.transform.root == transform.root)
                    continue;

                return true;
            }

            return false;
        }

        private void OnDisable()
        {
            if (!IsLocalOwner || !IsJumping)
                return;

            FinishJump();
        }
    }
}
