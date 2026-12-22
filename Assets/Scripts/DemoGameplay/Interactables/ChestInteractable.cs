
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;

namespace Unoth.DemoGameplay.Interactables
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class ChestInteractable : MonoBehaviourPun, IInteractable
    {
        private static readonly HashSet<ChestInteractable> ActiveChestSet =
            new HashSet<ChestInteractable>();

        public static IEnumerable<ChestInteractable> ActiveChests =>
            ActiveChestSet;

        [Header("Chest State")]
        [SerializeField] private bool isOpen;

        [Header("Reward")]
        [SerializeField] private ToolType rewardType = ToolType.DungeonKey;

        [Tooltip("Optional Resources-relative override.")]
        [SerializeField]
        private string rewardPickupResourcePathOverride;

        // Preserved for compatibility with existing prefabs.
        [SerializeField] private Transform rewardPreviewAnchor;
        [SerializeField] private Transform rewardSpawnPoint;

        [Min(0.25f)]
        [SerializeField] private float presentationDuration = 0.65f;

        [Min(1f)]
        [SerializeField] private float maximumRequestDistance = 2.75f;

        [Header("Front Interaction")]

        [Tooltip("Maximum angle allowed from the front of the chest.")]
        [Range(20f, 85f)]
        [SerializeField] private float frontInteractionAngle = 60f;

        [Header("Visuals")]
        [SerializeField] private GameObject closedVisual;
        [SerializeField] private GameObject openVisual;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip openSound;

        [Range(0f, 1f)]
        [SerializeField] private float openSoundGain = 0.3f;

        private bool claimCommitted;
        private bool revealPlayed;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();
        }

        private void OnEnable()
        {
            ActiveChestSet.Add(this);
            Unoth.DemoGameplay.Radar.DungeonMapSceneIndex.Register(this);
        }

        private void OnDisable()
        {
            ActiveChestSet.Remove(this);
        }

        private void OnDestroy()
        {
            Unoth.DemoGameplay.Radar.DungeonMapSceneIndex.Remove(this);
            ActiveChestSet.Remove(this);
        }

        private void Start()
        {
            UpdateVisuals();
        }

        // --------------------------------------------------
        // FRONT-ONLY INTERACTION
        // --------------------------------------------------

        private bool IsPlayerInFront(PlayerToolHolder holder)
        {
            if (holder == null)
                return false;

            // In UNOTH's chest prefab, the front faces
            // the root's local negative Z direction.
            Vector3 chestFront = -transform.forward;
            chestFront.y = 0f;

            Vector3 toPlayer =
                holder.transform.position - transform.position;

            toPlayer.y = 0f;

            if (chestFront.sqrMagnitude < 0.0001f ||
                toPlayer.sqrMagnitude < 0.0001f)
                return false;

            chestFront.Normalize();
            toPlayer.Normalize();

            float alignment =
                Vector3.Dot(chestFront, toPlayer);

            float requiredAlignment =
                Mathf.Cos(frontInteractionAngle * Mathf.Deg2Rad);

            return alignment >= requiredAlignment;
        }

        public bool CanInteract(PlayerToolHolder playerToolHolder)
        {
            if (playerToolHolder == null ||
                isOpen ||
                claimCommitted)
                return false;

            // This is also used by PlayerInteractor
            // to decide whether to show the E prompt.
            return IsPlayerInFront(playerToolHolder);
        }

        public void Interact(PlayerToolHolder playerToolHolder)
        {
            if (playerToolHolder == null ||
                !CanInteract(playerToolHolder))
                return;

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_RequestOpenChest),
                    RpcTarget.MasterClient,
                    playerToolHolder.photonView.ViewID
                );
            }
            else
            {
                MasterOpenChest(playerToolHolder);
            }
        }

        [PunRPC]
        private void RPC_RequestOpenChest(
            int playerViewId,
            PhotonMessageInfo messageInfo)
        {
            if (!PhotonNetwork.IsMasterClient)
                return;

            PhotonView playerView =
                PhotonView.Find(playerViewId);

            if (playerView == null ||
                playerView.OwnerActorNr !=
                    messageInfo.Sender.ActorNumber ||
                Vector3.Distance(
                    playerView.transform.position,
                    transform.position) > maximumRequestDistance)
            {
                return;
            }

            PlayerToolHolder holder =
                playerView.GetComponent<PlayerToolHolder>();

            // Validate the front on the MasterClient too.
            // A remote player cannot open from behind.
            if (!CanInteract(holder))
                return;

            MasterOpenChest(holder);
        }

        private void MasterOpenChest(PlayerToolHolder holder)
        {
            if (PhotonNetwork.InRoom &&
                !PhotonNetwork.IsMasterClient)
                return;

            // Check the front again before committing.
            if (holder == null || !CanInteract(holder))
                return;

            claimCommitted = true;
            isOpen = true;
            UpdateVisuals();

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_SetOpenState),
                    RpcTarget.OthersBuffered);

                photonView.RPC(
                    nameof(RPC_PlayTransientReveal),
                    RpcTarget.All);
            }
            else
            {
                PlayTransientReveal();
            }

            CreatePersistentWorldReward(holder);
        }

        // --------------------------------------------------
        // ORIGINAL WORKING REWARD SYSTEM — UNCHANGED
        // --------------------------------------------------

        private void CreatePersistentWorldReward(
            PlayerToolHolder opener)
        {
            InventoryItemInfo info =
                InventoryItemCatalog.Get(rewardType);

            string resourcePath =
                !string.IsNullOrWhiteSpace(
                    rewardPickupResourcePathOverride)
                    ? rewardPickupResourcePathOverride
                    : info != null
                        ? info.PickupResourcePath
                        : string.Empty;

            if (string.IsNullOrWhiteSpace(resourcePath))
            {
                Debug.LogError(
                    $"{gameObject.name}: no pickup Resources " +
                    $"path is registered for {rewardType}.",
                    this);

                return;
            }

            Vector3 spawnPosition =
                GetRewardSpawnPosition(opener);

            Vector3 revealStartPosition =
                GetRewardRevealStartPosition(spawnPosition);

            Quaternion pickupRotation =
                Quaternion.Euler(60f, 0f, 0f);

            GameObject rewardObject;

            if (PhotonNetwork.InRoom)
            {
                rewardObject =
                    PhotonNetwork.InstantiateRoomObject(
                        resourcePath,
                        spawnPosition,
                        pickupRotation
                    );
            }
            else
            {
                GameObject prefab =
                    Resources.Load<GameObject>(resourcePath);

                rewardObject = prefab != null
                    ? Instantiate(
                        prefab,
                        spawnPosition,
                        pickupRotation)
                    : null;
            }

            ToolPickup pickup = rewardObject != null
                ? rewardObject.GetComponent<ToolPickup>()
                : null;

            if (pickup == null)
            {
                Debug.LogError(
                    $"{gameObject.name}: reward prefab " +
                    $"'{resourcePath}' is missing ToolPickup.",
                    this
                );

                if (rewardObject != null)
                {
                    if (PhotonNetwork.InRoom &&
                        PhotonNetwork.IsMasterClient)
                    {
                        PhotonNetwork.Destroy(rewardObject);
                    }
                    else
                    {
                        Destroy(rewardObject);
                    }
                }

                return;
            }

            pickup.MasterPlayChestEmergence(
                revealStartPosition,
                presentationDuration);

            if (opener != null)
            {
                opener.MasterNotifyOwner(
                    InventoryItemCatalog.GetDisplayName(rewardType) +
                    " appeared in front of the chest"
                );
            }

            Debug.Log(
                $"[Chest] Reward spawned at {spawnPosition} " +
                $"from {gameObject.name}.",
                this
            );
        }

        [PunRPC]
        private void RPC_SetOpenState()
        {
            isOpen = true;
            claimCommitted = true;
            UpdateVisuals();
        }

        [PunRPC]
        private void RPC_PlayTransientReveal()
        {
            PlayTransientReveal();
        }

        private void PlayTransientReveal()
        {
            if (revealPlayed)
                return;

            revealPlayed = true;
            UpdateVisuals();

            if (audioSource != null && openSound != null)
                audioSource.PlayOneShot(openSound, openSoundGain);
        }

        // --------------------------------------------------
        // WORKING PLAYER-SIDE ITEM SPAWN — UNCHANGED
        // --------------------------------------------------


        private Vector3 GetRewardSpawnPosition(PlayerToolHolder opener)
        {
            Vector3 chestCenter = GetChestCenter();

            // Keep the working position in front of the chest.
            Vector3 frontDirection = opener != null
                ? opener.transform.position - chestCenter
                : -transform.forward;

            frontDirection.y = 0f;

            if (frontDirection.sqrMagnitude < 0.001f)
                frontDirection = -transform.forward;

            frontDirection.y = 0f;

            if (frontDirection.sqrMagnitude < 0.001f)
                frontDirection = Vector3.forward;

            frontDirection.Normalize();

            // Preserve the existing horizontal placement.
            Vector3 spawnPosition =
                chestCenter + frontDirection * 0.85f;

            // FIX: Use Naika's FEET instead of the chest's center.
            float floorY = transform.position.y;

            if (opener != null)
            {
                var player =
                    opener.GetComponent<Behaviors.PlayerActionsBehaviour>();

                if (player != null && player.BodyCollider != null)
                {
                    floorY = player.BodyCollider.bounds.min.y;
                }
                else
                {
                    floorY = opener.transform.position.y;
                }
            }

            // Place the pickup just above the floor.
            spawnPosition.y = floorY + 0.2f;

            return spawnPosition;
        }

        private Vector3 GetRewardRevealStartPosition(
            Vector3 finalPosition)
        {
            return finalPosition + Vector3.up * 0.9f;
        }

        private Vector3 GetChestCenter()
        {
            Bounds? bounds = null;

            EncapsulateVisualBounds(closedVisual, ref bounds);
            EncapsulateVisualBounds(openVisual, ref bounds);

            return bounds.HasValue
                ? bounds.Value.center
                : transform.position;
        }

        private void EncapsulateVisualBounds(
            GameObject root,
            ref Bounds? bounds)
        {
            if (root == null)
                return;

            Renderer[] renderers =
                root.GetComponentsInChildren<Renderer>(true);

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null)
                    continue;

                if (bounds.HasValue)
                {
                    Bounds b = bounds.Value;
                    b.Encapsulate(renderers[i].bounds);
                    bounds = b;
                }
                else
                {
                    bounds = renderers[i].bounds;
                }
            }
        }

        private void UpdateVisuals()
        {
            if (closedVisual != null)
                closedVisual.SetActive(!isOpen);

            if (openVisual != null)
                openVisual.SetActive(isOpen);
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Vector3 front = -transform.forward;
            front.y = 0f;

            if (front.sqrMagnitude < 0.001f)
                return;

            front.Normalize();

            Gizmos.color = Color.green;
            Gizmos.DrawRay(
                transform.position,
                front * 1.5f);
        }
#endif
    }
}
