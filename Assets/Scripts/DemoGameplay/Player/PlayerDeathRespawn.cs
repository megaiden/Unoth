using System.Collections;
using Photon.Pun;
using UnityEngine;
using Behaviors;

namespace Unoth.DemoGameplay.Player
{
    /// <summary>
    /// Authoritative death lifecycle. Drops one eligible item, keeps the death
    /// presentation visible for a short delay, then returns the existing player
    /// object to its last registered checkpoint.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    [RequireComponent(typeof(PlayerHealth))]
    public sealed class PlayerDeathRespawn : MonoBehaviourPun
    {
        [Header("Death / Respawn")]
        [Min(0.1f)] [SerializeField] private float respawnDelay = 2.5f;
        [Min(0f)] [SerializeField] private float respawnInvulnerability = 1.5f;
        [Min(0f)] [SerializeField] private float droppedItemRepickDelay = 3.5f;
        [Min(0f)] [SerializeField] private float deathFadeDuration = 0.35f;
        [Range(0.1f, 1f)] [SerializeField] private float deathVisibleAlpha = 0.48f;
        [Range(0f, 85f)] [SerializeField] private float deathFallAngle = 62f;
        [Min(0f)] [SerializeField] private float postRespawnPickupGrace = 1f;

        [Header("Checkpoint (future Bonfire API)")]
        [SerializeField] private string checkpointId = "Orgate_Start";

        private PlayerHealth health;
        private PlayerToolHolder inventory;
        private PlayerStatusController statuses;
        private PlayerActionsBehaviour movement;
        private Rigidbody body;
        private Vector3 checkpointPosition;
        private Quaternion checkpointRotation;
        private bool respawning;
        private SpriteRenderer[] visualRenderers;
        private Color[] originalRendererColors;
        private Coroutine deathVisualRoutine;
        private Transform deathVisualRoot;
        private Vector3 deathVisualBasePosition;
        private Quaternion deathVisualBaseRotation;
        private Vector3 deathVisualBaseScale;

        public string CurrentCheckpointId => checkpointId;
        public Vector3 CheckpointPosition => checkpointPosition;
        public Quaternion CheckpointRotation => checkpointRotation;
        public Vector3 SafeRecoveryPosition {get;private set;}
        private float nextRecoverySample;
        private void Update()
        {
            if(health==null||health.IsDead||(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient))return;
            if(Time.time<nextRecoverySample)return;nextRecoverySample=Time.time+.2f;
            if(GetComponent<PlayerJumpAbility>()?.IsJumping==true)return;
            if(Unoth.DemoGameplay.World.ItemGroundPlacement.TryGround(transform.position,out var ground))SafeRecoveryPosition=ground;
        }

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            inventory = GetComponent<PlayerToolHolder>();
            statuses = GetComponent<PlayerStatusController>();
            movement = GetComponent<PlayerActionsBehaviour>();
            body = GetComponent<Rigidbody>();

            // The actual Photon spawn transform is the safe default until a Bonfire
            // registers a later checkpoint for this player.
            checkpointPosition = transform.position;
            SafeRecoveryPosition=checkpointPosition;
            checkpointRotation = transform.rotation;

            deathVisualRoot = transform.Find("ActionVisual");
            if (deathVisualRoot == null)
                deathVisualRoot = transform.Find("Visual");
            if (deathVisualRoot != null)
            {
                deathVisualBasePosition = deathVisualRoot.localPosition;
                deathVisualBaseRotation = deathVisualRoot.localRotation;
                deathVisualBaseScale = deathVisualRoot.localScale;
            }
            visualRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            originalRendererColors = new Color[visualRenderers.Length];
            for (int i = 0; i < visualRenderers.Length; i++)
                originalRendererColors[i] = visualRenderers[i] != null
                    ? visualRenderers[i].color : Color.white;
        }

