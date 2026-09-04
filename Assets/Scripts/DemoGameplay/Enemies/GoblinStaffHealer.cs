using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Combat;

namespace Unoth.DemoGameplay.Enemies
{
    public class GoblinStaffHealer : MonoBehaviour
    {
        [Min(0.5f)] [SerializeField] private float healRadius = 5f;
        [Min(0.1f)] [SerializeField] private float healCooldown = 2.5f;
        [Min(1)] [SerializeField] private int healAmount = 1;
        private double nextHeal;

        private void Update()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (now < nextHeal)
                return;

            NetworkHealth best = null;
            int missingMost = 0;
            Collider[] nearby = Physics.OverlapSphere(transform.position, healRadius,
                ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider candidate in nearby)
            {
                NetworkHealth health = candidate.GetComponentInParent<NetworkHealth>();
                if (health == null || health.IsDead || health.gameObject == gameObject)
                    continue;
                int missing = health.MaxHealth - health.CurrentHealth;
                if (missing > missingMost)
                {
                    best = health;
                    missingMost = missing;
                }
            }

            if (best == null)
                return;
            if (best.MasterHeal(healAmount) > 0)
                nextHeal = now + healCooldown;
        }
    }
}
