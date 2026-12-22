using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Radar;

namespace Unoth.DemoGameplay.Player
{
    [DisallowMultipleComponent]
    public class PlayerRadarAbility : MonoBehaviourPun
    {
        [Header("Input")]
        [SerializeField] private KeyCode scanKey = KeyCode.T;

        [Header("Scan")]
        [Min(0.5f)]
        [SerializeField] private float scanRadius = 8f;

        [Min(0.1f)]
        [SerializeField] private float scanCooldown = 2f;

        [Tooltip("Only colliders on these layers can be detected by the radar.")]
        [SerializeField] private LayerMask revealableLayers;

        [Min(8)]
        [SerializeField] private int maximumDetectedColliders = 64;

        [Header("Restrictions")]
        [SerializeField] private bool blockScanWhileJumping = true;

        [Header("References")]
        [SerializeField] private PlayerToolHolder toolHolder;
        [SerializeField] private PlayerJumpAbility jumpAbility;
        [SerializeField] private GameplayInputRouter inputRouter;

        [Header("Pulse Feedback")]
        [SerializeField] private ParticleSystem pulseParticles;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip scanSound;

        private Collider[] overlapBuffer;
        private float nextLocalScanTime;
        private double nextMasterScanTime;
        public bool IsCooldownReady => Time.time >= nextLocalScanTime;
        public float DetectionRadius => scanRadius;

        private bool IsLocalOwner =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            if (toolHolder == null)
                toolHolder = GetComponent<PlayerToolHolder>();

            if (jumpAbility == null)
                jumpAbility = GetComponent<PlayerJumpAbility>();

            if (inputRouter == null)
                inputRouter = GetComponent<GameplayInputRouter>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            maximumDetectedColliders = Mathf.Max(8, maximumDetectedColliders);
            overlapBuffer = new Collider[maximumDetectedColliders];
        }

        private void Update()
        {
            if (!IsLocalOwner)
                return;

            bool pressed = inputRouter != null
                ? inputRouter.TryConsumePress(GameplayAction.Radar)
                : Input.GetKeyDown(scanKey);

            if (pressed)
            {
                var map = GetComponent<PlayerMapDisplay>();
                if (map != null && map.DungeonDefinition != null) map.ToggleExpandedMap();
                else TryScan();
            }
        }

        public bool TryScan()
        {
            if(GetComponent<PlayerMapDisplay>()?.DungeonDefinition!=null)return false;
            if (GetComponent<PlayerStatusController>()?.BlocksActions == true) return false;
            if (!IsLocalOwner)
                return false;

            if (Time.time < nextLocalScanTime)
                return false;

            if (toolHolder == null ||
                !toolHolder.HasToolType(ToolType.Radar))
            {
                return false;
            }

            if (blockScanWhileJumping &&
                jumpAbility != null &&
                jumpAbility.IsJumping)
            {
                return false;
            }

            if (inputRouter != null && !inputRouter.TryPrepareAction(GameplayAction.Radar)) return false;
            nextLocalScanTime = Time.time + scanCooldown;

            if (PhotonNetwork.InRoom &&
                photonView != null &&
                photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_RequestScan),
                    RpcTarget.MasterClient
                );
            }
            else
            {
                PlayPulseLocally();
                int revealedCount = ExecuteScan(false);
                Debug.Log($"Radar scan revealed {revealedCount} new object(s).");
            }

            return true;
        }

        [PunRPC]
        private void RPC_RequestScan(PhotonMessageInfo messageInfo)
        {
            if (!PhotonNetwork.IsMasterClient)
                return;

            if (photonView.OwnerActorNr !=
                messageInfo.Sender.ActorNumber)
            {
                return;
            }

            if (toolHolder == null ||
                !toolHolder.HasToolType(ToolType.Radar))
            {
                return;
            }

            double networkTime = PhotonNetwork.Time;

            if (networkTime < nextMasterScanTime)
                return;

            nextMasterScanTime = networkTime + scanCooldown;

            int revealedCount = ExecuteScan(true);

            photonView.RPC(
                nameof(RPC_PlayPulse),
                RpcTarget.All
            );

            photonView.RPC(
                nameof(RPC_ReportScanResult),
                messageInfo.Sender,
                revealedCount
            );
        }

        [PunRPC]
        private void RPC_PlayPulse()
        {
            PlayPulseLocally();
        }

        [PunRPC]
        private void RPC_ReportScanResult(int revealedCount)
        {
            if (PhotonNetwork.InRoom && !photonView.IsMine)
                return;

            Debug.Log(
                $"Radar scan revealed {revealedCount} new object(s)."
            );
        }

        private int ExecuteScan(bool authoritativeOnlineScan)
        {
            if (overlapBuffer == null ||
                overlapBuffer.Length != maximumDetectedColliders)
            {
                overlapBuffer = new Collider[
                    Mathf.Max(8, maximumDetectedColliders)
                ];
            }

            int hitCount = Physics.OverlapSphereNonAlloc(
                transform.position,
                scanRadius,
                overlapBuffer,
                revealableLayers,
                QueryTriggerInteraction.Collide
            );

            if (hitCount >= overlapBuffer.Length)
            {
                Debug.LogWarning(
                    $"Radar scan buffer on {gameObject.name} is full. " +
                    "Increase Maximum Detected Colliders."
                );
            }

            HashSet<int> processedRevealables = new HashSet<int>();
            int revealedCount = 0;

            for (int i = 0; i < hitCount; i++)
            {
                Collider detectedCollider = overlapBuffer[i];

                if (detectedCollider == null)
                    continue;

                RadarRevealable revealable =
                    detectedCollider.GetComponentInParent<RadarRevealable>();

                if (revealable == null)
                    continue;

                int instanceId = revealable.GetInstanceID();

                if (!processedRevealables.Add(instanceId))
                    continue;

                bool newlyRevealed = authoritativeOnlineScan
                    ? revealable.MasterReveal()
                    : revealable.RevealOffline();

                if (newlyRevealed)
                    revealedCount++;
            }

            return revealedCount;
        }

        private void PlayPulseLocally()
        {
            if (pulseParticles != null)
            {
                pulseParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                pulseParticles.Play(true);
            }

            if (audioSource != null && scanSound != null)
                audioSource.PlayOneShot(scanSound);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, scanRadius);
        }
    }
}
