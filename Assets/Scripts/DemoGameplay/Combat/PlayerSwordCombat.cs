using System.Collections;
using System.Collections.Generic;
using Behaviors;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Combat
{
    /// <summary>
    /// Animation-driven sword combat.
    ///
    /// The character attack animation is the visual source of truth.
    /// An Animation Event calls AnimationEvent_SwordImpact at the exact contact frame,
    /// and another event calls AnimationEvent_SwordFinished near the end of the clip.
    ///
    /// Damage does not use a physical collider on the visible sword. Instead, four
    /// disabled BoxColliders are used as editable hitbox profiles. At the impact frame,
    /// the MasterClient performs one OverlapBox using the profile for the attack direction.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class PlayerSwordCombat : MonoBehaviourPun
    {
        private const int DirectionDown = 0;
        private const int DirectionUp = 1;
        private const int DirectionLeft = 2;
        private const int DirectionRight = 3;

        [Header("Input")]
        [SerializeField] private KeyCode swordActionKey = KeyCode.F;
        [SerializeField] private bool allowLeftMouseButton = true;

        [Header("Animator Parameters")]
        [SerializeField] private Animator playerAnimator;
        [SerializeField] private string swordAttackTriggerName = "swordAttack";
        [SerializeField] private string facingDirectionParameterName = "facingDirection";
        [SerializeField] private string isUsingItemParameterName = "isUsingItem";

        [Header("Attack Timing")]
        [Tooltip("Minimum time between attack starts.")]
        [Min(0.05f)]
        [SerializeField] private float attackCooldown = 0.34f;

        [Tooltip("Safety timeout. The attack is automatically released if the finish Animation Event is missing.")]
        [Min(0.10f)]
        [SerializeField] private float attackFailSafeDuration = 0.65f;
        [Tooltip("Contact-frame window: 0.3333 to 0.4167 in Naika's existing clips.")]
        [Min(.02f)] [SerializeField] private float activeDamageDuration = .083333f;

        [Header("Damage")]
        [Min(1)]
        [SerializeField] private int damage = 1;

        [SerializeField] private LayerMask targetLayers;
        [SerializeField] private int maximumHitColliders = 24;

        [Header("Direction Hitbox Profiles")]
        [Tooltip("Disabled BoxCollider placed over the blade/contact area of SwordAttackDown.")]
        [SerializeField] private BoxCollider hitboxDown;

        [Tooltip("Disabled BoxCollider placed over the blade/contact area of SwordAttackUp.")]
        [SerializeField] private BoxCollider hitboxUp;

        [Tooltip("Disabled BoxCollider placed over the blade/contact area of SwordAttackLeft.")]
        [SerializeField] private BoxCollider hitboxLeft;

        [Tooltip("Disabled BoxCollider placed over the blade/contact area of SwordAttackRight.")]
        [SerializeField] private BoxCollider hitboxRight;
        [Tooltip("Profiles are world-unit XZ offsets from the body collider center, independent of tilted sprite-root scale/rotation.")]
        [SerializeField] private bool worldSpaceProfiles;
        [Min(.1f)] [SerializeField] private float maximumElevationDifference = .6f;

        [Header("Wall / Door Protection")]
        [SerializeField] private bool blockDamageThroughObstacles = true;
        [SerializeField] private LayerMask obstructionLayers;

        [Header("Network Validation")]
        [Min(0.25f)]
        [SerializeField] private float maximumOriginError = 2.5f;

        [Header("Visual / Audio")]
        [Tooltip("The normal equipped sword. Hide this while a baked sword attack clip is playing.")]
        [SerializeField] private GameObject heldSwordVisual;

        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip swordSwingSound;

        [Header("References")]
        [SerializeField] private PlayerToolHolder toolHolder;
        [SerializeField] private PlayerActionsBehaviour movementController;
        [SerializeField] private PlayerJumpAbility jumpAbility;
        [SerializeField] private GameplayInputRouter inputRouter;

        private Collider[] hitBuffer;
        private Coroutine failSafeCoroutine;

        private int swordAttackTriggerHash;
        private int facingDirectionHash;
        private int isUsingItemHash;

        private float nextLocalAttackTime;
        private double nextMasterImpactNetworkTime;
        private int localAttackSequence;
        private int activeAttackSequence;
        private int activeDirectionIndex = DirectionDown;
        private int lastProcessedAttackSequence;
        private bool localImpactAlreadySent;
        private readonly HashSet<int> damagedTargets = new HashSet<int>();
        private double authorityWindowEnds = -1;
        private int authorityDirection;
        private static double CombatClock => PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;

        public bool IsAttacking { get; private set; }
        public int StandardDamage => damage;
        public bool IsCooldownReady => !IsAttacking && Time.time >= nextLocalAttackTime;

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            if (playerAnimator == null)
                playerAnimator = GetComponent<Animator>();

            if (toolHolder == null)
                toolHolder = GetComponent<PlayerToolHolder>();

            if (movementController == null)
                movementController = GetComponent<PlayerActionsBehaviour>();

            if (jumpAbility == null)
                jumpAbility = GetComponent<PlayerJumpAbility>();

            if (inputRouter == null)
                inputRouter = GetComponent<GameplayInputRouter>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            swordAttackTriggerHash = Animator.StringToHash(swordAttackTriggerName);
            facingDirectionHash = Animator.StringToHash(facingDirectionParameterName);
            isUsingItemHash = Animator.StringToHash(isUsingItemParameterName);

            hitBuffer = new Collider[Mathf.Max(1, maximumHitColliders)];
        }

        private void Update()
        {
            if (!IsLocalPlayer)
                return;

            bool pressed = inputRouter != null
                ? inputRouter.WasPressed(GameplayAction.Sword)
                : Input.GetKeyDown(swordActionKey) ||
                  (allowLeftMouseButton && Input.GetMouseButtonDown(0));

            if (pressed)
                TryAttack();
        }

        public bool TryAttack()
        {
            if (!IsLocalPlayer || (movementController != null &&
                (movementController.IsGripping || movementController.IsMovementLocked || movementController.IsActionRecovering))) return false;
            Debug.Log(
                $"[Sword] TryAttack called. HasSword=" +
                $"{(toolHolder != null && toolHolder.HasToolType(ToolType.Sword))}, " +
                $"IsAttacking={IsAttacking}, CooldownReady={Time.time >= nextLocalAttackTime}.",
                this
            );

            if (IsAttacking || Time.time < nextLocalAttackTime)
            {
                Debug.Log("[Sword] TryAttack rejected by attack state/cooldown.", this);
                return false;
            }

            if (toolHolder == null || !toolHolder.HasToolType(ToolType.Sword))
            {
                Debug.Log("[Sword] TryAttack rejected: Sword is not in the inventory.", this);
                return false;
            }

            if (jumpAbility != null && jumpAbility.IsJumping)
            {
                Debug.Log("[Sword] TryAttack rejected: player is jumping.", this);
                return false;
            }

            if (movementController == null || playerAnimator == null)
            {
                Debug.LogError(
                    "[Sword] TryAttack rejected: movement controller or Animator is missing.",
                    this
                );
                return false;
            }

            Vector3 attackDirection = GetAttackDirection();
            if (inputRouter != null && !inputRouter.TryPrepareAction(GameplayAction.Sword)) return false;
            int directionIndex = DirectionVectorToIndex(attackDirection);

            localAttackSequence++;
            nextLocalAttackTime = Time.time + attackCooldown;

            Debug.Log(
                $"[Sword] Attack accepted. Sequence={localAttackSequence}, " +
                $"Direction={DirectionIndexToName(directionIndex)} ({directionIndex}).",
                this
            );

            BeginAttackVisual(localAttackSequence, directionIndex, true);

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_PlaySwordAttackAnimation),
                    RpcTarget.Others,
                    localAttackSequence,
                    directionIndex
                );
            }

            return true;
        }

        [PunRPC]
        private void RPC_PlaySwordAttackAnimation(int attackSequence, int directionIndex)
        {
            BeginAttackVisual(attackSequence, directionIndex, false);
        }

        private void BeginAttackVisual(int attackSequence, int directionIndex, bool ownsAttack)
        {
            if (failSafeCoroutine != null)
            {
                StopCoroutine(failSafeCoroutine);
                failSafeCoroutine = null;
            }

            activeAttackSequence = attackSequence;
            activeDirectionIndex = Mathf.Clamp(directionIndex, DirectionDown, DirectionRight);
            localImpactAlreadySent = false;
            IsAttacking = true;
            GetComponent<PlayerBowCombat>()?.InterruptForAction();

            if (ownsAttack && movementController != null)
                movementController.SetMovementLocked(true);

            if (heldSwordVisual != null)
                heldSwordVisual.SetActive(false);

            if (audioSource != null && swordSwingSound != null)
                audioSource.PlayOneShot(swordSwingSound);

            playerAnimator.SetInteger(facingDirectionHash, activeDirectionIndex);
            playerAnimator.SetBool("hasSwordEquipped", true);
            playerAnimator.SetBool(isUsingItemHash, true);
            playerAnimator.ResetTrigger(swordAttackTriggerHash);
            playerAnimator.SetTrigger(swordAttackTriggerHash);

            Debug.Log(
                $"[Sword] Attack animation started. Sequence={attackSequence}, " +
                $"Direction={DirectionIndexToName(activeDirectionIndex)} ({activeDirectionIndex}), " +
                $"OwnsAttack={ownsAttack}.",
                this
            );

            failSafeCoroutine = StartCoroutine(AttackFailSafeCoroutine(attackSequence));
        }

        /// <summary>
        /// Add this exact function name as an Animation Event on the contact frame
        /// of SwordAttackDown, SwordAttackUp, SwordAttackLeft and SwordAttackRight.
        /// </summary>
        public void AnimationEvent_SwordImpact()
        {
            Debug.Log(
                $"[Sword] AnimationEvent_SwordImpact RECEIVED. " +
                $"Sequence={activeAttackSequence}, IsAttacking={IsAttacking}, " +
                $"IsLocalPlayer={IsLocalPlayer}, AlreadySent={localImpactAlreadySent}.",
                this
            );

            if (!IsAttacking || !IsLocalPlayer || localImpactAlreadySent)
                return;

            localImpactAlreadySent = true;

            Vector3 origin = transform.position;

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                Debug.Log(
                    $"[Sword] Requesting impact from MasterClient. " +
                    $"ViewID={photonView.ViewID}, Sequence={activeAttackSequence}.",
                    this
                );

                photonView.RPC(
                    nameof(RPC_RequestSwordImpact),
                    RpcTarget.MasterClient,
                    activeAttackSequence,
                    activeDirectionIndex,
                    origin.x,
                    origin.y,
                    origin.z
                );
            }
            else
            {
                Debug.Log("[Sword] Processing impact with local/offline authority.", this);
                BeginImpactWindow(activeDirectionIndex);
            }
        }

        /// <summary>
        /// Add this exact function name as an Animation Event near the final frame
        /// of every directional SwordAttack clip.
        /// </summary>
        public void AnimationEvent_SwordFinished()
        {
            Debug.Log(
                $"[Sword] AnimationEvent_SwordFinished RECEIVED. " +
                $"Sequence={activeAttackSequence}, IsAttacking={IsAttacking}.",
                this
            );

            if (!IsAttacking)
                return;

            FinishAttackVisual();
        }

        [PunRPC]
        private void RPC_RequestSwordImpact(
            int attackSequence,
            int directionIndex,
            float originX,
            float originY,
            float originZ,
            PhotonMessageInfo messageInfo
        )
        {
            if (!PhotonNetwork.IsMasterClient)
            {
                Debug.LogWarning("[Sword] Impact request rejected: receiver is not MasterClient.", this);
                return;
            }

            if (messageInfo.Sender.ActorNumber != photonView.OwnerActorNr)
            {
                Debug.LogWarning("[Sword] Impact request rejected: sender does not own this player.", this);
                return;
            }

            if (attackSequence <= lastProcessedAttackSequence)
            {
                Debug.LogWarning("[Sword] Impact request rejected: sequence was already processed.", this);
                return;
            }

            if (PhotonNetwork.Time < nextMasterImpactNetworkTime)
            {
                Debug.LogWarning("[Sword] Impact request rejected by MasterClient cooldown.", this);
                return;
            }

            if (toolHolder == null || !toolHolder.HasToolType(ToolType.Sword))
            {
                Debug.LogWarning("[Sword] Impact request rejected: Sword is not in the authoritative inventory.", this);
                return;
            }

            Vector3 reportedOrigin = new Vector3(originX, originY, originZ);

            if (Vector3.Distance(transform.position, reportedOrigin) > maximumOriginError)
            {
                Debug.LogWarning("[Sword] Impact request rejected: reported origin is too far away.", this);
                return;
            }

            if (directionIndex < DirectionDown || directionIndex > DirectionRight)
            {
                Debug.LogWarning("[Sword] Impact request rejected: invalid direction.", this);
                return;
            }

            lastProcessedAttackSequence = attackSequence;
            nextMasterImpactNetworkTime = PhotonNetwork.Time + attackCooldown;

            Debug.Log(
                $"[Sword] MasterClient accepted impact. Sequence={attackSequence}, " +
                $"Direction={DirectionIndexToName(directionIndex)} ({directionIndex}).",
                this
            );

            BeginImpactWindow(directionIndex);
        }

        private void BeginImpactWindow(int directionIndex)
        {
            damagedTargets.Clear(); authorityDirection = directionIndex;
            authorityWindowEnds = CombatClock + activeDamageDuration;
            ProcessImpactOnAuthority(directionIndex);
        }

        private void FixedUpdate()
        {
            if ((PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient) || CombatClock > authorityWindowEnds) return;
            var health = GetComponent<PlayerHealth>(); var status = GetComponent<PlayerStatusController>();
            if (toolHolder == null || !toolHolder.HasToolType(ToolType.Sword) || (health != null && health.IsDead) ||
                (status != null && (status.IsStunned || status.IsWebbed))) { authorityWindowEnds = -1; return; }
            ProcessImpactOnAuthority(authorityDirection);
        }

        public void GetHitVolume(int directionIndex, out Vector3 center, out Vector3 halfExtents, out Quaternion rotation)
        {
            BoxCollider profile = GetHitboxProfile(directionIndex);
            if (profile == null) { center=transform.position; halfExtents=Vector3.zero; rotation=Quaternion.identity; return; }
            if (worldSpaceProfiles)
            {
                Collider body = movementController != null ? movementController.BodyCollider : GetComponent<Collider>();
                center = (body != null ? body.bounds.center : transform.position) + profile.center;
                halfExtents = profile.size * .5f; rotation = Quaternion.identity;
                return;
            }
            center=profile.transform.TransformPoint(profile.center);
            Vector3 scale=profile.transform.lossyScale;
            halfExtents=Vector3.Scale(profile.size*.5f,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
            rotation=profile.transform.rotation;
        }

        private void ProcessImpactOnAuthority(int directionIndex)
        {
            BoxCollider profile = GetHitboxProfile(directionIndex);

            Debug.Log(
                $"[Sword] Processing direction {DirectionIndexToName(directionIndex)} " +
                $"({directionIndex}). Hitbox profile=" +
                $"{(profile != null ? profile.name : "<null>")}.",
                this
            );

            if (profile == null)
            {
                Debug.LogError(
                    $"{gameObject.name}: no Sword hitbox profile is assigned for direction {directionIndex}."
                );
                return;
            }

            GetHitVolume(directionIndex, out Vector3 worldCenter, out Vector3 halfExtents, out Quaternion worldRotation);

            int hitCount = Physics.OverlapBoxNonAlloc(
                worldCenter,
                halfExtents,
                hitBuffer,
                worldRotation,
                targetLayers,
                QueryTriggerInteraction.Collide
            );

            Debug.Log(
                $"[Sword] Overlap count={hitCount}. Center={worldCenter}, " +
                $"HalfExtents={halfExtents}, Rotation={worldRotation.eulerAngles}, " +
                $"TargetMask={targetLayers.value}.",
                this
            );

            Collider attackerBody = movementController != null ? movementController.BodyCollider : GetComponent<Collider>();
            Vector3 obstructionOrigin = attackerBody != null ? attackerBody.bounds.center : transform.position;
            Vector3 forward = directionIndex == DirectionUp ? Vector3.forward : directionIndex == DirectionDown ? Vector3.back : directionIndex == DirectionLeft ? Vector3.left : Vector3.right;

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = hitBuffer[i];
                hitBuffer[i] = null;

                if (hitCollider == null)
                    continue;

                Debug.Log(
                    $"[Sword] Collider detected: {hitCollider.name} " +
                    $"(Layer={LayerMask.LayerToName(hitCollider.gameObject.layer)}, " +
                    $"Trigger={hitCollider.isTrigger}).",
                    hitCollider
                );

                if (hitCollider.transform.IsChildOf(transform))
                {
                    Debug.Log("[Sword] Collider skipped: belongs to attacker.", hitCollider);
                    continue;
                }
                var stone = hitCollider.GetComponentInParent<DestructibleStoneStructure>();
                Vector3 contactPoint = stone != null ? hitCollider.ClosestPoint(obstructionOrigin) : hitCollider.bounds.center;
                // Tall structures are hit where the sword overlaps, not at their distant foundation.
                if (Vector3.Dot(contactPoint - obstructionOrigin, forward) < 0f ||
                    (stone == null && attackerBody != null && Mathf.Abs(hitCollider.bounds.min.y - attackerBody.bounds.min.y) > maximumElevationDifference)) continue;

                ISwordDamageable damageable =
                    hitCollider.GetComponentInParent<ISwordDamageable>();
                Debug.Log(
                    $"[Sword] ISwordDamageable found: " +
                    $"{(damageable != null ? damageable.DamageDisplayName : "<null>")}.",
                    hitCollider
                );

                if (damageable == null)
                    continue;

                if (damageable.IsDestroyed)
                {
                    Debug.Log(
                        "[Sword] Target skipped: already destroyed.",
                        damageable.DamageDebugContext
                    );
                    continue;
                }

                int targetId = damageable.DamageTargetId;

                if (damagedTargets.Contains(targetId))
                {
                    Debug.Log(
                        "[Sword] Target skipped: already damaged by this impact.",
                        damageable.DamageDebugContext
                    );
                    continue;
                }

                if (
                    blockDamageThroughObstacles &&
                    IsObstructed(
                        obstructionOrigin,
                        contactPoint,
                        damageable.DamageTransform
                    )
                )
                {
                    Debug.Log(
                        "[Sword] Target skipped: obstruction detected.",
                        damageable.DamageDebugContext
                    );
                    continue;
                }

                Debug.Log(
                    $"[Sword] Requesting {damage} damage for " +
                    $"{damageable.DamageDisplayName}.",
                    damageable.DamageDebugContext
                );
                damagedTargets.Add(targetId);
                if (stone != null) stone.MasterSwordImpact(contactPoint);
                else damageable.MasterTakeDamage(damage);
            }
        }

        private bool IsObstructed(Vector3 origin, Vector3 target, Transform targetRoot)
        {
            Vector3 rayDirection = target - origin;
            float distance = rayDirection.magnitude;

            if (distance <= 0.001f)
                return false;

            RaycastHit[] hits = Physics.RaycastAll(
                origin,
                rayDirection.normalized,
                distance,
                obstructionLayers.value | 1,
                QueryTriggerInteraction.Ignore
            );

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null)
                    continue;

                if (hit.collider.transform.IsChildOf(transform))
                    continue;

                if (hit.collider.transform.IsChildOf(targetRoot))
                    continue;

                return true;
            }

            return false;
        }

        private IEnumerator AttackFailSafeCoroutine(int attackSequence)
        {
            yield return new WaitForSeconds(attackFailSafeDuration);

            if (IsAttacking && activeAttackSequence == attackSequence)
            {
                Debug.LogWarning(
                    $"{gameObject.name}: Sword attack finished through fail-safe. " +
                    "Check that AnimationEvent_SwordFinished exists near the end of every SwordAttack clip."
                );
                FinishAttackVisual();
            }
        }

        private void FinishAttackVisual()
        {
            if (failSafeCoroutine != null)
            {
                StopCoroutine(failSafeCoroutine);
                failSafeCoroutine = null;
            }

            if (playerAnimator != null)
                playerAnimator.SetBool(isUsingItemHash, false);

            if (
                heldSwordVisual != null &&
                toolHolder != null &&
                toolHolder.HasToolType(ToolType.Sword)
            )
            {
                heldSwordVisual.SetActive(true);
            }

            if (IsLocalPlayer && movementController != null && movementController.IsMovementLocked)
                movementController.SetMovementLocked(false);

            IsAttacking = false;
            if (playerAnimator != null && toolHolder != null)
                playerAnimator.SetBool("hasSwordEquipped", toolHolder.HasToolType(ToolType.Sword) && toolHolder.SelectedTool != ToolType.Bow);
        }

        private Vector3 GetAttackDirection()
        {
            Vector3 direction = movementController.CurrentMoveDirection;
            direction.y = 0f;

            if (direction.sqrMagnitude <= 0.001f)
                direction = movementController.LastFacingWorldDirection;

            direction.y = 0f;

            if (direction.sqrMagnitude <= 0.001f)
                return Vector3.back;

            return direction.normalized;
        }

        private static int DirectionVectorToIndex(Vector3 direction)
        {
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.z))
                return direction.x > 0f ? DirectionRight : DirectionLeft;

            return direction.z > 0f ? DirectionUp : DirectionDown;
        }

        private static string DirectionIndexToName(int directionIndex)
        {
            switch (directionIndex)
            {
                case DirectionDown:
                    return "Down";
                case DirectionUp:
                    return "Up";
                case DirectionLeft:
                    return "Left";
                case DirectionRight:
                    return "Right";
                default:
                    return "Invalid";
            }
        }

        private BoxCollider GetHitboxProfile(int directionIndex)
        {
            switch (directionIndex)
            {
                case DirectionDown:
                    return hitboxDown;
                case DirectionUp:
                    return hitboxUp;
                case DirectionLeft:
                    return hitboxLeft;
                case DirectionRight:
                    return hitboxRight;
                default:
                    return null;
            }
        }

        private void OnDisable()
        {
            authorityWindowEnds = -1; damagedTargets.Clear();
            if (IsAttacking)
                FinishAttackVisual();
        }

        private void OnDrawGizmosSelected()
        {
            if (worldSpaceProfiles)
            {
                Gizmos.color=new Color(1,.7f,.2f,.8f);
                for(int i=0;i<4;i++){GetHitVolume(i,out Vector3 center,out Vector3 half,out _);Gizmos.DrawWireCube(center,half*2);}
                return;
            }
            DrawHitboxGizmo(hitboxDown, new Color(1f, 0.35f, 0.35f, 0.8f));
            DrawHitboxGizmo(hitboxUp, new Color(0.35f, 0.65f, 1f, 0.8f));
            DrawHitboxGizmo(hitboxLeft, new Color(1f, 0.8f, 0.25f, 0.8f));
            DrawHitboxGizmo(hitboxRight, new Color(0.35f, 1f, 0.45f, 0.8f));
        }

        private static void DrawHitboxGizmo(BoxCollider profile, Color color)
        {
            if (profile == null)
                return;

            Matrix4x4 oldMatrix = Gizmos.matrix;
            Color oldColor = Gizmos.color;

            Gizmos.color = color;
            Gizmos.matrix = profile.transform.localToWorldMatrix;
            Gizmos.DrawWireCube(profile.center, profile.size);

            Gizmos.matrix = oldMatrix;
            Gizmos.color = oldColor;
        }
    }
}
