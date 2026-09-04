using Photon.Pun;
using System.Collections.Generic;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Dungeon;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;

namespace Unoth.DemoGameplay.Interactables
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class KeyDoorInteractable : MonoBehaviourPun, IInteractable
    {
        [Header("Door")]
        [SerializeField]
        private DoorController doorToOpen;

        [Header("Required Item")]
        [SerializeField]
        private ToolType requiredItem = ToolType.DungeonKey;

        [SerializeField]
        private bool consumeKeyOnUse = true;

        [Header("Activation")]
        [Tooltip(
            "Leave OFF for automatic proximity doors. " +
            "Enable only if the door should also work with the normal Interact button."
        )]
        [SerializeField]
        private bool allowManualInteract = false;

        [Header("Proximity Validation")]
        [Tooltip(
            "The BoxCollider used by InteractionZone. " +
            "Online requests are validated against this zone instead of the door root pivot."
        )]
        [SerializeField]
        private Collider proximityZone;

        [Tooltip(
            "Extra world-space tolerance around the InteractionZone " +
            "used when validating a multiplayer request."
        )]
        [Min(0f)]
        [SerializeField]
        private float proximityValidationPadding = 0.75f;

        [Tooltip(
            "Fallback distance used only when Proximity Zone is not assigned."
        )]
        [Min(1f)]
        [SerializeField]
        private float fallbackMaximumRequestDistance = 5f;

        [Header("Locked Feedback")]
        [SerializeField]
        private AudioSource lockedAudioSource;

        [SerializeField]
        private AudioClip lockedRattle;

        [Min(0.1f)]
        [SerializeField]
        private float lockedFeedbackCooldown = 0.75f;

        [Header("Debug")]
        [SerializeField]
        private bool debugLogging = true;

        private bool unlockCommitted;

        private readonly Dictionary<int, double>
            nextLockedFeedbackByPlayer =
                new Dictionary<int, double>();

        private void Awake()
        {
            // Automatically find InteractionZone if the reference
            // was not assigned manually.
            if (proximityZone == null)
            {
                KeyDoorProximityTrigger proximityTrigger =
                    GetComponentInChildren<KeyDoorProximityTrigger>(
                        true
                    );

                if (proximityTrigger != null)
                {
                    proximityZone =
                        proximityTrigger.GetComponent<Collider>();
                }
            }

            if (lockedAudioSource != null)
            {
                lockedAudioSource.playOnAwake = false;
                lockedAudioSource.loop = false;
            }
        }

        // -----------------------------------------------------
        // OPTIONAL MANUAL INTERACTION
        // -----------------------------------------------------

        public bool CanInteract(
            PlayerToolHolder playerToolHolder
        )
        {
            if (!allowManualInteract)
                return false;

            return
                playerToolHolder != null &&
                doorToOpen != null &&
                !doorToOpen.IsOpen &&
                !unlockCommitted;
        }

        public void Interact(
            PlayerToolHolder playerToolHolder
        )
        {
            if (!allowManualInteract)
                return;

            TryProximityInteraction(
                playerToolHolder
            );
        }

        // -----------------------------------------------------
        // AUTOMATIC PROXIMITY INTERACTION
        // -----------------------------------------------------

        public void TryProximityInteraction(
            PlayerToolHolder playerToolHolder
        )
        {
            if (
                playerToolHolder == null ||
                doorToOpen == null ||
                doorToOpen.IsOpen ||
                unlockCommitted
            )
            {
                return;
            }

            PhotonView playerView =
                playerToolHolder.GetComponent<PhotonView>();

            if (debugLogging)
            {
                Debug.Log(
                    $"[KeyDoor] Proximity request from " +
                    $"{playerToolHolder.name}. " +
                    $"InRoom={PhotonNetwork.InRoom}, " +
                    $"DoorViewId={photonView.ViewID}, " +
                    $"PlayerViewId=" +
                    $"{(playerView != null ? playerView.ViewID : 0)}"
                );
            }

            // -----------------------------
            // MULTIPLAYER
            // -----------------------------

            if (PhotonNetwork.InRoom)
            {
                if (
                    playerView == null ||
                    playerView.ViewID == 0
                )
                {
                    Debug.LogError(
                        "[KeyDoor] Player has no valid PhotonView."
                    );

                    return;
                }

                // Only the local player sends the request.
                if (!playerView.IsMine)
                    return;

                if (
                    photonView == null ||
                    photonView.ViewID == 0
                )
                {
                    Debug.LogError(
                        $"[KeyDoor] {gameObject.name} has a PhotonView " +
                        "but its ViewID is 0. " +
                        "The scene PhotonView is not configured correctly."
                    );

                    return;
                }

                photonView.RPC(
                    nameof(RPC_RequestUnlock),
                    RpcTarget.MasterClient,
                    playerView.ViewID
                );

                return;
            }

            // -----------------------------
            // OFFLINE / LOCAL
            // -----------------------------

            MasterTryUnlock(
                playerToolHolder
            );
        }

        // -----------------------------------------------------
        // MASTER REQUEST
        // -----------------------------------------------------

        [PunRPC]
        private void RPC_RequestUnlock(
            int playerViewId,
            PhotonMessageInfo messageInfo
        )
        {
            if (!PhotonNetwork.IsMasterClient)
                return;

            if (
                doorToOpen == null ||
                doorToOpen.IsOpen ||
                unlockCommitted
            )
            {
                return;
            }

            PhotonView playerView =
                PhotonView.Find(playerViewId);

            if (playerView == null)
            {
                Debug.LogWarning(
                    $"[KeyDoor] Could not find player PhotonView " +
                    $"{playerViewId}."
                );

                return;
            }

            // Security:
            // the sender can only request interaction using
            // a player PhotonView that actually belongs to them.
            if (
                playerView.OwnerActorNr !=
                messageInfo.Sender.ActorNumber
            )
            {
                Debug.LogWarning(
                    "[KeyDoor] Rejected unlock request because " +
                    "the requesting actor does not own that player."
                );

                return;
            }

            // IMPORTANT:
            // Validate against InteractionZone,
            // NOT against the KeyDoor1 root pivot.
            if (
                !IsPlayerWithinValidProximity(
                    playerView.transform.position
                )
            )
            {
                if (debugLogging)
                {
                    Debug.LogWarning(
                        $"[KeyDoor] Request rejected because " +
                        $"{playerView.name} is outside the " +
                        $"InteractionZone validation area."
                    );
                }

                return;
            }

            PlayerToolHolder holder =
                playerView.GetComponent<PlayerToolHolder>();

            if (holder == null)
            {
                Debug.LogWarning(
                    "[KeyDoor] PlayerToolHolder not found " +
                    "on requesting player."
                );

                return;
            }

            MasterTryUnlock(holder);
        }

        // -----------------------------------------------------
        // PROXIMITY VALIDATION
        // -----------------------------------------------------

        private bool IsPlayerWithinValidProximity(
            Vector3 playerPosition
        )
        {
            if (proximityZone != null)
            {
                Bounds validationBounds =
                    proximityZone.bounds;

                // Bounds.Expand uses TOTAL size increase,
                // so multiply padding by 2.
                validationBounds.Expand(
                    proximityValidationPadding * 2f
                );

                return validationBounds.Contains(
                    playerPosition
                );
            }

            // Fallback only.
            float distance =
                Vector3.Distance(
                    playerPosition,
                    transform.position
                );

            return
                distance <=
                fallbackMaximumRequestDistance;
        }

        // -----------------------------------------------------
        // KEY VALIDATION / CONSUMPTION
        // -----------------------------------------------------

        private void MasterTryUnlock(
            PlayerToolHolder holder
        )
        {
            if (
                PhotonNetwork.InRoom &&
                !PhotonNetwork.IsMasterClient
            )
            {
                return;
            }

            if (
                holder == null ||
                doorToOpen == null ||
                doorToOpen.IsOpen ||
                unlockCommitted
            )
            {
                return;
            }

            int slotIndex =
                holder.FindSlotContainingTool(
                    requiredItem
                );

            if (debugLogging)
            {
                Debug.Log(
                    $"[KeyDoor] Looking for {requiredItem}. " +
                    $"Found slot={slotIndex}."
                );
            }

            // -------------------------------------------------
            // NO KEY
            // -------------------------------------------------

            if (slotIndex < 0)
            {
                if (debugLogging)
                {
                    Debug.Log(
                        $"[KeyDoor] {holder.name} does NOT have " +
                        $"{requiredItem}. Playing locked feedback."
                    );
                }

                PlayLockedFeedback(holder);
                return;
            }

            // -------------------------------------------------
            // KEY FOUND
            // -------------------------------------------------

            int pickupId =
                holder.GetPickupViewIdAtSlot(
                    slotIndex
                );

            if (debugLogging)
            {
                Debug.Log(
                    $"[KeyDoor] Key found in slot {slotIndex}. " +
                    $"PickupViewId={pickupId}."
                );
            }

            ToolPickup pickup =
                ToolPickup.FindById(
                    pickupId
                );

            if (pickup == null)
            {
                Debug.LogError(
                    $"[KeyDoor] {holder.name} has {requiredItem} " +
                    $"in inventory slot {slotIndex}, but the " +
                    $"ToolPickup with ViewID {pickupId} " +
                    "could not be found."
                );

                return;
            }

            if (
                consumeKeyOnUse &&
                !pickup.CanMasterConsume(
                    holder,
                    slotIndex
                )
            )
            {
                Debug.LogError(
                    $"[KeyDoor] ToolPickup {pickupId} exists, " +
                    "but it cannot currently be consumed from " +
                    $"{holder.name} slot {slotIndex}."
                );

                return;
            }

            // Commit BEFORE key consumption so two simultaneous
            // requests cannot consume two different keys.
            unlockCommitted = true;

            if (consumeKeyOnUse)
            {
                bool consumed =
                    pickup.MasterConsumeFromHolder(
                        holder,
                        slotIndex
                    );

                if (!consumed)
                {
                    unlockCommitted = false;

                    Debug.LogError(
                        $"[KeyDoor] Failed to consume " +
                        $"{requiredItem} from {holder.name}."
                    );

                    return;
                }
            }

            if (debugLogging)
            {
                Debug.Log(
                    $"[KeyDoor] SUCCESS. {holder.name} unlocked " +
                    $"{gameObject.name} with {requiredItem}."
                );
            }

            // DoorController remains the ONLY system
            // responsible for actually opening/moving the door.
            doorToOpen.OpenDoor();

            holder.MasterNotifyOwner(
                InventoryItemCatalog.GetDisplayName(
                    requiredItem
                ) + " used"
            );
        }

        // -----------------------------------------------------
        // LOCKED FEEDBACK
        // -----------------------------------------------------

        private void PlayLockedFeedback(
            PlayerToolHolder holder
        )
        {
            if (holder == null)
                return;

            if (
                doorToOpen == null ||
                doorToOpen.IsOpen ||
                unlockCommitted
            )
            {
                return;
            }

            int playerId =
                holder.photonView != null &&
                holder.photonView.ViewID != 0
                    ? holder.photonView.ViewID
                    : holder.GetInstanceID();

            double now =
                PhotonNetwork.InRoom
                    ? PhotonNetwork.Time
                    : Time.timeAsDouble;

            if (
                nextLockedFeedbackByPlayer.TryGetValue(
                    playerId,
                    out double nextAllowed
                ) &&
                now < nextAllowed
            )
            {
                return;
            }

            nextLockedFeedbackByPlayer[playerId] =
                now + lockedFeedbackCooldown;

            if (debugLogging)
            {
                Debug.Log(
                    $"[KeyDoor] Showing locked feedback to " +
                    $"{holder.name}."
                );
            }

            // Personal message.
            holder.MasterNotifyOwner(
                "It seems locked..."
            );

            // World sound.
            if (
                PhotonNetwork.InRoom &&
                photonView != null &&
                photonView.ViewID != 0
            )
            {
                photonView.RPC(
                    nameof(RPC_PlayLockedRattle),
                    RpcTarget.All
                );
            }
            else
            {
                PlayLockedRattleLocally();
            }
        }

        [PunRPC]
        private void RPC_PlayLockedRattle()
        {
            PlayLockedRattleLocally();
        }

        private void PlayLockedRattleLocally()
        {
            if (
                lockedAudioSource == null ||
                lockedRattle == null
            )
            {
                if (debugLogging)
                {
                    Debug.LogWarning(
                        "[KeyDoor] Locked sound could not play. " +
                        "Locked Audio Source or Locked Rattle is missing."
                    );
                }

                return;
            }

            if (lockedAudioSource.isPlaying)
                return;

            lockedAudioSource.PlayOneShot(
                lockedRattle
            );
        }

        private void OnDisable()
        {
            nextLockedFeedbackByPlayer.Clear();
        }
    }
}