using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Tools;

namespace Unoth.DemoGameplay.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerToolHolder))]
    [RequireComponent(typeof(PlayerHealth))]
    [RequireComponent(typeof(GameplayInputRouter))]
    public class PlayerItemUseController : MonoBehaviourPun
    {
        private PlayerToolHolder toolHolder;
        private PlayerHealth playerHealth;
        private GameplayInputRouter inputRouter;

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            toolHolder = GetComponent<PlayerToolHolder>();
            playerHealth = GetComponent<PlayerHealth>();
            inputRouter = GetComponent<GameplayInputRouter>();
        }

        private void Update()
        {
            if (!IsLocalPlayer || inputRouter == null)
                return;

            if (inputRouter.WasPressed(GameplayAction.UseSelectedConsumable))
                TryUseSelectedItem();
        }

        public bool TryUseSelectedItem()
        {
            if (!IsLocalPlayer || toolHolder == null)
                return false;

            int slotIndex = toolHolder.SelectedSlotIndex;
            ToolType toolType = toolHolder.GetToolAtSlot(slotIndex);
            if (
                toolType != ToolType.SmallHealthPotion &&
                toolType != ToolType.LargeHealthPotion
            )
            {
                return false;
            }

            if (!playerHealth.IsFullHealth && inputRouter != null && !inputRouter.TryPrepareAction(GameplayAction.UseSelectedConsumable))
                return false;

            int pickupId = toolHolder.GetPickupViewIdAtSlot(slotIndex);

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_RequestUsePotion),
                    RpcTarget.MasterClient,
                    slotIndex,
                    pickupId
                );
            }
            else
            {
                MasterUsePotion(slotIndex, pickupId);
            }

            return true;
        }

        [PunRPC]
        private void RPC_RequestUsePotion(
            int slotIndex,
            int pickupId,
            PhotonMessageInfo messageInfo
        )
        {
            if (!PhotonNetwork.IsMasterClient)
                return;
            if (messageInfo.Sender.ActorNumber != photonView.OwnerActorNr)
                return;

            MasterUsePotion(slotIndex, pickupId);
        }

        private void MasterUsePotion(int slotIndex, int pickupId)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            if (toolHolder == null || playerHealth == null)
                return;
            if (toolHolder.GetPickupViewIdAtSlot(slotIndex) != pickupId)
                return;

            ToolType toolType = toolHolder.GetToolAtSlot(slotIndex);
            InventoryItemInfo info = InventoryItemCatalog.Get(toolType);
            if (info == null || info.HealAmount <= 0)
                return;

            ToolPickup pickup = ToolPickup.FindById(pickupId);
            if (pickup == null || !pickup.CanMasterConsume(toolHolder, slotIndex))
                return;

            if (playerHealth.IsFullHealth)
            {
                toolHolder.MasterNotifyOwner("Health already full");
                return;
            }

            int healed = playerHealth.MasterHeal(info.HealAmount);
            if (healed <= 0)
                return;

            if (!pickup.MasterConsumeFromHolder(toolHolder, slotIndex))
            {
                Debug.LogError(
                    $"Potion {pickupId} healed the player but could not be consumed.",
                    this
                );
                return;
            }

            toolHolder.MasterNotifyOwner(
                healed == 1 ? "1 heart restored" : $"{healed} hearts restored"
            );
        }
    }
}
