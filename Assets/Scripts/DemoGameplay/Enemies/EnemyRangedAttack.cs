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
        private double nextShot;

        private void Awake() => ai = GetComponent<EnemyAIController>();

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
            if (target == null || target.IsDead)
                return false;
            float distance = Vector3.Distance(transform.position, target.transform.position);
            if (distance > preferredRange + 1.5f)
                return false;

            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (now < nextShot)
                return true;
            nextShot = now + cooldown;

            Vector3 origin = transform.position + Vector3.up * 0.35f;
            Vector3 direction = (target.transform.position + Vector3.up * 0.25f - origin).normalized;
            GameObject projectile = PhotonNetwork.InRoom
                ? PhotonNetwork.InstantiateRoomObject(projectileResourceName, origin,
                    Quaternion.LookRotation(direction), 0,
                    new object[] { GetComponent<PhotonView>() != null
                        ? GetComponent<PhotonView>().ViewID : 0 })
                : Instantiate(Resources.Load<GameObject>(projectileResourceName), origin,
                    Quaternion.LookRotation(direction));
            projectile?.GetComponent<EnemyProjectile>()?.MasterLaunch(
                direction, damage, status, statusDuration, areaRadius);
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
    }
}
