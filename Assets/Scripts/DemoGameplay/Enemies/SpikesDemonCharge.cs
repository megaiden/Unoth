using System.Collections;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    [RequireComponent(typeof(NetworkHealth))]
    [RequireComponent(typeof(Rigidbody))]
    public class SpikesDemonCharge : MonoBehaviourPun
    {
        [Min(1f)] [SerializeField] private float chargeSpeed = 8f;
        [Min(0.1f)] [SerializeField] private float windup = 0.7f;
        [Min(0.1f)] [SerializeField] private float chargeCooldown = 4f;
        [Min(0.2f)] [SerializeField] private float maximumChargeTime = 2f;
        [Min(0.1f)] [SerializeField] private float vulnerableDuration = 2.2f;
        [Min(1)] [SerializeField] private int contactDamage = 2;
        [SerializeField] private GameObject weakPointVisual;
        [SerializeField] private LayerMask wallLayers = 18432;

        private NetworkHealth health;
        private EnemyAIController ai;
        private Rigidbody body;
        private Vector3 chargeDirection;
        private double nextCharge;
        private bool charging;
        private bool vulnerable;
        private SpikesWeakPointDamageable weakPointReceiver;
        private bool HasAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake()
        {
            health = GetComponent<NetworkHealth>();
            ai = GetComponent<EnemyAIController>();
            body = GetComponent<Rigidbody>();
            weakPointReceiver = GetComponentInChildren<SpikesWeakPointDamageable>(true);
        }

        public void ConfigureRuntime(GameObject weakPoint)
        {
            weakPointVisual = weakPoint;
            weakPointReceiver = weakPoint != null
                ? weakPoint.GetComponent<SpikesWeakPointDamageable>()
                : null;
        }

        private void Start()
        {
            if (HasAuthority)
                health.MasterSetDamageable(false);
            SetWeakPoint(false);
        }

        private void Update()
        {
            if (!HasAuthority || charging || vulnerable || health.IsDead)
                return;
            PlayerHealth target = ai != null ? ai.CurrentTarget : null;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (target == null || target.IsDead || now < nextCharge)
                return;
            StartCoroutine(ChargeRoutine(target.transform.position));
        }

        private void FixedUpdate()
        {
            if (!HasAuthority || !charging)
                return;
            body.MovePosition(body.position + chargeDirection * chargeSpeed * Time.fixedDeltaTime);
        }

        private IEnumerator ChargeRoutine(Vector3 targetPosition)
        {
            if (ai != null) ai.enabled = false;
            yield return new WaitForSeconds(windup);
            chargeDirection = targetPosition - transform.position;
            chargeDirection.y = 0f;
            chargeDirection = chargeDirection.sqrMagnitude > 0.01f
                ? chargeDirection.normalized
                : transform.forward;
            charging = true;
            float endsAt = Time.time + maximumChargeTime;
            while (charging && Time.time < endsAt)
                yield return null;
            if (charging)
                charging = false;
            yield return OpenWeakPoint();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!HasAuthority || !charging || collision == null)
                return;
            PlayerHealth player = collision.collider.GetComponentInParent<PlayerHealth>();
            if (player != null)
            {
                player.MasterTakeDamage(contactDamage);
                return;
            }

            if (collision.collider.GetComponentInParent<NetworkHealth>() != null)
                return;
            bool wallLayer = (wallLayers.value & (1 << collision.gameObject.layer)) != 0;
            bool headOn = collision.contactCount > 0 &&
                Vector3.Dot(chargeDirection, collision.GetContact(0).normal) < -0.45f;
            // Only an actual head-on collision with configured world blockers opens it.
            if (!collision.collider.isTrigger && wallLayer && headOn)
                charging = false;
        }

        private IEnumerator OpenWeakPoint()
        {
            vulnerable = true;
            SetWeakPoint(true);
            yield return new WaitForSeconds(vulnerableDuration);
            SetWeakPoint(false);
            vulnerable = false;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            nextCharge = now + chargeCooldown;
            if (ai != null && !health.IsDead) ai.enabled = true;
        }

        private void SetWeakPoint(bool active)
        {
            if (weakPointVisual != null)
                weakPointVisual.SetActive(active);
            if (weakPointReceiver != null)
                weakPointReceiver.SetVulnerable(active);
            if (PhotonNetwork.InRoom && HasAuthority && photonView.ViewID != 0)
                photonView.RPC(nameof(RPC_SetWeakPoint), RpcTarget.Others, active);
        }

        [PunRPC]
        private void RPC_SetWeakPoint(bool active)
        {
            if (weakPointVisual != null)
                weakPointVisual.SetActive(active);
            if (weakPointReceiver != null)
                weakPointReceiver.SetVulnerable(active);
        }
    }
}
