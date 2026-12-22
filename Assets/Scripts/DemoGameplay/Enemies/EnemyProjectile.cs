using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    [RequireComponent(typeof(PhotonView))]
    [RequireComponent(typeof(SphereCollider))]
    public class EnemyProjectile : MonoBehaviourPun, IPunObservable
    {
        [Min(0.1f)] [SerializeField] private float speed = 5f;
        [Min(0.1f)] [SerializeField] private float lifetime = 5f;
        [Min(0)] [SerializeField] private int damage = 1;
        [Min(0f)] [SerializeField] private float areaRadius;
        [SerializeField] private PlayerStatusType status;
        [Min(0f)] [SerializeField] private float statusDuration;
        [SerializeField] private LayerMask impactLayers = 18432;
        [SerializeField] private int sourceViewId;
        private EnemyAIController offlineSource;
        public EnemyAIController DamageSource => sourceViewId>0?PhotonView.Find(sourceViewId)?.GetComponent<EnemyAIController>():offlineSource;

        private Vector3 direction;
        private Vector3 synchronizedPosition;
        private double expiresAt;

        private Transform arrowVisual;
        private SpriteRenderer arrowRenderer;
        private Camera localCamera;
        private bool isArrow;
        private bool isIce;
        private bool isWeb;
        private SphereCollider projectileCollider;
        private bool UsesSweep => isArrow || isIce || isWeb;
        private readonly Collider[] initialOverlaps = new Collider[32];
        private bool arrowImpacted;
        private readonly RaycastHit[] arrowSweepHits = new RaycastHit[32];

        private bool HasAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake()
        {
            projectileCollider = GetComponent<SphereCollider>();
            projectileCollider.isTrigger = true;
            synchronizedPosition = transform.position;
            isArrow = gameObject.name.StartsWith("ArrowProjectile", System.StringComparison.Ordinal);
            isIce = gameObject.name.StartsWith("IceProjectile", System.StringComparison.Ordinal);
            isWeb = gameObject.name.StartsWith("WebProjectile", System.StringComparison.Ordinal);
            if (UsesSweep)
                ConfigureArrowVisual();
        }

        private void ConfigureArrowVisual()
        {
            // The prefab owns the sprite, material and uniform world scale.
            // Retain the fallback for legacy room instances of the old prefab.
            Sprite sprite = Resources.Load<Sprite>(isWeb ? "EnemyProjectiles/WebProjectile" : isIce ? "EnemyProjectiles/IceProjectile" : "EnemyProjectiles/ArrowProjectile");
            if (sprite == null) return;
            arrowVisual = transform.Find("Visual");
            if (arrowVisual == null) return;
            MeshRenderer oldMesh = arrowVisual.GetComponent<MeshRenderer>();
            if (oldMesh != null) oldMesh.enabled = false;
            arrowRenderer = arrowVisual.GetComponent<SpriteRenderer>();
            if (arrowRenderer == null)
                arrowRenderer = arrowVisual.gameObject.AddComponent<SpriteRenderer>();
            arrowRenderer.sprite = sprite;
            arrowRenderer.color = Color.white;
            arrowRenderer.sortingOrder = 16;
        }

        private void LateUpdate()
        {
            if (arrowRenderer == null || arrowVisual == null) return;
            localCamera = PlayerTargetRegistry.LocalGameplayCamera;
            // Editor/isolated scenes without a player may provide a main camera.
            if (localCamera == null && !PhotonNetwork.InRoom) localCamera = Camera.main;
            if (localCamera == null) return;
            Vector3 travel = direction.sqrMagnitude > 0.001f ? direction : transform.forward;
            Vector3 start = localCamera.WorldToScreenPoint(transform.position);
            Vector3 end = localCamera.WorldToScreenPoint(transform.position + travel);
            Vector2 projected = new Vector2(end.x - start.x, end.y - start.y);
            // Exact camera-axis flight has no screen direction: retain the last
            // angle, rather than snapping or shrinking the artwork to an edge.
            float angle = projected.sqrMagnitude > .0001f
                ? Mathf.Atan2(projected.y, projected.x) * Mathf.Rad2Deg : lastScreenAngle;
            lastScreenAngle = angle;
            // The PNG arrow points toward local +X. Billboard only the visual;
            // the collider and authoritative trajectory are unchanged.
            arrowVisual.rotation = localCamera.transform.rotation * Quaternion.Euler(0f, 0f, angle);
        }

        private float lastScreenAngle;

        private void Start()
        {
            expiresAt = (PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble) + lifetime;
        }

        public void MasterLaunch(Vector3 launchDirection, int hitDamage,
            PlayerStatusType hitStatus, float hitStatusDuration, float hitAreaRadius = 0f, EnemyAIController source = null)
        {
            if (!HasAuthority)
                return;
            offlineSource=source;
            direction = launchDirection.sqrMagnitude > 0.001f
                ? launchDirection.normalized
                : transform.forward;
            damage = Mathf.Max(0, hitDamage);
            status = hitStatus;
            statusDuration = Mathf.Max(0f, hitStatusDuration);
            areaRadius = Mathf.Max(0f, hitAreaRadius);
            sourceViewId = photonView != null && photonView.InstantiationData != null &&
                photonView.InstantiationData.Length > 0
                    ? (int)photonView.InstantiationData[0]
                    : sourceViewId;
            if (PhotonNetwork.InRoom)
                photonView.RPC(nameof(RPC_Configure), RpcTarget.Others,
                    direction, damage, (int)status, statusDuration, areaRadius, sourceViewId);
        }

        [PunRPC]
        private void RPC_Configure(Vector3 launchDirection, int hitDamage,
            int hitStatus, float hitDuration, float hitArea, int source)
        {
            direction = launchDirection;
            damage = hitDamage;
            status = (PlayerStatusType)hitStatus;
            statusDuration = hitDuration;
            areaRadius = hitArea;
            sourceViewId = source;
        }

        private void Update()
        {
            if (!HasAuthority)
            {
                transform.position = Vector3.Lerp(transform.position,
                    synchronizedPosition, 14f * Time.deltaTime);
                return;
            }

            Vector3 step = direction * speed * Time.deltaTime;
            if (UsesSweep && !arrowImpacted && step.sqrMagnitude > 0f)
            {
                float radius = projectileCollider.radius * Mathf.Max(transform.lossyScale.x,transform.lossyScale.y,transform.lossyScale.z);
                if (isWeb)
                {
                    // Sphere casts omit initial overlaps. A close-range web must
                    // still hit a wall/player once, rather than emerge behind it.
                    int overlaps = Physics.OverlapSphereNonAlloc(transform.position, radius, initialOverlaps, ~0, QueryTriggerInteraction.Collide);
                    for (int i = 0; i < overlaps; i++)
                        if (IsImpactCandidate(initialOverlaps[i])) { OnTriggerEnter(initialOverlaps[i]); if (arrowImpacted) return; }
                }
                int count = Physics.SphereCastNonAlloc(transform.position, radius, step.normalized,
                    arrowSweepHits, step.magnitude, ~0, QueryTriggerInteraction.Collide);
                Collider nearest = null; float distance = float.MaxValue;
                for (int i=0;i<count;i++)
                {
                    Collider hit = arrowSweepHits[i].collider;
                    if (!IsImpactCandidate(hit)) continue;
                    bool playerHit = hit.GetComponentInParent<PlayerHealth>() != null;
                    bool environment = !hit.isTrigger && ((impactLayers.value | 1) & (1 << hit.gameObject.layer)) != 0;
                    if ((playerHit || environment) && arrowSweepHits[i].distance < distance)
                    { nearest = hit; distance = arrowSweepHits[i].distance; }
                }
                if (nearest != null)
                {
                    transform.position += step.normalized * distance;
                    OnTriggerEnter(nearest);
                    if (arrowImpacted) return;
                }
            }
            transform.position += step;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (now >= expiresAt)
                DestroyAuthoritatively();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!HasAuthority)
                return;
            if (UsesSweep && arrowImpacted) return;
            if (isWeb && !IsImpactCandidate(other)) return;
            PlayerHealth player = other.GetComponentInParent<PlayerHealth>();
            if (player == null)
            {
                int environmentMask = UsesSweep ? impactLayers.value | 1 : impactLayers.value;
                if ((!UsesSweep || !other.isTrigger) && (environmentMask & (1 << other.gameObject.layer)) != 0)
                {
                    if (UsesSweep) arrowImpacted = true;
                    ShowWebImpact();
                    DestroyAuthoritatively();
                }
                return;
            }
            if (player.IsDead)
                return;
            if (UsesSweep) arrowImpacted = true;
            ShowWebImpact();

            if (areaRadius > 0f)
            {
                foreach (PlayerHealth candidate in PlayerTargetRegistry.ActivePlayers)
                {
                    if (candidate != null && !candidate.IsDead &&
                        Vector3.Distance(transform.position, candidate.transform.position) <= areaRadius)
                        Apply(candidate);
                }
            }
            else
            {
                Apply(player);
            }
            DestroyAuthoritatively();
        }

        private void Apply(PlayerHealth player)
        {
            bool accepted = damage <= 0 || player.MasterTakeDamage(damage,DamageSource);
            if (statusDuration > 0f && (!isIce || accepted))
                player.GetComponent<PlayerStatusController>()?.MasterApply(status, statusDuration,DamageSource);
        }

        private bool IsImpactCandidate(Collider other)
        {
            if (other == null || other.transform == transform || other.transform.IsChildOf(transform)) return false;
            if (isWeb && DamageSource != null && other.transform.IsChildOf(DamageSource.transform)) return false;
            PlayerHealth player = other.GetComponentInParent<PlayerHealth>();
            return player != null && !player.IsDead || !other.isTrigger && ((impactLayers.value | 1) & (1 << other.gameObject.layer)) != 0;
        }

        private void ShowWebImpact()
        {
            if (!isWeb) return;
            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                photonView.RPC(nameof(RPC_WebImpact), RpcTarget.All, transform.position);
            else RPC_WebImpact(transform.position);
        }

        [PunRPC] private void RPC_WebImpact(Vector3 position) => WebImpactPresentation.Spawn(position);

        private void DestroyAuthoritatively()
        {
            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                PhotonNetwork.Destroy(gameObject);
            else
                Destroy(gameObject);
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
                stream.SendNext(transform.position);
            else
                synchronizedPosition = (Vector3)stream.ReceiveNext();
        }
    }
}
