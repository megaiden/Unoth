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
        [SerializeField] private PlayerActionPresentation presentation;
        [Tooltip("Zero friction only while airborne; solid collisions remain enabled.")]
        [SerializeField] private PhysicMaterial airborneMaterial;
        private PhysicMaterial groundMaterial;
        private PhysicMaterial fallbackAirborneMaterial;
        private bool airborneMaterialApplied;

        private float jumpStartedAt;
        private float nextAllowedJumpTime;
        private bool hasLeftGround;
        private float airSpeed;
        private readonly RaycastHit[] airHits = new RaycastHit[64];

        public bool IsJumping { get; private set; }
        public bool IsCooldownReady => !IsJumping && Time.time >= nextAllowedJumpTime;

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
            if (presentation == null) presentation = GetComponent<PlayerActionPresentation>();
        }

        private void Update()
        {
            if (!IsLocalOwner)
                return;

            bool pressed = inputRouter != null
                ? inputRouter.WasPressed(GameplayAction.Jump)
                : Input.GetKeyDown(jumpKey);

            if (pressed)
            {
                // Read at the action boundary regardless of component Update order.
                movementController?.ReadMovementInput();
                TryJump();
            }
        }

        private void FixedUpdate()
        {
            if (!IsLocalOwner || !IsJumping)
                return;
            PlayerMovementLockReason interrupted = movementController.ActiveMovementLocks &
                (PlayerMovementLockReason.Dead | PlayerMovementLockReason.Stunned | PlayerMovementLockReason.Webbed);
            if (interrupted != PlayerMovementLockReason.None)
            {
                FinishJump(false);
                return;
            }

            if (!hasLeftGround && !IsGrounded())
                hasLeftGround = true;

            bool landed =
                hasLeftGround &&
                playerRigidbody.velocity.y <= 0.1f &&
                IsGrounded();

            bool safetyTimeout =
                Time.time - jumpStartedAt >= maximumJumpStateTime;

            if (landed || safetyTimeout)
            { FinishJump(); return; }

            // Read the live input at physics frequency. The movement Update can
            // run before or after this component, so relying only on its cached
            // vector can leave air steering permanently at zero.
            movementController.ReadMovementInput();

            // The jump supplies vertical velocity only. Horizontal movement is
            // driven exclusively by the direction currently held by the player.
            // Collision/edge clearance still blocks genuinely obstructed paths.
            Vector3 steering = movementController.CurrentMoveDirection;
            steering.y = 0f;
            Vector3 horizontal = Vector3.ClampMagnitude(steering, 1f) * airSpeed * movementController.EffectiveMovementMultiplier;
            if (!CanTravelAirborne(horizontal * Time.fixedDeltaTime)) horizontal = Vector3.zero;
            playerRigidbody.velocity = new Vector3(horizontal.x, playerRigidbody.velocity.y, horizontal.z);
        }

        private bool CanTravelAirborne(Vector3 delta)
        {
            if (delta.sqrMagnitude < .000001f) return true;
            Bounds bounds = Unoth.DemoGameplay.World.PlanarCollisionProbe.PhysicsBounds(bodyCollider);
            // Keep the feet clear before driving across a ledge. A capsule-only
            // sweep can treat its rounded lower end as a ramp and add height.
            int count = Physics.BoxCastNonAlloc(bounds.center,
                Vector3.Max(Vector3.one * .01f, bounds.extents - Vector3.one * .01f),
                delta.normalized, airHits, Quaternion.identity, delta.magnitude + .02f,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (count == airHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                Collider other = airHits[i].collider;
                if (other == null || other.transform.IsChildOf(transform) ||
                    Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer) ||
                    Physics.GetIgnoreCollision(bodyCollider, other)) continue;
                Bounds obstacle = Unoth.DemoGameplay.World.PlanarCollisionProbe.PhysicsBounds(other);
                if (obstacle.max.y <= bounds.min.y + .01f) continue;
                if (Vector3.Dot(airHits[i].normal, delta.normalized) < -.05f) return false;
            }
            return true;
        }

        public bool TryJump()
        {
            if (!IsLocalOwner || IsJumping)
                return false;

            if (Time.time < nextAllowedJumpTime)
                return false;
            if (movementController != null && (movementController.IsMovementLocked || movementController.IsActionRecovering))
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
            if (inputRouter != null && !inputRouter.TryPrepareAction(GameplayAction.Jump)) return false;

            // Keep the current direction for the visual facing pose only.
            // It must never become an automatic horizontal launch impulse.
            Vector3 jumpDirection = GetJumpDirection();

            // Release before launch: ReleaseGrip must not clear the new velocity.
            GetComponent<PlayerInteractor>()?.UpdateGloveHold(false);
            movementController.ReleaseGrip();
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

            groundMaterial = bodyCollider.sharedMaterial;
            if (airborneMaterial == null && fallbackAirborneMaterial == null)
                fallbackAirborneMaterial = new PhysicMaterial("Airborne contact") {
                    dynamicFriction = 0f, staticFriction = 0f,
                    frictionCombine = PhysicMaterialCombine.Minimum, bounciness = 0f };
            bodyCollider.sharedMaterial = airborneMaterial != null ? airborneMaterial : fallbackAirborneMaterial;
            airborneMaterialApplied = true;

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
            airSpeed = horizontalSpeed;

            // No stored takeoff direction: Space alone is a vertical jump.
            // Current WASD/controller input is applied in FixedUpdate while airborne.
            playerRigidbody.velocity = new Vector3(
                0f,
                verticalVelocity,
                0f
            );

            presentation?.BeginJump(jumpDirection.sqrMagnitude > .001f ? jumpDirection : movementController.LastFacingWorldDirection, estimatedAirTime);
            movementController.SetMovementLock(PlayerMovementLockReason.Jump, true);

            IsJumping = true;
            hasLeftGround = false;
            jumpStartedAt = Time.time;
            nextAllowedJumpTime =
                Time.time + estimatedAirTime + jumpCooldown;
        }

        private void FinishJump(bool landed = true)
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

            movementController.SetMovementLock(PlayerMovementLockReason.Jump, false);
            RestoreContactMaterial();
            if (landed) presentation?.Land(); else presentation?.Cancel();

            IsJumping = false;
            hasLeftGround = false;
        }

        private Vector3 GetJumpDirection()
        {
            Vector3 direction =
                movementController.CurrentMoveDirection;

            direction.y = 0f;

            return Vector3.ClampMagnitude(direction, 1f);
        }

        private bool IsGrounded()
        {
            Bounds bounds = Unoth.DemoGameplay.World.PlanarCollisionProbe.PhysicsBounds(bodyCollider);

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

                if (hit.collider.transform.IsChildOf(transform))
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
            RestoreContactMaterial();
            if (!IsLocalOwner || !IsJumping)
                return;

            FinishJump(false);
        }

        private void RestoreContactMaterial()
        {
            if (airborneMaterialApplied && bodyCollider != null) bodyCollider.sharedMaterial = groundMaterial;
            airborneMaterialApplied = false;
        }

        private void OnDestroy()
        {
            RestoreContactMaterial();
            if (fallbackAirborneMaterial != null) Destroy(fallbackAirborneMaterial);
        }
    }
}
