using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Tools
{
    public class ToolPickup : MonoBehaviourPun
    {
        [Header("Item")]
        [SerializeField] private ToolType toolType = ToolType.None;

        [Header("World Representation")]
        [SerializeField] private GameObject worldVisualRoot;
        [SerializeField] private Collider pickupCollider;

        [Header("State")]
        [SerializeField] private bool isTaken;
        [SerializeField] private bool isConsumed;

        [Header("Pickup Request Protection")]
        [Min(0.05f)] [SerializeField] private float localRequestCooldown = 0.2f;
        [SerializeField] private bool returnToSpawnIfHolderDisconnects = true;

        private Renderer[] cachedRenderers;
        private Light[] cachedLights;
        private Vector3 originalSpawnPosition;

        private int blockedActorNumber = -1;
        private float blockedUntilNetworkTime;
        private int holderActorNumber = -1;
        private float nextLocalRequestTime;

        private static readonly Dictionary<int, ToolPickup> OfflineRegistry =
            new Dictionary<int, ToolPickup>();

        public ToolType ToolType => toolType;
        public bool IsTaken => isTaken;
        public bool IsConsumed => isConsumed;
        public bool IsAvailable => !isTaken && !isConsumed;
        public int PickupId =>
            photonView != null && photonView.ViewID != 0
                ? photonView.ViewID
                : -Mathf.Abs(GetInstanceID());

        private void Awake()
        {
            originalSpawnPosition = transform.position;

            if (pickupCollider == null)
                pickupCollider = GetComponent<Collider>();

            cachedRenderers = GetComponentsInChildren<Renderer>(true);
            cachedLights = GetComponentsInChildren<Light>(true);
            RegisterOfflineIdentity();
        }

        private void Start()
        {
            ApplyWorldState();
            RegisterOfflineIdentity();
        }

        private void OnDestroy()
        {
            int id = -Mathf.Abs(GetInstanceID());
            if (OfflineRegistry.TryGetValue(id, out ToolPickup pickup) && pickup == this)
                OfflineRegistry.Remove(id);
        }

        private void Update()
        {
            if (
                !returnToSpawnIfHolderDisconnects ||
                !PhotonNetwork.InRoom ||
                !PhotonNetwork.IsMasterClient ||
                isConsumed ||
                !isTaken ||
                holderActorNumber <= 0 ||
                PhotonNetwork.CurrentRoom == null
            )
            {
                return;
            }

            if (PhotonNetwork.CurrentRoom.Players.ContainsKey(holderActorNumber))
                return;

            holderActorNumber = -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            isTaken = false;
            transform.position = originalSpawnPosition;

            ApplyWorldState();
            BroadcastCurrentWorldState();
        }

        private void OnTriggerEnter(Collider other)
        {
            TryRequestPickup(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryRequestPickup(other);
        }

        private void TryRequestPickup(Collider other)
        {
            if (!IsAvailable || Time.time < nextLocalRequestTime)
                return;

            if (!other.CompareTag("Player"))
                return;

            PhotonView playerView = other.GetComponentInParent<PhotonView>();
            if (
                playerView == null ||
                (PhotonNetwork.InRoom && !playerView.IsMine)
            )
                return;

            int localActorNumber =
                PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null
                    ? PhotonNetwork.LocalPlayer.ActorNumber
                    : -1;

            if (
                localActorNumber == blockedActorNumber &&
                GetNetworkTime() < blockedUntilNetworkTime
            )
            {
                return;
            }

            PlayerToolHolder holder = other.GetComponentInParent<PlayerToolHolder>();
            if (holder == null || !holder.CanEquipFromPickup(toolType, PickupId))
                return;

            nextLocalRequestTime = Time.time + localRequestCooldown;

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_RequestPickup),
                    RpcTarget.MasterClient,
                    playerView.ViewID
                );
            }
            else
            {
                CompletePickupOffline(holder);
            }
        }

        [PunRPC]
        private void RPC_RequestPickup(int playerViewId, PhotonMessageInfo messageInfo)
        {
            if (!PhotonNetwork.IsMasterClient || !IsAvailable)
                return;

            PhotonView playerView = PhotonView.Find(playerViewId);

            if (
                playerView == null ||
                playerView.OwnerActorNr != messageInfo.Sender.ActorNumber
            )
            {
                return;
            }

            PlayerToolHolder holder = playerView.GetComponent<PlayerToolHolder>();
            if (holder == null)
                return;

            MasterTryAssignToHolder(holder, messageInfo.Sender.ActorNumber);
        }

        private void CompletePickupOffline(PlayerToolHolder holder)
        {
            if (!IsAvailable || holder == null)
                return;

            MasterTryAssignToHolder(holder, -1);
        }

        public void RequestDrop(
            PlayerToolHolder holder,
            int slotIndex,
            Vector3 dropPosition,
            float repickDelay
        )
        {
            // Do not reject the request using the local cached isTaken value.
            // The MasterClient owns the authoritative validation and may already
            // know the item is taken while this client is one state update behind.
            if (holder == null || isConsumed)
                return;

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                int playerViewId = holder.photonView.ViewID;
                photonView.RPC(
                    nameof(RPC_RequestDrop),
                    RpcTarget.MasterClient,
                    playerViewId,
                    slotIndex,
                    dropPosition.x,
                    dropPosition.y,
                    dropPosition.z,
                    repickDelay
                );
            }
            else
            {
                CompleteDropOffline(holder, slotIndex, dropPosition, repickDelay);
            }
        }

        [PunRPC]
        private void RPC_RequestDrop(
            int playerViewId,
            int slotIndex,
            float x,
            float y,
            float z,
            float repickDelay,
            PhotonMessageInfo messageInfo
        )
        {
            if (!PhotonNetwork.IsMasterClient || !isTaken || isConsumed)
                return;

            PhotonView playerView = PhotonView.Find(playerViewId);

            if (
                playerView == null ||
                playerView.OwnerActorNr != messageInfo.Sender.ActorNumber
            )
            {
                return;
            }

            PlayerToolHolder holder = playerView.GetComponent<PlayerToolHolder>();

            if (
                holder == null ||
                holder.GetPickupViewIdAtSlot(slotIndex) != PickupId
            )
            {
                return;
            }

            if (!holder.MasterClearFromPickup(slotIndex, PickupId))
                return;

            CompleteWorldDrop(
                new Vector3(x, y, z),
                messageInfo.Sender.ActorNumber,
                repickDelay
            );
        }

        internal void MasterForceDrop(
            PlayerToolHolder holder,
            int slotIndex,
            Vector3 dropPosition,
            float repickDelay
        )
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            if (!isTaken || isConsumed || holder == null)
                return;

            if (
                holder.GetPickupViewIdAtSlot(slotIndex) != PickupId ||
                !holder.MasterClearFromPickup(slotIndex, PickupId)
            )
            {
                return;
            }

            int actorNumber =
                PhotonNetwork.InRoom && holder.photonView != null
                    ? holder.photonView.OwnerActorNr
                    : -1;
            CompleteWorldDrop(dropPosition, actorNumber, repickDelay);
        }

        private void CompleteDropOffline(
            PlayerToolHolder holder,
            int slotIndex,
            Vector3 dropPosition,
            float repickDelay
        )
        {
            if (
                !isTaken ||
                holder == null ||
                holder.GetPickupViewIdAtSlot(slotIndex) != PickupId ||
                !holder.MasterClearFromPickup(slotIndex, PickupId)
            )
            {
                return;
            }

            CompleteWorldDrop(dropPosition, -1, repickDelay);
        }

        private void CompleteWorldDrop(
            Vector3 dropPosition,
            int blockedActor,
            float repickDelay
        )
        {
            isTaken = false;
            isConsumed = false;
            holderActorNumber = -1;
            blockedActorNumber = blockedActor;
            blockedUntilNetworkTime = GetNetworkTime() + Mathf.Max(0f, repickDelay);
            transform.position = dropPosition;

            ApplyWorldState();
            BroadcastCurrentWorldState();
        }

        [PunRPC]
        private void RPC_ApplyWorldState(
            bool taken,
            bool consumed,
            float x,
            float y,
            float z,
            int blockedActor,
            float blockedUntil,
            int holderActor
        )
        {
            isTaken = taken;
            isConsumed = consumed;
            transform.position = new Vector3(x, y, z);
            blockedActorNumber = blockedActor;
            blockedUntilNetworkTime = blockedUntil;
            holderActorNumber = holderActor;
            ApplyWorldState();
        }

        private void BroadcastCurrentWorldState()
        {
            if (!PhotonNetwork.InRoom)
                return;

            PhotonNetwork.RemoveRPCs(photonView);

            photonView.RPC(
                nameof(RPC_ApplyWorldState),
                RpcTarget.OthersBuffered,
                isTaken,
                isConsumed,
                transform.position.x,
                transform.position.y,
                transform.position.z,
                blockedActorNumber,
                blockedUntilNetworkTime,
                holderActorNumber
            );
        }

        private void ApplyWorldState()
        {
            bool visible = !isTaken && !isConsumed;

            if (worldVisualRoot != null)
            {
                if (worldVisualRoot.activeSelf != visible)
                    worldVisualRoot.SetActive(visible);
            }
            else
            {
                if (cachedRenderers != null)
                {
                    foreach (Renderer cachedRenderer in cachedRenderers)
                    {
                        if (cachedRenderer != null)
                            cachedRenderer.enabled = visible;
                    }
                }

                if (cachedLights != null)
                {
                    foreach (Light cachedLight in cachedLights)
                    {
                        if (cachedLight != null)
                            cachedLight.enabled = visible;
                    }
                }
            }

            if (pickupCollider != null)
                pickupCollider.enabled = visible;
        }

        private static float GetNetworkTime()
        {
            return PhotonNetwork.InRoom ? (float)PhotonNetwork.Time : Time.time;
        }

        public static ToolPickup FindById(int pickupId)
        {
            if (pickupId > 0)
            {
                PhotonView view = PhotonView.Find(pickupId);
                return view != null ? view.GetComponent<ToolPickup>() : null;
            }

            OfflineRegistry.TryGetValue(pickupId, out ToolPickup pickup);
            return pickup;
        }

        public bool MasterTryAssignToHolder(
            PlayerToolHolder holder,
            int holderActor = -1
        )
        {
            if (holder == null || !IsAvailable)
                return false;
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;

            int equippedSlot = holder.MasterEquipFromPickup(toolType, PickupId);
            if (equippedSlot < 0)
                return false;

            isTaken = true;
            isConsumed = false;
            holderActorNumber = holderActor > 0
                ? holderActor
                : PhotonNetwork.InRoom && holder.photonView != null
                    ? holder.photonView.OwnerActorNr
                    : -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            ApplyWorldState();
            BroadcastCurrentWorldState();
            return true;
        }

        public void MasterPlaceInWorld(Vector3 worldPosition)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            if (isConsumed)
                return;

            transform.position = worldPosition;
            isTaken = false;
            holderActorNumber = -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            ApplyWorldState();
            BroadcastCurrentWorldState();
        }

        public bool CanMasterConsume(PlayerToolHolder holder, int slotIndex)
        {
            return holder != null && isTaken && !isConsumed &&
                   slotIndex >= 0 &&
                   holder.GetPickupViewIdAtSlot(slotIndex) == PickupId &&
                   holder.GetToolAtSlot(slotIndex) == toolType;
        }

        public bool MasterConsumeFromHolder(
            PlayerToolHolder holder,
            int slotIndex
        )
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;
            if (!CanMasterConsume(holder, slotIndex))
                return false;
            if (!holder.MasterClearFromPickup(slotIndex, PickupId))
                return false;

            isTaken = false;
            isConsumed = true;
            holderActorNumber = -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            ApplyWorldState();
            BroadcastCurrentWorldState();
            return true;
        }

        private void RegisterOfflineIdentity()
        {
            OfflineRegistry[-Mathf.Abs(GetInstanceID())] = this;
        }
    }
}
