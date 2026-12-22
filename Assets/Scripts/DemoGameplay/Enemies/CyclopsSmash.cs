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
        private const float StunDuration = 1.4f;
        [Min(0.05f)] [SerializeField] private float recovery = .325f;
        private EnemyAIController ai;
        private double nextAttack;
        private bool attacking;
        private double impactAt;
        private bool HasAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake() => ai = GetComponent<EnemyAIController>();

        private void Update()
        {
            if (!HasAuthority || ai == null || !ai.IsAlive)
            { attacking = false; return; }
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (attacking)
            {
                if (ai.UsesAuthoredSprites && ai.State != EnemyAIState.Attack)
                { attacking = false; return; }
                if (now < impactAt) return;
                attacking = false;
                nextAttack = now + cooldown;
                foreach (PlayerHealth player in PlayerTargetRegistry.ActivePlayers)
                {
                    if (player == null || player.IsDead ||
                        Vector3.Distance(transform.position, player.transform.position) > radius) continue;
                    // Respect the health system's invulnerability gate for the whole hit.
                    if (player.MasterTakeDamage(damage,GetComponent<EnemyAIController>()) && !player.IsDead)
                        player.GetComponent<PlayerStatusController>()?.MasterApply(PlayerStatusType.Stun,StunDuration);
                }
                return;
            }
            PlayerHealth target = ai != null ? ai.CurrentTarget : null;
            if (target == null || target.IsDead || now < nextAttack ||
                Vector3.Distance(transform.position, target.transform.position) > radius)
                return;
            if (ai.UsesAuthoredSprites)
            {
                if (!ai.MasterBeginAuthoredAction(target.transform.position-transform.position,windup+recovery)) return;
            }
            else ai.MasterPlayActionPose(windup + recovery);
            attacking = true;
            impactAt = now + windup;
        }

        private void OnDisable() => attacking = false;
    }
}
