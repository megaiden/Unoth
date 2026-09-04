using Behaviors;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Interactables
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(BoxCollider))]
    [RequireComponent(typeof(PhotonView))]
    public class PushableObject : MonoBehaviourPun
    {
        [Header("Push Movement")]
        [Min(0.05f)]
        [SerializeField] private float pushSpeed = 1.1f;

        [Range(0f, 1f)]
        [SerializeField] private float minimumPushAlignment = 0.65f;

        [SerializeField] private bool cardinalDirectionsOnly = true;

        [Tooltip("Only these layers are allowed to stop the pushable object. Do NOT include Ground or the Player layer.")]
        [SerializeField] private LayerMask obstacleLayers;

        [Min(0f)]
        [SerializeField] private float obstacleSkin = 0.02f;

        [Tooltip("Shrinks the cast slightly so touching the floor or nearby surfaces does not create false blocking hits.")]
        [Min(0f)]
        [SerializeField] private float castInset = 0.02f;

        [SerializeField] private bool logBlockingCollider = false;

        [Header("References")]
        [SerializeField] private Rigidbody pushRigidbody;
        [SerializeField] private BoxCollider pushCollider;

        [Header("Drag Audio")]
        [SerializeField] private AudioSource dragAudioSource;
        [SerializeField] private AudioClip dragLoop;

        [Min(0.00001f)]
        [SerializeField] private float movementSoundThreshold = 0.0004f;

        [Min(0.02f)]
        [SerializeField] private float soundStopDelay = 0.12f;

        private readonly RaycastHit[] castHits = new RaycastHit[16];

        private Vector3 lastObservedPosition;
        private float lastMovementTime = -999f;

        public float PushSpeed => pushSpeed;

        private void Awake()
        {
            if (pushRigidbody == null)
                pushRigidbody = GetComponent<Rigidbody>();

            if (pushCollider == null)
                pushCollider = GetComponent<BoxCollider>();

            if (dragAudioSource == null)
                dragAudioSource = GetComponent<AudioSource>();

            // Safe default for existing scene objects after replacing the script.
            // Ground is intentionally excluded because the cube is always touching it.
            if (obstacleLayers.value == 0)
            {
                obstacleLayers = LayerMask.GetMask(
                    "Walls",
                    "CombatBlocker",
                    "JumpBlocker"
                );
            }

            ConfigureRigidbody();
            ConfigureAudio();

            lastObservedPosition = transform.position;
        }

        private void ConfigureRigidbody()
        {
            if (pushRigidbody == null)
                return;

            pushRigidbody.isKinematic = true;
            pushRigidbody.useGravity = false;
            pushRigidbody.interpolation = RigidbodyInterpolation.Interpolate;
            pushRigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            pushRigidbody.constraints =
                RigidbodyConstraints.FreezePositionY |
                RigidbodyConstraints.FreezeRotationX |
                RigidbodyConstraints.FreezeRotationY |
                RigidbodyConstraints.FreezeRotationZ;
        }

        private void ConfigureAudio()
        {
            if (dragAudioSource == null)
                return;

            dragAudioSource.playOnAwake = false;
            dragAudioSource.loop = true;

            if (dragLoop != null)
                dragAudioSource.clip = dragLoop;
        }

        private void Update()
        {
            UpdateDragAudioFromActualMovement();
        }

        public bool TryPush(
            PlayerActionsBehaviour player,
            Vector3 requestedDirection,
            float fixedDeltaTime,
            out Vector3 resolvedPushDirection
        )
        {
            resolvedPushDirection = Vector3.zero;

            if (
                player == null ||
                pushRigidbody == null ||
                pushCollider == null ||
                requestedDirection.sqrMagnitude <= 0.0001f
            )
            {
                return false;
            }

            Vector3 pushDirection = requestedDirection;
            pushDirection.y = 0f;

            if (pushDirection.sqrMagnitude <= 0.0001f)
                return false;

            pushDirection.Normalize();

            if (cardinalDirectionsOnly)
                pushDirection = GetCardinalDirection(pushDirection);

            Vector3 playerToObject = transform.position - player.transform.position;
            playerToObject.y = 0f;

            if (playerToObject.sqrMagnitude <= 0.0001f)
                return false;

            float alignment = Vector3.Dot(
                pushDirection,
                playerToObject.normalized
            );

            if (alignment < minimumPushAlignment)
                return false;

            resolvedPushDirection = pushDirection;

            // While ownership is being acquired the player can remain in the
            // pushing state, but only the authoritative client moves the cube.
            if (!HasMovementAuthority())
                return true;

            float distance = Mathf.Max(0f, pushSpeed * fixedDeltaTime);

            if (distance <= 0f)
                return true;

            if (IsBlocked(player, pushDirection, distance))
                return true;

            pushRigidbody.MovePosition(
                pushRigidbody.position + pushDirection * distance
            );

            return true;
        }

        private bool HasMovementAuthority()
        {
            if (
                !PhotonNetwork.InRoom ||
                photonView == null ||
                photonView.ViewID == 0
            )
            {
                return true;
            }

            if (photonView.IsMine)
                return true;

            if (photonView.OwnershipTransfer != OwnershipOption.Takeover)
            {
                Debug.LogWarning(
                    $"{gameObject.name}: PhotonView Ownership Transfer must be " +
                    "Takeover for multiplayer pushing.",
                    this
                );
                return false;
            }

            photonView.TransferOwnership(PhotonNetwork.LocalPlayer);
            return false;
        }

        private bool IsBlocked(
            PlayerActionsBehaviour player,
            Vector3 direction,
            float distance
        )
        {
            Vector3 center = pushCollider.transform.TransformPoint(pushCollider.center);

            Vector3 scale = pushCollider.transform.lossyScale;
            scale = new Vector3(
                Mathf.Abs(scale.x),
                Mathf.Abs(scale.y),
                Mathf.Abs(scale.z)
            );

            Vector3 halfExtents = Vector3.Scale(
                pushCollider.size * 0.5f,
                scale
            );

            // A tiny inset keeps an object resting on the floor from being
            // interpreted as blocked while casting horizontally.
            halfExtents.x = Mathf.Max(0.01f, halfExtents.x - castInset);
            halfExtents.y = Mathf.Max(0.01f, halfExtents.y - castInset);
            halfExtents.z = Mathf.Max(0.01f, halfExtents.z - castInset);

            int hitCount = Physics.BoxCastNonAlloc(
                center,
                halfExtents,
                direction,
                castHits,
                pushCollider.transform.rotation,
                distance + obstacleSkin,
                obstacleLayers,
                QueryTriggerInteraction.Ignore
            );

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = castHits[i].collider;

                if (hitCollider == null)
                    continue;

                // Never allow the cast to block on the cube itself.
                if (
                    hitCollider == pushCollider ||
                    hitCollider.transform == transform ||
                    hitCollider.transform.IsChildOf(transform)
                )
                {
                    continue;
                }

                // Extra protection if a player layer is accidentally included
                // in obstacleLayers.
                if (
                    player != null &&
                    (
                        hitCollider.transform == player.transform ||
                        hitCollider.transform.IsChildOf(player.transform)
                    )
                )
                {
                    continue;
                }

                if (logBlockingCollider)
                {
                    Debug.Log(
                        $"[Pushable] {gameObject.name} blocked by " +
                        $"{hitCollider.name} on layer " +
                        $"{LayerMask.LayerToName(hitCollider.gameObject.layer)} " +
                        $"at distance {castHits[i].distance:0.000}",
                        hitCollider
                    );
                }

                return true;
            }

            return false;
        }

        private static Vector3 GetCardinalDirection(Vector3 direction)
        {
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.z))
                return direction.x >= 0f ? Vector3.right : Vector3.left;

            return direction.z >= 0f ? Vector3.forward : Vector3.back;
        }

        private void UpdateDragAudioFromActualMovement()
        {
            Vector3 currentPosition = transform.position;
            Vector3 delta = currentPosition - lastObservedPosition;
            delta.y = 0f;

            float thresholdSqr =
                movementSoundThreshold * movementSoundThreshold;

            bool isActuallyMoving =
                delta.sqrMagnitude >= thresholdSqr;

            if (isActuallyMoving)
            {
                lastMovementTime = Time.time;

                if (
                    dragAudioSource != null &&
                    dragLoop != null &&
                    !dragAudioSource.isPlaying
                )
                {
                    dragAudioSource.clip = dragLoop;
                    dragAudioSource.Play();
                }
            }
            else if (
                dragAudioSource != null &&
                dragAudioSource.isPlaying &&
                Time.time - lastMovementTime >= soundStopDelay
            )
            {
                dragAudioSource.Stop();
            }

            lastObservedPosition = currentPosition;
        }

        private void OnDisable()
        {
            if (dragAudioSource != null && dragAudioSource.isPlaying)
                dragAudioSource.Stop();
        }
    }
}