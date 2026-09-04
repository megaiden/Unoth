using System.Collections;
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
        [Header("Chest State")]
        [SerializeField] private bool isOpen;

        [Header("Reward")]
        [SerializeField] private ToolType rewardType = ToolType.DungeonKey;
        [Tooltip("Optional Resources-relative override for an item not registered in the catalog.")]
        [SerializeField] private string rewardPickupResourcePathOverride;
        [SerializeField] private Transform rewardPreviewAnchor;
        [SerializeField] private Transform rewardSpawnPoint;
        [Min(0.25f)] [SerializeField] private float presentationDuration = 2.5f;
        [Min(1f)] [SerializeField] private float maximumRequestDistance = 2.75f;

        [Header("Visuals")]
        [SerializeField] private GameObject closedVisual;
        [SerializeField] private GameObject openVisual;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip openSound;

        private GameObject previewObject;
        private Coroutine previewCoroutine;
        private bool claimCommitted;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();
        }

        private void Start()
        {
            UpdateVisuals();
        }

        public bool CanInteract(PlayerToolHolder playerToolHolder)
        {
            return !isOpen && !claimCommitted;
        }

        public void Interact(PlayerToolHolder playerToolHolder)
        {
            if (playerToolHolder == null || !CanInteract(playerToolHolder))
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
            PhotonMessageInfo messageInfo
        )
        {
            if (!PhotonNetwork.IsMasterClient)
                return;

            PhotonView playerView = PhotonView.Find(playerViewId);
            if (
                playerView == null ||
                playerView.OwnerActorNr != messageInfo.Sender.ActorNumber ||
                Vector3.Distance(playerView.transform.position, transform.position) >
                maximumRequestDistance
            )
            {
                return;
            }

            MasterOpenChest(playerView.GetComponent<PlayerToolHolder>());
        }

        private void MasterOpenChest(PlayerToolHolder holder)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            if (holder == null || isOpen || claimCommitted)
                return;

            // Atomic claim: all later requests are rejected before reward creation.
            claimCommitted = true;
            isOpen = true;
            UpdateVisuals();

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(nameof(RPC_SetOpenState), RpcTarget.OthersBuffered);
                photonView.RPC(
                    nameof(RPC_PlayTransientReveal),
                    RpcTarget.All,
                    (int)rewardType
                );
            }
            else
            {
                PlayTransientReveal(rewardType);
            }

            CreateAndAwardReward(holder);
        }

        private void CreateAndAwardReward(PlayerToolHolder holder)
        {
            InventoryItemInfo info = InventoryItemCatalog.Get(rewardType);
            string resourcePath = !string.IsNullOrWhiteSpace(rewardPickupResourcePathOverride)
                ? rewardPickupResourcePathOverride
                : info != null ? info.PickupResourcePath : string.Empty;

            if (string.IsNullOrWhiteSpace(resourcePath))
            {
                Debug.LogError(
                    $"{gameObject.name}: no pickup Resources path is registered for {rewardType}.",
                    this
                );
                return;
            }

            Vector3 spawnPosition = GetRewardSpawnPosition();
            Quaternion pickupRotation = Quaternion.Euler(60f, 0f, 0f);
            GameObject rewardObject;

            if (PhotonNetwork.InRoom)
            {
                rewardObject = PhotonNetwork.InstantiateRoomObject(
                    resourcePath,
                    spawnPosition,
                    pickupRotation
                );
            }
            else
            {
                GameObject prefab = Resources.Load<GameObject>(resourcePath);
                rewardObject = prefab != null
                    ? Instantiate(prefab, spawnPosition, pickupRotation)
                    : null;
            }

            ToolPickup pickup = rewardObject != null
                ? rewardObject.GetComponent<ToolPickup>()
                : null;

            if (pickup == null)
            {
                Debug.LogError(
                    $"{gameObject.name}: reward prefab '{resourcePath}' is missing ToolPickup.",
                    this
                );
                return;
            }

            int actorNumber =
                PhotonNetwork.InRoom && holder.photonView != null
                    ? holder.photonView.OwnerActorNr
                    : -1;

            if (!pickup.MasterTryAssignToHolder(holder, actorNumber))
            {
                pickup.MasterPlaceInWorld(spawnPosition);
                string displayName = InventoryItemCatalog.GetDisplayName(rewardType);
                holder.MasterNotifyOwner(
                    $"Inventory full — {displayName} left by the chest"
                );
            }
        }

        [PunRPC]
        private void RPC_SetOpenState()
        {
            isOpen = true;
            claimCommitted = true;
            UpdateVisuals();
        }

        [PunRPC]
        private void RPC_PlayTransientReveal(int toolValue)
        {
            PlayTransientReveal((ToolType)toolValue);
        }

        private void PlayTransientReveal(ToolType toolType)
        {
            UpdateVisuals();

            if (audioSource != null && openSound != null)
                audioSource.PlayOneShot(openSound);

            if (previewCoroutine != null)
                StopCoroutine(previewCoroutine);
            previewCoroutine = StartCoroutine(ShowRewardPreview(toolType));
        }

        private IEnumerator ShowRewardPreview(ToolType toolType)
        {
            if (previewObject != null)
                Destroy(previewObject);

            InventoryItemInfo info = InventoryItemCatalog.Get(toolType);
            Sprite sprite = info != null && !string.IsNullOrEmpty(info.IconResourcePath)
                ? Resources.Load<Sprite>(info.IconResourcePath)
                : null;

            if (sprite != null)
            {
                previewObject = new GameObject("RewardPreview");
                Transform anchor = rewardPreviewAnchor != null
                    ? rewardPreviewAnchor
                    : transform;
                previewObject.transform.SetParent(anchor, false);
                previewObject.transform.localPosition = rewardPreviewAnchor != null
                    ? Vector3.zero
                    : Vector3.up * 1.15f;

                SpriteRenderer renderer = previewObject.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sortingOrder = 100;
            }

            yield return new WaitForSeconds(presentationDuration);

            if (previewObject != null)
                Destroy(previewObject);
            previewObject = null;
            previewCoroutine = null;
        }

        private Vector3 GetRewardSpawnPosition()
        {
            return rewardSpawnPoint != null
                ? rewardSpawnPoint.position
                : transform.position + transform.forward * 0.9f + Vector3.up * 0.2f;
        }

        private void UpdateVisuals()
        {
            if (closedVisual != null)
                closedVisual.SetActive(!isOpen);
            if (openVisual != null)
                openVisual.SetActive(isOpen);
        }
    }
}
