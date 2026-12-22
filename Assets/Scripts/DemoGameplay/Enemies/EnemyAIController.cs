using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.World;

namespace Unoth.DemoGameplay.Enemies
{
    public enum EnemyAIState
    {
        Patrol,
        Chase,
        Attack,
        Hurt,
        Flee,
        AvoidFire,
        Neutral,
        Dead
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(NetworkHealth))]
    public class EnemyAIController : MonoBehaviourPunCallbacks, IPunObservable
    {
        [Header("Patrol")]
        [SerializeField] private Transform[] patrolPoints;
        [Min(0.25f)] [SerializeField] private float patrolRadius = 3.5f;
        [Min(0.1f)] [SerializeField] private float patrolSpeed = 0.85f;
        [Min(0f)] [SerializeField] private float patrolWaitTime = 0.75f;

        [Header("Detection / Chase")]
        [Min(0.5f)] [SerializeField] private float detectionRadius = 6f;
        [Min(0.5f)] [SerializeField] private float loseTargetDistance = 8f;
        [Min(0.1f)] [SerializeField] private float loseSightDelay = 1.4f;
        [Tooltip("Maximum planar distance this enemy may chase from its spawn/home point. Prevents chasing across the whole dungeon.")]
        [Min(1f)] [SerializeField] private float maxChaseDistanceFromHome = 8f;
        [Min(0.1f)] [SerializeField] private float chaseSpeed = 2.1f;
        [SerializeField] private LayerMask lineOfSightObstructions = 18432;

        [Header("Ground Physics")]
        [Tooltip("Ground-based enemy: authoritative gravity and safe floor navigation. Disabled for non-ground archetypes. Serialized name retained for existing prefabs.")]
        [SerializeField] private bool lockToGroundPlane = true;
        [Tooltip("Ground/Default layers used to validate that patrol movement remains over a floor surface.")]
        [SerializeField] private LayerMask groundSupportMask = (1 << 0) | (1 << 13);
        [Min(0.25f)] [SerializeField] private float groundProbeHeight = 1.25f;
        [Min(0.5f)] [SerializeField] private float groundProbeDistance = 2.5f;
        [Min(0.05f)] [SerializeField] private float groundHeightTolerance = 0.35f;
        [SerializeField] private float fallDeathHeight = -30f;

        [Header("Attack")]
        [Min(0.25f)] [SerializeField] private float attackRange = 1.05f;
        [Min(0.1f)] [SerializeField] private float attackCooldown = 1.25f;
        [Range(0.05f, 1f)] [SerializeField] private float attackImpactDelay = 0.32f;
        [Range(0.1f, 1.5f)] [SerializeField] private float attackRecovery = 0.62f;
        [Min(1)] [SerializeField] private int attackDamage = 1;

        [Header("Bow stagger resistance")]
        [Range(0f,1f)] [SerializeField] private float bowHitstunMultiplier = 1f;
        [SerializeField] private bool resistBowDuringAttack;
        private double bowReactionStarted, bowReactionUntil, bowProtectedUntil;
        private bool bowOwnsHurt;
        private EnemyAIState bowResumeState;
        private double bowResumeUntil;
        public bool IsBowHitstunned => IsAlive && bowOwnsHurt && EnemySpriteAnimator.Clock < bowReactionUntil;
        public double BowProtectionUntil => bowProtectedUntil;

        [Header("References")]
        [SerializeField] private Rigidbody enemyRigidbody;
        [SerializeField] private NetworkHealth networkHealth;
        [SerializeField] private Animator animator;
        [SerializeField] private SpiderSpriteAnimator spriteAnimator;
        [SerializeField] private EnemyProceduralAnimator proceduralAnimator;
        [SerializeField] private EnemySpriteAnimator frameAnimator;
        [SerializeField] private EnemyBehaviorProfile behaviorProfile;
        [SerializeField] private AudioSource reactionAudioSource;
        [SerializeField] private AudioClip hurtShriek;
        [SerializeField] private EnemyRangedAttack rangedAttack;

        private static readonly HashSet<EnemyAIController> ActiveEnemySet =
            new HashSet<EnemyAIController>();

        public static IEnumerable<EnemyAIController> ActiveEnemies => ActiveEnemySet;

        private static readonly int SpeedParameter = Animator.StringToHash("Speed");
        private static readonly int ChasingParameter = Animator.StringToHash("IsChasing");
        private static readonly int AttackTrigger = Animator.StringToHash("Attack");
        private static readonly int DeadParameter = Animator.StringToHash("Dead");

        private Vector3 spawnPosition;
        private RigidbodyConstraints authoredConstraints;
        private Vector3 patrolDestination;
        private Vector3 synchronizedPosition;
        private Vector3 currentVelocity;
        private PlayerHealth targetHealth;
        private EnemyAIState state;
        private float waitUntil;
        private double lostSightAt = -1d;
        private double nextAttackTime;
        private double attackImpactTime;
        private double attackEndTime;
        private bool attackImpactPending;
        private int patrolPointIndex;
        private int attackSequence;
        private int receivedAttackSequence;
        private double temporaryStateUntil;
        private Vector3 escapeDestination;
        private bool enraged;
        private double nextFleeRepath;
        private Collider movementCollider;
        private readonly PlanarCollisionProbe movementProbe = new PlanarCollisionProbe();
        private FireLightSource fireThreat;
        private double fireCommitUntil;
        private double nextFireRepath;
        private bool runtimeProfile;
        private Vector2 presentationFacing = Vector2.down;
        private double presentationStateStartedAt;
        private readonly RaycastHit[] groundHits = new RaycastHit[24];

        public EnemyAIState State => state;
        public Vector3 CurrentVelocity => currentVelocity;
        public PlayerHealth CurrentTarget => targetHealth;
        public bool HasMasterAuthority => HasAuthority;
        public bool IsAlive => isActiveAndEnabled && networkHealth != null && !networkHealth.IsDead && state != EnemyAIState.Dead;
        public bool UsesAuthoredSprites => frameAnimator != null;
        public EnemyFacing VisualFacing => frameAnimator != null ? frameAnimator.Facing : EnemyFacing.Down;

        // Ranged/heal abilities own their release event; the AI owns the action
        // lock, facing and synchronized clock, using the same presentation path.
        public bool MasterBeginAuthoredAction(Vector3 direction, float duration)
        {
            if (!HasAuthority || !IsAlive || state == EnemyAIState.Hurt || state == EnemyAIState.Attack || frameAnimator == null)
                return false;
            if (direction.x * direction.x + direction.z * direction.z > 0.001f)
                presentationFacing = new Vector2(direction.x, direction.z).normalized;
            attackSequence++;
            attackImpactPending = false;
            currentVelocity = Vector3.zero;
            double now = EnemySpriteAnimator.Clock;
            attackEndTime = now + Mathf.Max(.1f, duration);
            presentationStateStartedAt = now;
            SetState(EnemyAIState.Attack);
            return true;
        }

        private bool HasAuthority =>
            !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake()
        {
            if (enemyRigidbody == null)
                enemyRigidbody = GetComponent<Rigidbody>();
            if (networkHealth == null)
                networkHealth = GetComponent<NetworkHealth>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>(true);
            if (spriteAnimator == null)
                spriteAnimator = GetComponentInChildren<SpiderSpriteAnimator>(true);
            if (proceduralAnimator == null)
                proceduralAnimator = GetComponentInChildren<EnemyProceduralAnimator>(true);
            if (frameAnimator == null)
                frameAnimator = GetComponentInChildren<EnemySpriteAnimator>(true);
            if (behaviorProfile == null)
                behaviorProfile = GetComponent<EnemyBehaviorProfile>();
            if (behaviorProfile == null)
            {
                behaviorProfile = gameObject.AddComponent<EnemyBehaviorProfile>();
                runtimeProfile = true;
            }
            movementCollider = GetComponent<Collider>();
            if (reactionAudioSource == null)
                reactionAudioSource = GetComponent<AudioSource>();
            if (rangedAttack == null)
                rangedAttack = GetComponent<EnemyRangedAttack>();

            authoredConstraints = enemyRigidbody.constraints;

            ConfigureArchetypeFromPrefabName();
            if(GetComponent<EnemyLootCarrier>()==null)gameObject.AddComponent<EnemyLootCarrier>();

            spawnPosition = transform.position;
            synchronizedPosition = transform.position;
            ChooseNextPatrolDestination();
        }

        public override void OnEnable()
        {
            base.OnEnable();
            ActiveEnemySet.Add(this);
            if (networkHealth != null)
            {
                networkHealth.HealthChanged += OnHealthChanged;
                networkHealth.HitReceived += OnHitReceived;
                networkHealth.BowHitReceived += OnBowHitReceived;
            }
        }

        private void Start()
        {
            ConfigureAuthority();
            SetState(networkHealth != null && networkHealth.IsDead
                ? EnemyAIState.Dead
                : behaviorProfile != null && behaviorProfile.StartsNeutral
                    ? EnemyAIState.Neutral
                    : EnemyAIState.Patrol);
        }

        public override void OnDisable()
        {
            ActiveEnemySet.Remove(this);
            if (networkHealth != null)
            {
                networkHealth.HealthChanged -= OnHealthChanged;
                networkHealth.HitReceived -= OnHitReceived;
                networkHealth.BowHitReceived -= OnBowHitReceived;
            }
            if (bowOwnsHurt && state == EnemyAIState.Hurt) SetState(EnemyAIState.Patrol);
            bowOwnsHurt = false; bowReactionUntil = bowProtectedUntil = 0;
            base.OnDisable();
        }

        private void Update()
        {
            if (networkHealth != null && networkHealth.IsDead)
            {
                SetState(EnemyAIState.Dead);
                return;
            }

            if (!HasAuthority)
            {
                if(bowOwnsHurt && state==EnemyAIState.Hurt && EnemySpriteAnimator.Clock>=bowReactionUntil)
                {bowOwnsHurt=false;state=bowResumeState;}
                Vector3 remoteTarget = synchronizedPosition;
                Vector3 remotePosition = Vector3.Lerp(
                    transform.position,
                    remoteTarget,
                    12f * Time.deltaTime
                );
                transform.position = remotePosition;
                UpdatePresentation();
                return;
            }

            TickAuthority();
            UpdatePresentation();
        }

        private void FixedUpdate()
        {
            if (!HasAuthority)
                return;

            if (lockToGroundPlane)
            {
                if (enemyRigidbody.position.y < fallDeathHeight)
                {
                    networkHealth.MasterKillFromFall();
                    currentVelocity = Vector3.zero;
                    enemyRigidbody.velocity = Vector3.zero;
                    enemyRigidbody.useGravity = false;
                    enemyRigidbody.isKinematic = true;
                    return;
                }
                // Navigation never supplies a fake floor or overwrites falling Y.
                if (!HasGroundAt(enemyRigidbody.position, false))
                {
                    currentVelocity = Vector3.zero;
                    return;
                }
            }

            if (GetComponent<SpikesDemonCharge>() is SpikesDemonCharge chargingDemon && chargingDemon.ControlsMovement)
            { currentVelocity = Vector3.zero; return; }

            if (state == EnemyAIState.Dead || state == EnemyAIState.Attack ||
                state == EnemyAIState.Hurt || state == EnemyAIState.Neutral)
            {
                currentVelocity = Vector3.zero;
                return;
            }

            if (rangedAttack != null && rangedAttack.IsPreparingShot)
            {
                currentVelocity = Vector3.zero;
                return;
            }

            bool escaping = state == EnemyAIState.Flee || state == EnemyAIState.AvoidFire;
            Vector3 destination = escaping
                ? escapeDestination
                : state == EnemyAIState.Chase && targetHealth != null
                    ? targetHealth.transform.position
                    : patrolDestination;
            if (!escaping && state == EnemyAIState.Chase && rangedAttack != null &&
                rangedAttack.TryGetCircleDestination(targetHealth, out Vector3 circleDestination))
            {
                destination = circleDestination;
            }
            float speed = state == EnemyAIState.AvoidFire && behaviorProfile != null
                ? behaviorProfile.FireAvoidSpeed
                : state == EnemyAIState.Flee && behaviorProfile != null
                    ? behaviorProfile.FleeSpeed
                : state == EnemyAIState.Chase ? chaseSpeed : patrolSpeed;
            MoveTowards(destination, speed);
        }

        private void TickAuthority()
        {
            if (GetComponent<SpikesDemonCharge>() is SpikesDemonCharge chargingDemon && chargingDemon.ControlsMovement)
                return;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;

            if (state == EnemyAIState.Neutral && !enraged)
                return;

            if (state == EnemyAIState.Hurt)
            {
                if (now < temporaryStateUntil)
                    return;
                if (bowOwnsHurt)
                {
                    bowOwnsHurt = false;
                    temporaryStateUntil = bowResumeUntil;
                    SetState(bowResumeState);
                }
                else SetState(targetHealth != null ? EnemyAIState.Chase : EnemyAIState.Patrol);
            }

            bool fearsFire = behaviorProfile != null && behaviorProfile.AvoidFire &&
                !(behaviorProfile.IsRegularSpider && MotherSpiderAura.Protects(transform.position));
            if (fearsFire)
            {
                FireLightSource threat = fireThreat != null &&
                    fireThreat.Illuminates(transform.position, behaviorProfile.FireExitMargin)
                    ? fireThreat : FireLightSource.FindThreat(transform.position);
                if (threat != null)
                {
                    bool entering = state != EnemyAIState.AvoidFire || threat != fireThreat;
                    fireThreat = threat;
                    fireCommitUntil = now + behaviorProfile.FireCommitment;
                    if (entering || now >= nextFireRepath)
                    {
                        escapeDestination = FindEscapeDestination(threat.transform.position, behaviorProfile.FleeDistance);
                        nextFireRepath = now + behaviorProfile.FleeRepathInterval;
                    }
                    SetState(EnemyAIState.AvoidFire);
                    return;
                }
                if (state == EnemyAIState.AvoidFire && now < fireCommitUntil) return;
            }
            if (state == EnemyAIState.AvoidFire)
            {
                fireThreat = null;
                SetState(targetHealth != null ? EnemyAIState.Chase : EnemyAIState.Patrol);
            }
            if (state == EnemyAIState.Flee)
            {
                if (now < temporaryStateUntil) return;
                SetState(targetHealth != null ? EnemyAIState.Chase : EnemyAIState.Patrol);
            }

            if (state == EnemyAIState.Attack)
            {
                if (attackImpactPending && now >= attackImpactTime)
                {
                    attackImpactPending = false;
                    ResolveAttackImpact();
                }

                if (now >= attackEndTime)
                    SetState(targetHealth != null ? EnemyAIState.Chase : EnemyAIState.Patrol);
                return;
            }

            PlayerHealth nearestVisible = FindNearestVisiblePlayer(detectionRadius);
            if (nearestVisible != null)
            {
                targetHealth = nearestVisible;
                GetComponent<GoblinPackMember>()?.MasterAlertNearby(targetHealth);
                lostSightAt = -1d;
                SetState(EnemyAIState.Chase);
            }
            else if (targetHealth != null)
            {
                float distance = PlanarDistance(transform.position, targetHealth.transform.position);
                float distanceFromHome = PlanarDistance(spawnPosition, targetHealth.transform.position);
                if (distance > loseTargetDistance || distanceFromHome > maxChaseDistanceFromHome || targetHealth.IsDead)
                {
                    targetHealth = null;
                }
                else
                {
                    if (lostSightAt < 0d)
                        lostSightAt = now;
                    if (now - lostSightAt >= loseSightDelay)
                        targetHealth = null;
                }
            }

            if (targetHealth == null)
            {
                SetState(EnemyAIState.Patrol);
                if (behaviorProfile != null && behaviorProfile.IsRegularSpider &&
                    MotherSpiderAura.TryFindProtector(transform.position, out MotherSpiderAura mother) &&
                    Vector3.Distance(transform.position, mother.transform.position) > 3f)
                {
                    patrolDestination = mother.transform.position;
                }
                TickPatrolDestination();
                return;
            }

            if (behaviorProfile != null && behaviorProfile.FleeAtLowHealth &&
                networkHealth.CurrentHealth <= Mathf.CeilToInt(
                    networkHealth.EffectiveMaxHealth * behaviorProfile.FleeHealthFraction))
            {
                if (now >= nextFleeRepath)
                {
                    escapeDestination = FindEscapeDestination(
                        targetHealth.transform.position,
                        behaviorProfile.FleeDistance
                    );
                    nextFleeRepath = now + behaviorProfile.FleeRepathInterval;
                }
                temporaryStateUntil = nextFleeRepath;
                SetState(EnemyAIState.Flee);
                return;
            }

            float targetDistance = PlanarDistance(
                transform.position,
                targetHealth.transform.position
            );
            if (rangedAttack != null && rangedAttack.MasterTick(targetHealth))
                return;
            // The authored slam component owns Cyclops' single impact event.
            if (frameAnimator != null && GetComponent<CyclopsSmash>() != null)
                return;
            if (GetComponent<SpikesDemonCharge>() != null) return;
            // Staff's selected Heal/Ice cast owns its release, not generic melee.
            if (frameAnimator != null && GetComponent<GoblinStaffHealer>() != null) return;
            if (targetDistance <= attackRange && now >= nextAttackTime)
                BeginAttack(now);
        }

        private void TickPatrolDestination()
        {
            if (Vector3.Distance(transform.position, patrolDestination) > 0.2f)
                return;
            if (Time.time < waitUntil)
                return;

            waitUntil = Time.time + patrolWaitTime;
            ChooseNextPatrolDestination();
        }

        private void ChooseNextPatrolDestination()
        {
            if (patrolPoints != null && patrolPoints.Length > 0)
            {
                for (int attempt = 0; attempt < patrolPoints.Length; attempt++)
                {
                    patrolPointIndex = (patrolPointIndex + 1) % patrolPoints.Length;
                    if (patrolPoints[patrolPointIndex] != null &&
                        (!lockToGroundPlane || HasGroundAt(patrolPoints[patrolPointIndex].position)))
                    {
                        patrolDestination = patrolPoints[patrolPointIndex].position;
                        return;
                    }
                }
            }

            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * patrolRadius;
                Vector3 candidate = new Vector3(spawnPosition.x + offset.x, transform.position.y, spawnPosition.z + offset.y);
                if (lockToGroundPlane && !HasGroundAt(candidate)) continue;
                patrolDestination = candidate;
                return;
            }
            patrolDestination = transform.position;
        }

        private PlayerHealth FindNearestVisiblePlayer(float radius)
        {
            PlayerHealth nearest = null;
            float nearestDistance = radius;
            foreach (PlayerHealth health in PlayerTargetRegistry.ActivePlayers)
            {
                if (health == null || health.IsDead)
                    continue;

                float weightedDistance = Vector3.Distance(transform.position, health.transform.position) /
                    Mathf.Max(1f, health.GetComponent<PlayerStatusController>() != null
                        ? health.GetComponent<PlayerStatusController>().AggroMultiplier
                        : 1f);
                if (weightedDistance >= nearestDistance || !HasLineOfSight(health.transform))
                    continue;

                nearest = health;
                nearestDistance = weightedDistance;
            }
            return nearest;
        }

        private bool HasLineOfSight(Transform target)
        {
            if (target == null)
                return false;
            Vector3 origin = transform.position + Vector3.up * 0.35f;
            Vector3 destination = target.position + Vector3.up * 0.35f;
            return !Physics.Linecast(
                origin,
                destination,
                lineOfSightObstructions,
                QueryTriggerInteraction.Ignore
            );
        }

        private void MoveTowards(Vector3 destination, float speed)
        {
            speed*=GetComponent<EnemyLootCarrier>()?.SpeedMultiplier??1f;
            Vector3 direction = destination - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0025f)
            {
                currentVelocity = Vector3.zero;
                return;
            }

            Vector3 delta = Vector3.ClampMagnitude(direction, speed * Time.fixedDeltaTime);
            if (movementCollider != null && (!movementProbe.CanMove(movementCollider, delta, transform, null) ||
                lockToGroundPlane && !HasGroundAt(enemyRigidbody.position + delta)))
            {
                // Lightweight grounded steering: try short tangential alternatives
                // around a wall instead of pushing directly into it forever.
                // This is intentionally not a NavMesh replacement; it remains
                // bounded by the home leash and the authored floor support.
                bool foundAlternative = false;
                float currentDistance = PlanarDistance(transform.position, destination);
                for (int i = 0; i < steeringAngles.Length; i++)
                {
                    Vector3 candidate = Quaternion.Euler(0f, steeringAngles[i], 0f) * delta;
                    Vector3 candidatePosition = enemyRigidbody.position + candidate;
                    if (!movementProbe.CanMove(movementCollider, candidate, transform, null))
                        continue;
                    if (lockToGroundPlane && !HasGroundAt(candidatePosition))
                        continue;
                    if (PlanarDistance(candidatePosition, destination) >= currentDistance - 0.001f)
                        continue;
                    delta = candidate;
                    foundAlternative = true;
                    break;
                }
                if (!foundAlternative)
                {
                    currentVelocity = Vector3.zero;
                    return;
                }
            }
            Vector3 next = enemyRigidbody.position + delta;
            if (lockToGroundPlane)
            {
                if (!HasGroundAt(next))
                {
                    currentVelocity = Vector3.zero;
                    return;
                }
            }
            currentVelocity = delta / Time.fixedDeltaTime;
            enemyRigidbody.MovePosition(next);
        }

        public bool SupportsExternalStep(Vector3 worldPosition) =>
            !lockToGroundPlane || HasGroundAt(worldPosition);
        public bool LocksGroundPlane => lockToGroundPlane;

        public bool TryGetGroundDestination(Vector3 hint, out Vector3 destination)
        {
            destination = hint;
            if (!lockToGroundPlane) return true;
            if (movementCollider == null) return false;
            Bounds bounds = PlanarCollisionProbe.PhysicsBounds(movementCollider);
            float rootToFoot = enemyRigidbody.position.y - bounds.min.y;
            int count = Physics.RaycastNonAlloc(hint + Vector3.up*groundProbeHeight, Vector3.down,
                groundHits, groundProbeDistance, groundSupportMask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i=0;i<count;i++)
            {
                Collider floor = groundHits[i].collider;
                if (floor == null || floor.transform.IsChildOf(transform) || groundHits[i].normal.y < .55f ||
                    floor.attachedRigidbody != null && !floor.attachedRigidbody.isKinematic) continue;
                if (groundHits[i].distance >= nearest) continue;
                nearest = groundHits[i].distance;
                destination.y = groundHits[i].point.y + rootToFoot;
            }
            return nearest < float.MaxValue && HasGroundAt(destination);
        }

        private static readonly float[] steeringAngles = { 30f, -30f, 60f, -60f, 90f, -90f };

        private bool HasGroundAt(Vector3 worldPosition, bool entireFootprint = true)
        {
            if (movementCollider == null) return false;
            Bounds bounds = PlanarCollisionProbe.PhysicsBounds(movementCollider);
            Vector3 delta = worldPosition - (enemyRigidbody != null ? enemyRigidbody.position : transform.position);
            Vector3 foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) + delta;
            if (!GroundSample(foot)) return false;
            if (!entireFootprint) return true;
            float x = bounds.extents.x * .8f, z = bounds.extents.z * .8f;
            return GroundSample(foot + Vector3.right*x) && GroundSample(foot - Vector3.right*x) &&
                GroundSample(foot + Vector3.forward*z) && GroundSample(foot - Vector3.forward*z);
        }

        private bool GroundSample(Vector3 foot)
        {
            float lift = Mathf.Min(groundProbeHeight, groundHeightTolerance + .05f);
            int count = Physics.RaycastNonAlloc(foot + Vector3.up*lift, Vector3.down, groundHits,
                Mathf.Min(groundProbeDistance, lift + groundHeightTolerance), groundSupportMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider candidate = groundHits[i].collider;
                if (candidate == null || candidate.transform == transform || candidate.transform.IsChildOf(transform))
                    continue;
                if (candidate.attachedRigidbody != null && !candidate.attachedRigidbody.isKinematic) continue;
                if (groundHits[i].normal.y >= .55f && Mathf.Abs(groundHits[i].point.y-foot.y) <= groundHeightTolerance) return true;
            }
            return false;
        }

        private void BeginAttack(double now)
        {
            if (frameAnimator != null && targetHealth != null)
            {
                Vector3 offset = targetHealth.transform.position - transform.position;
                if (offset.x * offset.x + offset.z * offset.z > 0.001f)
                    presentationFacing = new Vector2(offset.x, offset.z).normalized;
            }
            attackSequence++;
            presentationStateStartedAt = now;
            SetState(EnemyAIState.Attack);
            currentVelocity = Vector3.zero;
            nextAttackTime = now + attackCooldown;
            attackImpactTime = now + attackImpactDelay;
            attackEndTime = now + Mathf.Max(attackRecovery, attackImpactDelay + 0.05f);
            attackImpactPending = true;

            if (animator != null && frameAnimator == null)
                animator.SetTrigger(AttackTrigger);
            if (spriteAnimator != null)
                spriteAnimator.PlayAttack(attackSequence);
        }

        private void ResolveAttackImpact()
        {
            if (targetHealth == null || targetHealth.IsDead)
                return;

            Vector3 targetOffset = targetHealth.transform.position - transform.position;
            // Top-down melee reach is measured on the gameplay plane. A small
            // vertical difference (for example during a jump) must not make a
            // spider's bite silently miss solely because Vector3.Distance grew.
            if (Mathf.Abs(targetOffset.y) > 2f ||
                PlanarDistance(transform.position, targetHealth.transform.position) > attackRange + 0.35f)
            {
                return;
            }
            if (!HasLineOfSight(targetHealth.transform))
                return;

            if (targetHealth.MasterTakeDamage(attackDamage,this) && behaviorProfile != null &&
                behaviorProfile.AppliedStatusDuration > 0f)
            {
                PlayerStatusController statuses = targetHealth.GetComponent<PlayerStatusController>();
                if (behaviorProfile.AppliedStatus == PlayerStatusType.Poison &&
                    behaviorProfile.StatusHitsRequired > 1)
                {
                    statuses?.MasterAddPoisonBuildup(
                        1,
                        behaviorProfile.StatusHitsRequired,
                        behaviorProfile.StatusBuildupResetDelay,
                        behaviorProfile.AppliedStatusDuration,this
                    );
                }
                else
                {
                    statuses?.MasterApply(
                        behaviorProfile.AppliedStatus,
                        behaviorProfile.AppliedStatusDuration,this
                    );
                }
            }
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            Vector2 delta = new Vector2(b.x - a.x, b.z - a.z);
            return delta.magnitude;
        }

        private void SetState(EnemyAIState nextState)
        {
            if (state == nextState)
                return;
            if (state == EnemyAIState.Attack && nextState != EnemyAIState.Attack) attackImpactPending = false;
            state = nextState;
            presentationStateStartedAt = EnemySpriteAnimator.Clock;
            if (state == EnemyAIState.Dead)
            {
                bowOwnsHurt = false; bowReactionUntil = bowProtectedUntil = 0;
                targetHealth = null;
                attackImpactPending = false;
                currentVelocity = Vector3.zero;
                if (enemyRigidbody != null)
                    enemyRigidbody.velocity = Vector3.zero;
            }
            UpdatePresentation();
        }

        private void UpdatePresentation()
        {
            if (frameAnimator != null)
            {
                if (HasAuthority && state != EnemyAIState.Attack && state != EnemyAIState.Hurt &&
                    state != EnemyAIState.Dead && new Vector2(currentVelocity.x, currentVelocity.z).sqrMagnitude > 0.003f)
                    presentationFacing = new Vector2(currentVelocity.x, currentVelocity.z).normalized;
                SpikesDemonCharge demon=GetComponent<SpikesDemonCharge>();
                if (state != EnemyAIState.Dead && EnemySpriteAnimator.Clock < bowReactionUntil)
                    frameAnimator.PresentAction(EnemySpriteAction.Hurt, presentationFacing, bowReactionStarted, (float)(bowReactionUntil-bowReactionStarted));
                else if (demon == null || !demon.Present(frameAnimator))
                    frameAnimator.Present(currentVelocity, state, presentationFacing,
                        presentationStateStartedAt, attackSequence);
            }
            if (animator != null && frameAnimator == null)
            {
                animator.SetFloat(SpeedParameter, currentVelocity.magnitude);
                animator.SetBool(ChasingParameter, state == EnemyAIState.Chase);
                animator.SetBool(DeadParameter, state == EnemyAIState.Dead);
            }
            if (spriteAnimator != null)
                spriteAnimator.SetMovement(currentVelocity, state);
            if (proceduralAnimator != null)
                proceduralAnimator.SetMovement(currentVelocity, state);
        }

        private void OnHealthChanged(int current, int maximum)
        {
            if (current <= 0)
                SetState(EnemyAIState.Dead);
        }

        private void OnHitReceived(int damage)
        {
            if (!HasAuthority || networkHealth == null || networkHealth.IsDead)
                return;

            bowOwnsHurt = false; bowReactionUntil = 0;
            enraged = true;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            bool lowHealth = behaviorProfile != null && behaviorProfile.FleeAtLowHealth &&
                networkHealth.CurrentHealth <= Mathf.CeilToInt(
                    networkHealth.EffectiveMaxHealth * behaviorProfile.FleeHealthFraction);

            if (targetHealth != null)
            {
                escapeDestination = FindEscapeDestination(
                    targetHealth.transform.position,
                    behaviorProfile != null ? behaviorProfile.FleeDistance : 4f
                );
            }
            else
            {
                escapeDestination = transform.position + transform.right * 3f;
            }

            temporaryStateUntil = now + (lowHealth
                ? behaviorProfile.FleeDuration
                : behaviorProfile != null ? behaviorProfile.HurtPause : 0.2f);
            presentationStateStartedAt = now;
            SetState(lowHealth ? EnemyAIState.Flee : EnemyAIState.Hurt);

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                photonView.RPC(nameof(RPC_PlayHurtReaction), RpcTarget.All);
            else
                PlayHurtReaction();
        }

        // Uses the existing Hurt state and attack cancellation rules. Protection is
        // enemy-owned, so arrows from multiple players cannot extend the same pause.
        private void OnBowHitReceived(float duration, float protection)
        {
            if (!HasAuthority || !IsAlive || float.IsNaN(duration) || float.IsInfinity(duration)) return;
            enraged = true;
            double now = EnemySpriteAnimator.Clock;
            if (now < bowProtectedUntil) return; // Health/audio still accepted; never restart Hurt.
            duration = Mathf.Clamp(duration * bowHitstunMultiplier, 0f, .5f);
            if (duration <= 0) return;
            bowReactionStarted = now; bowReactionUntil = now + duration;
            bowProtectedUntil = bowReactionUntil + Mathf.Clamp(protection, 0f, 5f);
            var demon = GetComponent<SpikesDemonCharge>();
            bool preserveAttack = resistBowDuringAttack && state == EnemyAIState.Attack;
            if (demon == null && !preserveAttack && state != EnemyAIState.Hurt)
            {
                bowResumeState = state == EnemyAIState.Flee || state == EnemyAIState.AvoidFire ? state :
                    targetHealth != null ? EnemyAIState.Chase : EnemyAIState.Patrol;
                bowResumeUntil = temporaryStateUntil;
                if (behaviorProfile != null && behaviorProfile.FleeAtLowHealth &&
                    networkHealth.EffectiveHealth <= Mathf.CeilToInt(networkHealth.EffectiveMaxHealth * behaviorProfile.FleeHealthFraction))
                {
                    escapeDestination = targetHealth != null ? FindEscapeDestination(targetHealth.transform.position, behaviorProfile.FleeDistance) : transform.position + transform.right * 3f;
                    bowResumeState = EnemyAIState.Flee; bowResumeUntil = bowReactionUntil + behaviorProfile.FleeDuration;
                }
                bowOwnsHurt = true; temporaryStateUntil = bowReactionUntil;
                currentVelocity = Vector3.zero;
                if(enemyRigidbody != null) { var v=enemyRigidbody.velocity; enemyRigidbody.velocity=new Vector3(0,v.y,0); }
                SetState(EnemyAIState.Hurt);
            }
            UpdatePresentation();
            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                photonView.RPC(nameof(RPC_BowReaction), RpcTarget.Others, bowReactionStarted, bowReactionUntil,
                    bowProtectedUntil, bowOwnsHurt, (int)bowResumeState, bowResumeUntil);
            PlayHurtReaction();
        }
        [PunRPC]
        private void RPC_BowReaction(double start, double until, double protectedUntil, bool pauses,
            int resumeState, double resumeUntil, PhotonMessageInfo info)
        {
            if (info.Sender == null || !info.Sender.IsMasterClient || networkHealth.IsDead || start < bowReactionStarted || (start == bowReactionStarted && until <= bowReactionUntil)) return;
            bowReactionStarted=start;bowReactionUntil=until;bowProtectedUntil=protectedUntil;
            bowOwnsHurt=pauses;bowResumeState=(EnemyAIState)resumeState;bowResumeUntil=resumeUntil;
            if(pauses){temporaryStateUntil=until;state=EnemyAIState.Hurt;currentVelocity=Vector3.zero;}
            UpdatePresentation();PlayHurtReaction();
        }

        [PunRPC]
        private void RPC_PlayHurtReaction() => PlayHurtReaction();

        private void PlayHurtReaction()
        {
            if (reactionAudioSource != null && hurtShriek != null)
                reactionAudioSource.PlayOneShot(hurtShriek);
            if (spriteAnimator != null)
                spriteAnimator.PlayHurt();
        }

        private void ConfigureAuthority()
        {
            if (enemyRigidbody == null)
                return;

            enemyRigidbody.useGravity = HasAuthority && lockToGroundPlane;
            RigidbodyConstraints constraints =
                authoredConstraints | RigidbodyConstraints.FreezeRotation;
            if (lockToGroundPlane)
                constraints &= ~RigidbodyConstraints.FreezePositionY;
            enemyRigidbody.constraints = constraints;
            enemyRigidbody.isKinematic = !HasAuthority;
            enemyRigidbody.interpolation = HasAuthority
                ? RigidbodyInterpolation.Interpolate
                : RigidbodyInterpolation.None;
        }

        private void ConfigureArchetypeFromPrefabName()
        {
            string normalized = gameObject.name.Replace("(Clone)", string.Empty)
                .Replace("_", string.Empty).ToLowerInvariant();
            EnemyArchetype archetype = EnemyArchetype.BrownSpider;
            if (normalized.Contains("redblack")) archetype = EnemyArchetype.RedBlackSpider;
            else if (normalized.Contains("green")) archetype = EnemyArchetype.GreenSpider;
            else if (normalized.Contains("white")) archetype = EnemyArchetype.WhiteSpider;
            else if (normalized.Contains("mother")) archetype = EnemyArchetype.MotherSpider;
            else if (normalized.Contains("goblinsword")) archetype = EnemyArchetype.GoblinSword;
            else if (normalized.Contains("goblinbow")) archetype = EnemyArchetype.GoblinBow;
            else if (normalized.Contains("goblinstaff")) archetype = EnemyArchetype.GoblinStaff;
            else if (normalized.Contains("cyclops")) archetype = EnemyArchetype.Cyclops;
            else if (normalized.Contains("spikesdemon")) archetype = EnemyArchetype.SpikesDemon;

            // Existing serialized profiles are authoritative: do not erase Inspector tuning on Awake.
            if (runtimeProfile) behaviorProfile.ConfigureRuntime(archetype);
            else archetype = behaviorProfile.Archetype;
            SpriteRenderer renderer = GetComponentInChildren<SpriteRenderer>(true);
            bool nonSpider = archetype >= EnemyArchetype.GoblinSword;

            switch (archetype)
            {
                case EnemyArchetype.BrownSpider:
                    networkHealth.ConfigureRuntime(3, 1);
                    if (renderer != null) renderer.color = new Color(0.68f, 0.45f, 0.25f);
                    break;
                case EnemyArchetype.RedBlackSpider:
                    networkHealth.ConfigureRuntime(4, 1);
                    if (renderer != null) renderer.color = new Color(0.68f, 0.12f, 0.1f);
                    break;
                case EnemyArchetype.GreenSpider:
                    networkHealth.ConfigureRuntime(4, 1);
                    if (runtimeProfile) { chaseSpeed = 2.9f; patrolSpeed = 1.15f; }
                    if (renderer != null) renderer.color = new Color(0.24f, 0.72f, 0.3f);
                    rangedAttack = GetOrAdd<EnemyRangedAttack>();
                    rangedAttack.ConfigureRuntime(
                        "Prefabs/Enemies/Projectiles/WebProjectile", 4.2f, 2f, 0,
                        PlayerStatusType.Webbed, 2.25f);
                    break;
                case EnemyArchetype.WhiteSpider:
                    networkHealth.ConfigureRuntime(8, 2);
                    if (renderer != null) renderer.color = new Color(0.9f, 0.95f, 1f);
                    rangedAttack = GetOrAdd<EnemyRangedAttack>();
                    rangedAttack.ConfigureRuntime(
                        "Prefabs/Enemies/Projectiles/MagicProjectile", 5.5f, 2.2f, 2,
                        PlayerStatusType.Stun, 0f, 0.8f);
                    GetOrAdd<WhiteSpiderAbilities>();
                    break;
                case EnemyArchetype.MotherSpider:
                    networkHealth.ConfigureRuntime(12, 2);
                    if (runtimeProfile) { chaseSpeed = 0.8f; patrolSpeed = 0.45f; }
                    if (renderer != null)
                    {
                        renderer.color = new Color(0.38f, 0.16f, 0.43f);
                        renderer.transform.localScale = Vector3.one * 2.15f;
                    }
                    GetOrAdd<MotherSpiderAura>();
                    GetOrAdd<SpiderEggSpawner>();
                    break;
                case EnemyArchetype.GoblinSword:
                    networkHealth.ConfigureRuntime(5, 1);
                    attackDamage = 2;
                    chaseSpeed = 1.8f;
                    GetOrAdd<GoblinPackMember>();
                    break;
                case EnemyArchetype.GoblinBow:
                    networkHealth.ConfigureRuntime(4, 1);
                    GetOrAdd<GoblinPackMember>();
                    rangedAttack = GetOrAdd<EnemyRangedAttack>();
                    rangedAttack.ConfigureRuntime(
                        "Prefabs/Enemies/Projectiles/ArrowProjectile", 5f, 1.8f, 1,
                        PlayerStatusType.Stun, 0f);
                    break;
                case EnemyArchetype.GoblinStaff:
                    networkHealth.ConfigureRuntime(4, 1);
                    GetOrAdd<GoblinPackMember>();
                    GetOrAdd<GoblinStaffHealer>();
                    break;
                case EnemyArchetype.Cyclops:
                    networkHealth.ConfigureRuntime(12, 2);
                    chaseSpeed = 1.05f;
                    attackDamage = 2;
                    GetOrAdd<CyclopsSmash>();
                    break;
                case EnemyArchetype.SpikesDemon:
                    networkHealth.ConfigureRuntime(10, 1);
                    networkHealth.MasterSetDamageable(false);
                    SpikesDemonCharge charge = GetOrAdd<SpikesDemonCharge>();
                    charge.ConfigureRuntime(EnsureRuntimeWeakPoint());
                    break;
            }

            if (nonSpider && renderer != null)
            {
                if (spriteAnimator != null)
                    spriteAnimator.enabled = false;
                if (frameAnimator != null)
                {
                    // Authored clips own the renderer; do not replace their sprites
                    // or add the legacy transform/deformation animation driver.
                    if (proceduralAnimator != null)
                    {
                        proceduralAnimator.enabled = false;
                        proceduralAnimator = null;
                    }
                    renderer.color = Color.white;
                }
                else
                {
                    if (proceduralAnimator == null)
                        proceduralAnimator = GetOrAdd<EnemyProceduralAnimator>();
                    string spriteName = archetype == EnemyArchetype.GoblinSword ? "GoblinSword" :
                        archetype == EnemyArchetype.GoblinBow ? "GoblinBow" :
                        archetype == EnemyArchetype.GoblinStaff ? "GoblinStaff" :
                        archetype == EnemyArchetype.Cyclops ? "Cyclops" : "SpikesDemon";
                    Sprite placeholder = Resources.Load<Sprite>("EnemyPlaceholders/" + spriteName);
                    if (placeholder != null) renderer.sprite = placeholder;
                    renderer.color = Color.white;
                    proceduralAnimator.ConfigureFrames(spriteName);
                    proceduralAnimator.SetMovement(Vector3.zero, state);
                }
            }

            if (hurtShriek == null)
                hurtShriek = Resources.Load<AudioClip>("Audio/FX/Enemies/Spider_HurtShriek_01");
            if (reactionAudioSource == null)
            {
                reactionAudioSource = gameObject.AddComponent<AudioSource>();
                reactionAudioSource.playOnAwake = false;
                reactionAudioSource.loop = false;
                reactionAudioSource.spatialBlend = 1f;
                AudioSource[] sceneSources = FindObjectsOfType<AudioSource>();
                for (int i = 0; i < sceneSources.Length; i++)
                {
                    if (sceneSources[i] != reactionAudioSource &&
                        sceneSources[i].outputAudioMixerGroup != null &&
                        sceneSources[i].outputAudioMixerGroup.name == "FX")
                    {
                        reactionAudioSource.outputAudioMixerGroup =
                            sceneSources[i].outputAudioMixerGroup;
                        break;
                    }
                }
            }
        }

        private T GetOrAdd<T>() where T : Component
        {
            T component = GetComponent<T>();
            return component != null ? component : gameObject.AddComponent<T>();
        }

        private GameObject EnsureRuntimeWeakPoint()
        {
            Transform existing = transform.Find("WeakPoint");
            if (existing != null)
                return existing.gameObject;
            GameObject weakPoint = new GameObject("WeakPoint");
            weakPoint.layer = gameObject.layer;
            weakPoint.transform.SetParent(transform, false);
            weakPoint.transform.localPosition = new Vector3(0f, 0.55f, -0.18f);
            SphereCollider weakCollider = weakPoint.AddComponent<SphereCollider>();
            weakCollider.radius = 0.28f;
            weakCollider.isTrigger = true;
            weakPoint.AddComponent<SpikesWeakPointDamageable>();
            SpriteRenderer weakRenderer = weakPoint.AddComponent<SpriteRenderer>();
            weakRenderer.sprite = Resources.GetBuiltinResource<Sprite>("UI/Skin/Knob.psd");
            weakRenderer.color = new Color(1f, 0.42f, 0.05f);
            weakRenderer.sortingOrder = 8;
            weakPoint.transform.localScale = Vector3.one * 0.35f;
            return weakPoint;
        }

        public void MasterPlayActionPose(float duration)
        {
            if (!HasAuthority) return;
            if (proceduralAnimator != null)
                proceduralAnimator.PlayActionPose(duration);
            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                photonView.RPC(nameof(RPC_PlayProceduralActionPose), RpcTarget.Others, duration);
        }

        [PunRPC]
        private void RPC_PlayProceduralActionPose(float duration)
        {
            if (proceduralAnimator != null)
                proceduralAnimator.PlayActionPose(duration);
        }

        public void MasterForceTarget(PlayerHealth target)
        {
            if (!HasAuthority || target == null || target.IsDead)
                return;
            targetHealth = target;
            lostSightAt = -1d;
            if (state != EnemyAIState.Attack && state != EnemyAIState.Hurt)
                SetState(EnemyAIState.Chase);
        }

        private Vector3 FindEscapeDestination(Vector3 threatPosition, float distance)
        {
            Vector3 away = transform.position - threatPosition;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = transform.right;
            away.Normalize();

            float safeDistance = Mathf.Max(0.5f, distance);
            // Footprint sweeps, including Default-layer boundaries. Prefer a
            // short safe retreat over an unchecked fallback through a wall.
            for (float step = safeDistance; step >= 0.25f; step *= 0.5f)
            for (int attempt = 0; attempt < 7; attempt++)
            {
                float angle = attempt == 0 ? 0f : (attempt % 2 == 0 ? 1f : -1f) *
                    (30f * ((attempt + 1) / 2));
                Vector3 candidateDirection = Quaternion.Euler(0f, angle, 0f) * away;
                if (movementCollider != null && movementProbe.CanMove(movementCollider,
                    candidateDirection * step, transform, null))
                {
                    return transform.position + candidateDirection * step;
                }
            }
            return transform.position;
        }

        public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
        {
            ConfigureAuthority();
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(transform.position);
                stream.SendNext(currentVelocity);
                stream.SendNext((int)state);
                stream.SendNext(attackSequence);
                stream.SendNext(bowReactionStarted);stream.SendNext(bowReactionUntil);stream.SendNext(bowProtectedUntil);
                stream.SendNext(bowOwnsHurt);stream.SendNext((int)bowResumeState);stream.SendNext(bowResumeUntil);stream.SendNext(temporaryStateUntil);
                if (frameAnimator != null)
                {
                    stream.SendNext(presentationFacing);
                    stream.SendNext(presentationStateStartedAt);
                }
            }
            else
            {
                synchronizedPosition = (Vector3)stream.ReceiveNext();
                currentVelocity = (Vector3)stream.ReceiveNext();
                state = (EnemyAIState)(int)stream.ReceiveNext();
                int newSequence = (int)stream.ReceiveNext();
                bowReactionStarted=(double)stream.ReceiveNext();bowReactionUntil=(double)stream.ReceiveNext();bowProtectedUntil=(double)stream.ReceiveNext();
                bowOwnsHurt=(bool)stream.ReceiveNext();bowResumeState=(EnemyAIState)(int)stream.ReceiveNext();bowResumeUntil=(double)stream.ReceiveNext();temporaryStateUntil=(double)stream.ReceiveNext();
                if (frameAnimator != null)
                {
                    presentationFacing = (Vector2)stream.ReceiveNext();
                    presentationStateStartedAt = (double)stream.ReceiveNext();
                    attackSequence = newSequence;
                    UpdatePresentation();
                }
                if (newSequence > receivedAttackSequence && spriteAnimator != null)
                    spriteAnimator.PlayAttack(newSequence);
                receivedAttackSequence = newSequence;
            }
        }
    }
}
