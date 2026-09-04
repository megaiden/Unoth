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
        [Min(0.1f)] [SerializeField] private float chaseSpeed = 2.1f;
        [SerializeField] private LayerMask lineOfSightObstructions = 18432;

        [Header("Ground Plane")]
        [Tooltip("Keeps this enemy on the Y level where it spawned.")]
        [SerializeField] private bool lockToGroundPlane = true;

        [Header("Attack")]
        [Min(0.25f)] [SerializeField] private float attackRange = 1.05f;
        [Min(0.1f)] [SerializeField] private float attackCooldown = 1.25f;
        [Range(0.05f, 1f)] [SerializeField] private float attackImpactDelay = 0.32f;
        [Range(0.1f, 1.5f)] [SerializeField] private float attackRecovery = 0.62f;
        [Min(1)] [SerializeField] private int attackDamage = 1;

        [Header("References")]
        [SerializeField] private Rigidbody enemyRigidbody;
        [SerializeField] private NetworkHealth networkHealth;
        [SerializeField] private Animator animator;
        [SerializeField] private SpiderSpriteAnimator spriteAnimator;
        [SerializeField] private EnemyBehaviorProfile behaviorProfile;
        [SerializeField] private AudioSource reactionAudioSource;
        [SerializeField] private AudioClip hurtShriek;
        [SerializeField] private EnemyRangedAttack rangedAttack;

        private static readonly int SpeedParameter = Animator.StringToHash("Speed");
        private static readonly int ChasingParameter = Animator.StringToHash("IsChasing");
        private static readonly int AttackTrigger = Animator.StringToHash("Attack");
        private static readonly int DeadParameter = Animator.StringToHash("Dead");

        private Vector3 spawnPosition;
        private float groundY;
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

        public EnemyAIState State => state;
        public Vector3 CurrentVelocity => currentVelocity;
        public PlayerHealth CurrentTarget => targetHealth;
        public bool HasMasterAuthority => HasAuthority;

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
            if (behaviorProfile == null)
                behaviorProfile = GetComponent<EnemyBehaviorProfile>();
            if (behaviorProfile == null)
                behaviorProfile = gameObject.AddComponent<EnemyBehaviorProfile>();
            if (reactionAudioSource == null)
                reactionAudioSource = GetComponent<AudioSource>();
            if (rangedAttack == null)
                rangedAttack = GetComponent<EnemyRangedAttack>();

            authoredConstraints = enemyRigidbody.constraints;

            ConfigureArchetypeFromPrefabName();

            spawnPosition = transform.position;
            groundY = spawnPosition.y;
            synchronizedPosition = transform.position;
            ChooseNextPatrolDestination();
        }

        public override void OnEnable()
        {
            base.OnEnable();
            if (networkHealth != null)
            {
                networkHealth.HealthChanged += OnHealthChanged;
                networkHealth.HitReceived += OnHitReceived;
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
            if (networkHealth != null)
            {
                networkHealth.HealthChanged -= OnHealthChanged;
                networkHealth.HitReceived -= OnHitReceived;
            }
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
                Vector3 remoteTarget = synchronizedPosition;
                if (lockToGroundPlane)
                    remoteTarget.y = groundY;
                Vector3 remotePosition = Vector3.Lerp(
                    transform.position,
                    remoteTarget,
                    12f * Time.deltaTime
                );
                if (lockToGroundPlane)
                    remotePosition.y = groundY;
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

            if (state == EnemyAIState.Dead || state == EnemyAIState.Attack ||
                state == EnemyAIState.Hurt || state == EnemyAIState.Neutral)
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
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;

            if (state == EnemyAIState.Neutral && !enraged)
                return;

            if (state == EnemyAIState.Hurt || state == EnemyAIState.Flee ||
                state == EnemyAIState.AvoidFire)
            {
                if (now < temporaryStateUntil)
                    return;
                SetState(targetHealth != null ? EnemyAIState.Chase : EnemyAIState.Patrol);
            }

            if (behaviorProfile != null && behaviorProfile.AvoidFire &&
                !MotherSpiderAura.Protects(transform.position))
            {
                FireLightSource threat = FireLightSource.FindThreat(transform.position);
                if (threat != null)
                {
                    escapeDestination = FindEscapeDestination(
                        threat.transform.position,
                        behaviorProfile.FleeDistance
                    );
                    temporaryStateUntil = now + 0.35f;
                    SetState(EnemyAIState.AvoidFire);
                    return;
                }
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
                float distance = Vector3.Distance(transform.position, targetHealth.transform.position);
                if (distance > loseTargetDistance || targetHealth.IsDead)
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
                    networkHealth.MaxHealth * behaviorProfile.FleeHealthFraction))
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

            float targetDistance = Vector3.Distance(
                transform.position,
                targetHealth.transform.position
            );
            if (rangedAttack != null && rangedAttack.MasterTick(targetHealth))
                return;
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
                    if (patrolPoints[patrolPointIndex] != null)
                    {
                        patrolDestination = patrolPoints[patrolPointIndex].position;
                        return;
                    }
                }
            }

            Vector2 offset = Random.insideUnitCircle * patrolRadius;
            patrolDestination = spawnPosition + new Vector3(offset.x, 0f, offset.y);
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
            Vector3 direction = destination - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0025f)
            {
                currentVelocity = Vector3.zero;
                return;
            }

            currentVelocity = direction.normalized * speed;
            Vector3 next = enemyRigidbody.position + currentVelocity * Time.fixedDeltaTime;
            if (lockToGroundPlane)
                next.y = groundY;
            enemyRigidbody.MovePosition(next);
        }

        private void BeginAttack(double now)
        {
            SetState(EnemyAIState.Attack);
            currentVelocity = Vector3.zero;
            nextAttackTime = now + attackCooldown;
            attackImpactTime = now + attackImpactDelay;
            attackEndTime = now + Mathf.Max(attackRecovery, attackImpactDelay + 0.05f);
            attackImpactPending = true;
            attackSequence++;

            if (animator != null)
                animator.SetTrigger(AttackTrigger);
            if (spriteAnimator != null)
                spriteAnimator.PlayAttack(attackSequence);
        }

        private void ResolveAttackImpact()
        {
            if (targetHealth == null || targetHealth.IsDead)
                return;
            if (Vector3.Distance(transform.position, targetHealth.transform.position) >
                attackRange + 0.35f)
            {
                return;
            }
            if (!HasLineOfSight(targetHealth.transform))
                return;

            if (targetHealth.MasterTakeDamage(attackDamage) && behaviorProfile != null &&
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
                        behaviorProfile.AppliedStatusDuration
                    );
                }
                else
                {
                    statuses?.MasterApply(
                        behaviorProfile.AppliedStatus,
                        behaviorProfile.AppliedStatusDuration
                    );
                }
            }
        }

        private void SetState(EnemyAIState nextState)
        {
            if (state == nextState)
                return;
            state = nextState;
            if (state == EnemyAIState.Dead)
            {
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
            if (animator != null)
            {
                animator.SetFloat(SpeedParameter, currentVelocity.magnitude);
                animator.SetBool(ChasingParameter, state == EnemyAIState.Chase);
                animator.SetBool(DeadParameter, state == EnemyAIState.Dead);
            }
            if (spriteAnimator != null)
                spriteAnimator.SetMovement(currentVelocity, state);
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

            enraged = true;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            bool lowHealth = behaviorProfile != null && behaviorProfile.FleeAtLowHealth &&
                networkHealth.CurrentHealth <= Mathf.CeilToInt(
                    networkHealth.MaxHealth * behaviorProfile.FleeHealthFraction);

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
            SetState(lowHealth ? EnemyAIState.Flee : EnemyAIState.Hurt);

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                photonView.RPC(nameof(RPC_PlayHurtReaction), RpcTarget.All);
            else
                PlayHurtReaction();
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

            enemyRigidbody.useGravity = false;
            RigidbodyConstraints constraints =
                authoredConstraints | RigidbodyConstraints.FreezeRotation;
            if (lockToGroundPlane)
                constraints |= RigidbodyConstraints.FreezePositionY;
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

            behaviorProfile.ConfigureRuntime(archetype);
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
                    chaseSpeed = 2.9f;
                    patrolSpeed = 1.15f;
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
                    chaseSpeed = 0.8f;
                    patrolSpeed = 0.45f;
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
                string spriteName = archetype == EnemyArchetype.GoblinSword ? "GoblinSword" :
                    archetype == EnemyArchetype.GoblinBow ? "GoblinBow" :
                    archetype == EnemyArchetype.GoblinStaff ? "GoblinStaff" :
                    archetype == EnemyArchetype.Cyclops ? "Cyclops" : "SpikesDemon";
                Sprite placeholder = Resources.Load<Sprite>("EnemyPlaceholders/" + spriteName);
                if (placeholder != null) renderer.sprite = placeholder;
                renderer.color = Color.white;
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

            Vector3 origin = transform.position + Vector3.up * 0.3f;
            float safeDistance = Mathf.Max(0.5f, distance);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                float angle = attempt == 0 ? 0f : (attempt % 2 == 0 ? 1f : -1f) *
                    (25f + 20f * (attempt / 2));
                Vector3 candidateDirection = Quaternion.Euler(0f, angle, 0f) * away;
                if (!Physics.Raycast(origin, candidateDirection, safeDistance,
                    lineOfSightObstructions, QueryTriggerInteraction.Ignore))
                {
                    return transform.position + candidateDirection * safeDistance;
                }
            }
            return transform.position + away * 0.75f;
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
            }
            else
            {
                synchronizedPosition = (Vector3)stream.ReceiveNext();
                if (lockToGroundPlane)
                    synchronizedPosition.y = groundY;
                currentVelocity = (Vector3)stream.ReceiveNext();
                state = (EnemyAIState)(int)stream.ReceiveNext();
                int newSequence = (int)stream.ReceiveNext();
                if (newSequence > receivedAttackSequence && spriteAnimator != null)
                    spriteAnimator.PlayAttack(newSequence);
                receivedAttackSequence = newSequence;
            }
        }
    }
}