        private void OnEnable()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
            if (health != null) health.Died += OnDied;
        }

        private void OnDisable()
        {
            if (health != null) health.Died -= OnDied;
            RestoreDeathVisual();
        }

        private void OnDied()
        {
            if (respawning) return;
            respawning = true;
            movement?.SetMovementLock(PlayerMovementLockReason.Dead, true);
            StartDeathVisual();

            // Only MasterClient commits the inventory drop and respawn transaction.
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient) return;
            StartCoroutine(MasterRespawnRoutine());
        }

        /// <summary>
        /// Called by a future Bonfire/checkpoint trigger on the owning player.
        /// Position/rotation are committed by MasterClient and buffered for late observers.
        /// </summary>
        public void RequestCheckpoint(string id, Vector3 position, Quaternion rotation)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            if (!PhotonNetwork.InRoom)
            {
                ApplyCheckpoint(id, position, rotation);
                return;
            }
            if (!photonView.IsMine) return;
            photonView.RPC(nameof(RPC_RequestCheckpoint), RpcTarget.MasterClient,
                id, position, rotation);
        }

        [PunRPC]
        private void RPC_RequestCheckpoint(string id, Vector3 position, Quaternion rotation,
            PhotonMessageInfo info)
        {
            if (!PhotonNetwork.IsMasterClient || photonView.OwnerActorNr != info.Sender.ActorNumber)
                return;
            // Reject remote checkpoint writes that are not near the requesting player.
            if (Vector3.Distance(transform.position, position) > 4f) return;
            photonView.RPC(nameof(RPC_SetCheckpoint), RpcTarget.AllBuffered, id, position, rotation);
        }

        [PunRPC]
        private void RPC_SetCheckpoint(string id, Vector3 position, Quaternion rotation)
        {
            ApplyCheckpoint(id, position, rotation);
        }

        private void ApplyCheckpoint(string id, Vector3 position, Quaternion rotation)
        {
            checkpointId = id;
            checkpointPosition = position;
            checkpointRotation = rotation;
        }

        private IEnumerator MasterRespawnRoutine()
        {
            statuses?.MasterClearAll();
            inventory?.MasterDropOneRandomAt(transform.position, droppedItemRepickDelay,health.LethalEnemy);
            if (PhotonNetwork.InRoom)
                photonView.RPC(nameof(RPC_SetDeadLock), RpcTarget.All, true);

            yield return new WaitForSeconds(respawnDelay);

            health?.MasterRespawnFull(respawnInvulnerability);
            statuses?.MasterClearAll();
            if (PhotonNetwork.InRoom)
            {
                photonView.RPC(nameof(RPC_OwnerTeleportToCheckpoint), photonView.Owner,
                    checkpointPosition, checkpointRotation);
                photonView.RPC(nameof(RPC_SetDeadLock), RpcTarget.All, false);
                photonView.RPC(nameof(RPC_RestoreDeathVisual), RpcTarget.All);
            }
            else
            {
                Teleport(checkpointPosition, checkpointRotation);
                RPC_SetDeadLock(false);
                RestoreDeathVisual();
            }
            respawning = false;
        }

        [PunRPC]
        private void RPC_OwnerTeleportToCheckpoint(Vector3 position, Quaternion rotation)
        {
            if (PhotonNetwork.InRoom && !photonView.IsMine) return;
            Teleport(position, rotation);
        }

        [PunRPC]
        private void RPC_SetDeadLock(bool locked)
        {
            movement?.SetMovementLock(PlayerMovementLockReason.Dead, locked);
            if (!locked)
                respawning = false;
        }

        [PunRPC]
        private void RPC_RestoreDeathVisual() => RestoreDeathVisual();

        private void StartDeathVisual()
        {
            if (deathVisualRoutine != null) StopCoroutine(deathVisualRoutine);
            deathVisualRoutine = StartCoroutine(DeathVisualRoutine());
        }

        private IEnumerator DeathVisualRoutine()
        {
            float elapsed = 0f;
            while (elapsed < deathFadeDuration)
            {
                elapsed += Time.deltaTime;
                float t = deathFadeDuration <= 0f ? 1f : Mathf.Clamp01(elapsed / deathFadeDuration);
                ApplyDeathAlpha(Mathf.Lerp(1f, deathVisibleAlpha, t));
                ApplyDeathPose(t);
                yield return null;
            }
            ApplyDeathAlpha(deathVisibleAlpha);
            ApplyDeathPose(1f);
            deathVisualRoutine = null;
        }

        private void ApplyDeathAlpha(float alpha)
        {
            if (visualRenderers == null) return;
            for (int i = 0; i < visualRenderers.Length; i++)
            {
                SpriteRenderer renderer = visualRenderers[i];
                if (renderer == null) continue;
                Color color = originalRendererColors[i];
                color.a *= alpha;
                renderer.color = color;
            }
        }

        private void ApplyDeathPose(float progress)
        {
            if (deathVisualRoot == null) return;
            float eased = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
            deathVisualRoot.localPosition = deathVisualBasePosition + Vector3.down * (0.035f * eased);
            deathVisualRoot.localRotation = deathVisualBaseRotation * Quaternion.Euler(0f, 0f, deathFallAngle * eased);
            deathVisualRoot.localScale = Vector3.Lerp(deathVisualBaseScale, deathVisualBaseScale * 0.92f, eased);
        }

        private void RestoreDeathVisual()
        {
            if (deathVisualRoutine != null)
            {
                StopCoroutine(deathVisualRoutine);
                deathVisualRoutine = null;
            }
            if (visualRenderers != null && originalRendererColors != null)
            {
                for (int i = 0; i < visualRenderers.Length; i++)
                    if (visualRenderers[i] != null)
                        visualRenderers[i].color = originalRendererColors[i];
            }
            if (deathVisualRoot != null)
            {
                deathVisualRoot.localPosition = deathVisualBasePosition;
                deathVisualRoot.localRotation = deathVisualBaseRotation;
                deathVisualRoot.localScale = deathVisualBaseScale;
            }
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
