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

        private Vector3 direction;
        private Vector3 synchronizedPosition;
        private double expiresAt;

        private bool HasAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake()
        {
            GetComponent<SphereCollider>().isTrigger = true;
            synchronizedPosition = transform.position;
        }

        private void Start()
        {
            expiresAt = (PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble) + lifetime;
        }

        public void MasterLaunch(Vector3 launchDirection, int hitDamage,
            PlayerStatusType hitStatus, float hitStatusDuration, float hitAreaRadius = 0f)
        {
            if (!HasAuthority)
                return;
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

            transform.position += direction * speed * Time.deltaTime;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (now >= expiresAt)
                DestroyAuthoritatively();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!HasAuthority)
                return;
            PlayerHealth player = other.GetComponentInParent<PlayerHealth>();
            if (player == null)
            {
                if ((impactLayers.value & (1 << other.gameObject.layer)) != 0)
                    DestroyAuthoritatively();
                return;
            }
            if (player.IsDead)
                return;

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
            if (damage > 0)
                player.MasterTakeDamage(damage);
            if (statusDuration > 0f)
                player.GetComponent<PlayerStatusController>()?.MasterApply(status, statusDuration);
        }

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
