using System.Collections;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    public class CyclopsSmash : MonoBehaviour
    {
        [Min(0.5f)] [SerializeField] private float radius = 2.2f;
        [Min(0.1f)] [SerializeField] private float cooldown = 3f;
        [Min(0.05f)] [SerializeField] private float windup = 0.65f;
        [Min(1)] [SerializeField] private int damage = 2;
        [Min(0.1f)] [SerializeField] private float stunDuration = 1.1f;
        private EnemyAIController ai;
        private double nextAttack;
        private bool attacking;

        private void Awake() => ai = GetComponent<EnemyAIController>();

        private void Update()
        {
            if (attacking || (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient))
                return;
            PlayerHealth target = ai != null ? ai.CurrentTarget : null;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (target == null || target.IsDead || now < nextAttack ||
                Vector3.Distance(transform.position, target.transform.position) > radius)
                return;
            StartCoroutine(Smash());
        }

        private IEnumerator Smash()
        {
            attacking = true;
            yield return new WaitForSeconds(windup);
            foreach (PlayerHealth player in PlayerTargetRegistry.ActivePlayers)
            {
                if (player == null || player.IsDead ||
                    Vector3.Distance(transform.position, player.transform.position) > radius)
                    continue;
                player.MasterTakeDamage(damage);
                player.GetComponent<PlayerStatusController>()?.MasterApply(
                    PlayerStatusType.Stun, stunDuration);
            }
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            nextAttack = now + cooldown;
            attacking = false;
        }
    }
}
