using System.Collections;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    public class WhiteSpiderAbilities : MonoBehaviourPun
    {
        [Min(1f)] [SerializeField] private float teleportCooldown = 4f;
        [Min(0.1f)] [SerializeField] private float aoeWindup = 0.55f;
        [Min(0.5f)] [SerializeField] private float aoeRadius = 2.4f;
        [Min(1)] [SerializeField] private int aoeDamage = 2;
        private EnemyAIController ai;
        private double nextTeleport;
        private bool casting;

        private void Awake() => ai = GetComponent<EnemyAIController>();

        private void Update()
        {
            if (casting || (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient))
                return;
            PlayerHealth target = ai != null ? ai.CurrentTarget : null;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (target == null || target.IsDead || now < nextTeleport)
                return;
            StartCoroutine(TeleportCast(target));
        }

        private IEnumerator TeleportCast(PlayerHealth target)
        {
            casting = true;
            yield return new WaitForSeconds(aoeWindup);
            if (target != null && !target.IsDead)
            {
                Vector3 destination = FindValidTeleportPosition(target.transform.position);
                transform.position = destination;
                if (PhotonNetwork.InRoom)
                    photonView.RPC(nameof(RPC_TeleportVisual), RpcTarget.Others, destination);

                foreach (PlayerHealth player in PlayerTargetRegistry.ActivePlayers)
                {
                    if (player != null && !player.IsDead &&
                        Vector3.Distance(destination, player.transform.position) <= aoeRadius)
                        player.MasterTakeDamage(aoeDamage,GetComponent<EnemyAIController>());
                }
            }
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            nextTeleport = now + teleportCooldown;
            casting = false;
        }

        [PunRPC]
        private void RPC_TeleportVisual(Vector3 position) => transform.position = position;

        private Vector3 FindValidTeleportPosition(Vector3 targetPosition)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector2 ring = Random.insideUnitCircle.normalized * Random.Range(1.5f, 2.8f);
                Vector3 candidate = targetPosition + new Vector3(ring.x, 0f, ring.y);
                if (ai != null && !ai.TryGetGroundDestination(candidate, out candidate))
                    continue;
                Vector3 bottom = candidate + Vector3.up * 0.1f;
                Vector3 top = candidate + Vector3.up * 0.75f;
                if (!Physics.CheckCapsule(bottom, top, 0.35f, 18432,
                    QueryTriggerInteraction.Ignore))
                    return candidate;
            }
            return transform.position;
        }
    }
}
