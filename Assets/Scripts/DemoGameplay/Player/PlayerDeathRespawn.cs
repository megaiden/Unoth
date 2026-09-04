using System.Collections;
using Behaviors;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class PlayerDeathRespawn : MonoBehaviourPun
    {
        [Min(0.1f)] [SerializeField] private float respawnDelay = 2.5f;
        [Min(0f)] [SerializeField] private float respawnInvulnerability = 1.5f;
        [Min(0f)] [SerializeField] private float droppedItemRepickDelay = 0.8f;

        private PlayerHealth health;
        private PlayerToolHolder inventory;
        private PlayerStatusController statuses;
        private PlayerActionsBehaviour movement;
        private Rigidbody body;
        private Vector3 initialSpawnPosition;
        private Quaternion initialSpawnRotation;
        private bool respawning;

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            inventory = GetComponent<PlayerToolHolder>();
            statuses = GetComponent<PlayerStatusController>();
            movement = GetComponent<PlayerActionsBehaviour>();
            body = GetComponent<Rigidbody>();
            initialSpawnPosition = transform.position;
            initialSpawnRotation = transform.rotation;
        }

        private void OnEnable()
        {
            if (health != null)
            {
                health.Died += OnDied;
                health.HealthChanged += OnHealthChanged;
            }
        }

        private void OnDisable()
        {
            if (health != null)
            {
                health.Died -= OnDied;
                health.HealthChanged -= OnHealthChanged;
            }
        }

        private void OnDied()
        {
            movement?.SetMovementLock(PlayerMovementLockReason.Dead, true);
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            if (!respawning)
                StartCoroutine(MasterRespawnRoutine());
        }

        private void OnHealthChanged(int current, int maximum)
        {
            if (current > 0)
                movement?.SetMovementLock(PlayerMovementLockReason.Dead, false);
        }

        private IEnumerator MasterRespawnRoutine()
        {
            respawning = true;
            statuses?.MasterClearAll();
            inventory?.MasterDropAllAt(transform.position, droppedItemRepickDelay);
            if (PhotonNetwork.InRoom)
                photonView.RPC(nameof(RPC_SetDeadLock), RpcTarget.All, true);

            yield return new WaitForSeconds(respawnDelay);

            health?.MasterRespawnFull(respawnInvulnerability);
            statuses?.MasterClearAll();
            if (PhotonNetwork.InRoom)
            {
                photonView.RPC(nameof(RPC_OwnerTeleportToSpawn), photonView.Owner,
                    initialSpawnPosition, initialSpawnRotation);
                photonView.RPC(nameof(RPC_SetDeadLock), RpcTarget.All, false);
            }
            else
            {
                Teleport(initialSpawnPosition, initialSpawnRotation);
                RPC_SetDeadLock(false);
            }
            respawning = false;
        }

        [PunRPC]
        private void RPC_OwnerTeleportToSpawn(Vector3 position, Quaternion rotation)
        {
            if (PhotonNetwork.InRoom && !photonView.IsMine)
                return;
            Teleport(position, rotation);
        }

        [PunRPC]
        private void RPC_SetDeadLock(bool locked)
        {
            movement?.SetMovementLock(PlayerMovementLockReason.Dead, locked);
        }

        private void Teleport(Vector3 position, Quaternion rotation)
        {
            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = position;
                body.rotation = rotation;
            }
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
