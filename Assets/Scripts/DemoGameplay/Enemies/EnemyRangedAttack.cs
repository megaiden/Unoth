using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    [DisallowMultipleComponent]
    public class EnemyRangedAttack : MonoBehaviour
    {
        [SerializeField] private string projectileResourceName = "Prefabs/Enemies/Projectiles/WebProjectile";
        [Min(1f)] [SerializeField] private float preferredRange = 4f;
        [Min(0.1f)] [SerializeField] private float cooldown = 2f;
        [Min(0)] [SerializeField] private int damage = 1;
        [SerializeField] private PlayerStatusType status = PlayerStatusType.Webbed;
        [Min(0f)] [SerializeField] private float statusDuration = 2f;
        [Min(0f)] [SerializeField] private float areaRadius;
        [SerializeField] private bool circleTarget = true;

        private EnemyAIController ai;
        [Min(0.05f)] [SerializeField] private float bowWindup = 0.38f;
        [Min(0.05f)] [SerializeField] private float bowRecovery = 0.19f;
        [SerializeField] private Transform bowVisual;
        [SerializeField] private Vector3 downBowSocket = new Vector3(.28f, .45f, 0f);
        [SerializeField] private Vector3 upBowSocket = new Vector3(-.12f, .9f, 0f);
        [SerializeField] private Vector3 leftBowSocket = new Vector3(-.38f, .56f, 0f);
        private double nextShot;
        private double releaseAt;
        private bool preparingShot;
        private PlayerHealth preparedTarget;
        private bool HasAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;
        private bool AuthoredBow => ai != null && ai.UsesAuthoredSprites &&
            projectileResourceName.EndsWith("ArrowProjectile", System.StringComparison.Ordinal);

        public bool IsPreparingShot => preparingShot;
        private readonly RaycastHit[] webPathHits = new RaycastHit[32];

        private void Awake() => ai = GetComponent<EnemyAIController>();

        private void Update()
        {
            if (!HasAuthority || !AuthoredBow || !preparingShot) return;
            if (!ai.IsAlive || ai.State != EnemyAIState.Attack)
            { preparingShot = false; preparedTarget = null; return; }
            MasterTick(preparedTarget);
        }

        private void OnDisable() { preparingShot = false; preparedTarget = null; }

        public void ConfigureRuntime(string resourceName, float range, float seconds,
            int hitDamage, PlayerStatusType hitStatus, float hitStatusDuration,
            float hitArea = 0f, bool shouldCircle = true)
        {
            projectileResourceName = resourceName;
            preferredRange = range;
            cooldown = seconds;
            damage = hitDamage;
            status = hitStatus;
            statusDuration = hitStatusDuration;
            areaRadius = hitArea;
            circleTarget = shouldCircle;
        }

        public bool MasterTick(PlayerHealth target)
        {
            if (!HasAuthority || (ai != null && !ai.IsAlive)) return false;
            if (target == null || target.IsDead)
            {
                preparingShot = false;
                return false;
            }
            float distance = Vector3.Distance(transform.position, target.transform.position);
            if (distance > preferredRange + 1.5f)
            {
                preparingShot = false;
                return false;
            }

            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (!preparingShot)
            {
                if (now < nextShot) return true;
                if (AuthoredBow && !ai.MasterBeginAuthoredAction(target.transform.position-transform.position,bowWindup+bowRecovery))
                    return true;
                preparingShot = true;
                preparedTarget = target;
                releaseAt = now + (projectileResourceName.EndsWith("ArrowProjectile", System.StringComparison.Ordinal)
                    ? bowWindup : 0.18f);
                if (!AuthoredBow) ai?.MasterPlayActionPose((float)(releaseAt - now) + 0.18f);
                return true;
            }
            if (now < releaseAt) return true;
            preparingShot = false;
            nextShot = now + cooldown;
            // Sample once at release, including the player's actual elevation.
            // The launched projectile retains this direction; it never homes.
            Vector3 aimPoint = target.transform.position + Vector3.up * .45f;
            bool web = projectileResourceName.EndsWith("WebProjectile", System.StringComparison.Ordinal);
            Collider targetCollider = web ? target.GetComponent<Collider>() : null;
            if (targetCollider != null)
                aimPoint = Unoth.DemoGameplay.World.PlanarCollisionProbe.PhysicsBounds(targetCollider).center;
            preparedTarget = null;
            // Recheck line of sight at actual release; do not fire through an obstacle.
            if (Physics.Linecast(transform.position + Vector3.up * 0.45f,
                aimPoint,
                18432, QueryTriggerInteraction.Ignore))
                return true;

            // Put a physical arrow near the bow, instead of inside the archer's
            // capsule. This also makes its release easier to read from above.
            Vector3 origin = transform.position + Vector3.up * 0.48f;
            Vector3 direction = (aimPoint - origin).normalized;
            if (web)
            {
                Collider sourceCollider = GetComponent<Collider>();
                Vector3 center = sourceCollider != null
                    ? Unoth.DemoGameplay.World.PlanarCollisionProbe.PhysicsBounds(sourceCollider).center : origin;
                direction = (aimPoint - center).normalized;
                origin = sourceCollider != null
                    ? Unoth.DemoGameplay.World.PlanarCollisionProbe.ClosestPoint(sourceCollider, center + direction * 10f) + direction * .18f
                    : center + direction * .5f;
                // Check both the muzzle offset and flight path against real solid
                // dungeon layers. No elevated fixed plane and no homing.
                if (WebPathBlocked(center, origin) || WebPathBlocked(origin, aimPoint)) return true;
                direction = (aimPoint - origin).normalized;
            }
            else if (AuthoredBow && bowVisual != null)
            {
                Vector3 socket = ai.VisualFacing == EnemyFacing.Up ? upBowSocket :
                    ai.VisualFacing == EnemyFacing.Down ? downBowSocket : leftBowSocket;
                if (ai.VisualFacing == EnemyFacing.Right) socket.x = -socket.x;
                origin = bowVisual.TransformPoint(socket);
                // A socket on the far side of a wall must not spawn past that wall.
                if (Physics.Linecast(transform.position + Vector3.up * .3f, origin,18432 | 1,QueryTriggerInteraction.Ignore))return true;
                direction = (aimPoint - origin).normalized;
            }
            else if (projectileResourceName.EndsWith("ArrowProjectile", System.StringComparison.Ordinal))
            {
                origin += direction * 0.49f;
                direction = (aimPoint - origin).normalized;
            }
            GameObject projectile = PhotonNetwork.InRoom
                ? PhotonNetwork.InstantiateRoomObject(projectileResourceName, origin,
                    Quaternion.LookRotation(direction), 0,
                    new object[] { GetComponent<PhotonView>() != null
                        ? GetComponent<PhotonView>().ViewID : 0 })
                : Instantiate(Resources.Load<GameObject>(projectileResourceName), origin,
                    Quaternion.LookRotation(direction));
            projectile?.GetComponent<EnemyProjectile>()?.MasterLaunch(
                direction, damage, status, statusDuration, areaRadius,GetComponent<EnemyAIController>());
            return true;
        }

        public bool TryGetCircleDestination(PlayerHealth target, out Vector3 destination)
        {
            destination = transform.position;
            if (!circleTarget || target == null)
                return false;
            Vector3 radial = transform.position - target.transform.position;
            radial.y = 0f;
            if (radial.sqrMagnitude < 0.01f)
                radial = Vector3.forward;
            Vector3 tangent = Vector3.Cross(Vector3.up, radial.normalized);
            destination = target.transform.position + radial.normalized * preferredRange + tangent * 1.2f;
            return true;
        }

        private bool WebPathBlocked(Vector3 origin, Vector3 destination)
        {
            Vector3 segment = destination-origin;
            if (segment.sqrMagnitude < .000001f) return false;
            int count = Physics.RaycastNonAlloc(origin, segment.normalized, webPathHits, segment.magnitude, 18432 | 1, QueryTriggerInteraction.Ignore);
            if (count == webPathHits.Length) return true;
            for (int i=0;i<count;i++)
            {
                Collider hit=webPathHits[i].collider;
                if (hit.transform.IsChildOf(transform) || hit.GetComponentInParent<PlayerHealth>() != null) continue;
                return true;
            }
            return false;
        }
    }
}
