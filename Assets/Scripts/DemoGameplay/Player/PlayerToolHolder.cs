using System;
using Behaviors;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.World;

namespace Unoth.DemoGameplay.Player
{
    /// <summary>
    /// Unified item inventory. Lamp, Jump, Glove, Radar, Sword and Bow all use
    /// the same slots and the same ToolPickup system.
    /// </summary>
    public class PlayerToolHolder : MonoBehaviourPunCallbacks
    {
        public const int BaseCapacity = 3;
        public const int MaximumSlots = 5;

        [Header("Inventory State")]
        [SerializeField] private ToolType[] items = new ToolType[MaximumSlots];
        [SerializeField] private int[] pickupViewIds = new int[MaximumSlots];
        [SerializeField] private int selectedSlotIndex;

        [Header("Equipped Item Visuals")]
        [SerializeField] private GameObject heldLampObject;
        [SerializeField] private GameObject heldJumpObject;
        [SerializeField] private GameObject heldGloveObject;
        [SerializeField] private GameObject heldRadarObject;
        [SerializeField] private GameObject heldSwordObject;
        [SerializeField] private GameObject heldBowObject;

        [Header("Animator Equipment State")]
        [Tooltip("Animator on the same player object. Used to switch to sword-specific locomotion clips.")]
        [SerializeField] private Animator playerAnimator;
        [SerializeField] private string swordEquippedParameterName = "hasSwordEquipped";

        private int swordEquippedParameterHash;
        private bool suppressOverflowDrops;

        [Header("Local Player UI")]
        [SerializeField] private PlayerToolUI toolUI;

        [Header("Selection")]
        [SerializeField] private KeyCode selectSlot1Key = KeyCode.Alpha1;
        [SerializeField] private KeyCode selectSlot2Key = KeyCode.Alpha2;
        [SerializeField] private KeyCode selectSlot3Key = KeyCode.Alpha3;
        [SerializeField] private bool allowMouseWheelSelection = true;

        [Header("Drop / Exchange")]
        [SerializeField] private KeyCode dropSelectedItemKey = KeyCode.Q;
        [Min(0.25f)][SerializeField] private float dropDistance = 1.25f;
        [SerializeField] private float dropHeightOffset = 0.1f;
        [Min(0f)][SerializeField] private float dropperRepickDelay = 1f;
        [SerializeField] private PlayerActionsBehaviour movementController;
        [SerializeField] private PlayerJumpAbility jumpAbility;
        [SerializeField] private GameplayInputRouter inputRouter;

        public event Action InventoryChanged;

        // Compatibility event for existing scripts. It now reports the selected item.
        public event Action<ToolType> ToolChanged;

        public int CurrentCapacity { get; private set; } = BaseCapacity;
        public int SelectedSlotIndex => selectedSlotIndex;
        public ToolType CurrentTool => GetToolAtSlot(selectedSlotIndex);
        public ToolType SelectedTool => CurrentTool;
        public int CurrentPickupViewId => GetPickupViewIdAtSlot(selectedSlotIndex);
        public bool HasTool => ItemCount > 0;
        public GameplayInputRouter InputRouter => inputRouter;
        public Transform HeldLamp => heldLampObject != null ? heldLampObject.transform : null;

        public int ItemCount
        {
            get
            {
                EnsureArrays();
                int count = 0;

                for (int i = 0; i < MaximumSlots; i++)
                {
                    if (items[i] != ToolType.None)
                        count++;
                }

                return count;
            }
        }

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            EnsureArrays();

            if (toolUI == null)
                toolUI = GetComponent<PlayerToolUI>();

            if (playerAnimator == null)
                playerAnimator = GetComponent<Animator>();

            swordEquippedParameterHash = Animator.StringToHash(swordEquippedParameterName);

            if (movementController == null)
                movementController = GetComponent<PlayerActionsBehaviour>();

            if (jumpAbility == null)
                jumpAbility = GetComponent<PlayerJumpAbility>();

            if (inputRouter == null)
                inputRouter = GetComponent<GameplayInputRouter>();
            if (inputRouter == null)
                inputRouter = gameObject.AddComponent<GameplayInputRouter>();

            if (heldLampObject != null && heldLampObject.GetComponent<FireLightSource>() == null)
            {
                FireLightSource heldFire = heldLampObject.AddComponent<FireLightSource>();
                heldFire.Configure(4.5f, 120f, transform);
                heldFire.SetGameplayActive(false);
            }

            if (GetComponent<PlayerNotificationUI>() == null)
                gameObject.AddComponent<PlayerNotificationUI>();
            if (GetComponent<PlayerHealth>() == null)
                gameObject.AddComponent<PlayerHealth>();
            if (GetComponent<EnemyHealthBarUI>() == null)
                gameObject.AddComponent<EnemyHealthBarUI>();
            if (GetComponent<PlayerStatusController>() == null)
                gameObject.AddComponent<PlayerStatusController>();
            if (GetComponent<PlayerDeathRespawn>() == null)
                gameObject.AddComponent<PlayerDeathRespawn>();
            if (GetComponent<PlayerItemUseController>() == null)
                gameObject.AddComponent<PlayerItemUseController>();

            RecalculateCapacity();
            CorrectSelectedSlot();
            UpdateEquippedItemVisuals();
        }

        private void Start()
        {
            RecalculateCapacity();
            CorrectSelectedSlot();
            RefreshLocalUI();
        }

        public override void OnEnable()
        {
            base.OnEnable();
            if (inputRouter != null)
                inputRouter.DeviceChanged += RefreshLocalUI;
        }

        public override void OnDisable()
        {
            if (inputRouter != null)
                inputRouter.DeviceChanged -= RefreshLocalUI;
            base.OnDisable();
        }

        private void Update()
        {
            if (!IsLocalPlayer)
                return;

            if (GetComponent<PlayerMapDisplay>()?.IsExpanded == true) return;

            // Inventory selection and dropping must not depend on the movement
            // lock. A jump/attack lock could otherwise leave Q and the slot
            // keys unusable even though the inventory itself is valid.
            HandleSelectionInput();

            bool dropPressed = inputRouter != null
                ? inputRouter.WasPressed(GameplayAction.DropSelected)
                : Input.GetKeyDown(dropSelectedItemKey);

            if (dropPressed)
            {
                if (!TryDropSelectedItem())
                {
                    Debug.LogWarning(
                        $"{gameObject.name} could not drop selected slot " +
                        $"{selectedSlotIndex + 1}. Tool={CurrentTool}, " +
                        $"PickupViewId={CurrentPickupViewId}, " +
                        $"IsJumping={(jumpAbility != null && jumpAbility.IsJumping)}."
                    );
                }
            }
        }

        public bool HasToolType(ToolType toolType)
        {
            if (toolType == ToolType.None)
                return false;

            EnsureArrays();

            for (int i = 0; i < MaximumSlots; i++)
            {
                if (items[i] == toolType)
                    return true;
            }

            return false;
        }

        public ToolType GetToolAtSlot(int slotIndex)
        {
            EnsureArrays();

            if (slotIndex < 0 || slotIndex >= MaximumSlots)
                return ToolType.None;

            return items[slotIndex];
        }

        public int GetPickupViewIdAtSlot(int slotIndex)
        {
            EnsureArrays();

            if (slotIndex < 0 || slotIndex >= MaximumSlots)
                return -1;

            return pickupViewIds[slotIndex];
        }

        public int FindSlotContainingPickup(int pickupViewId)
        {
            EnsureArrays();

            for (int i = 0; i < MaximumSlots; i++)
            {
                if (pickupViewIds[i] == pickupViewId)
                    return i;
            }

            return -1;
        }

        public int FindSlotContainingTool(ToolType toolType)
        {
            EnsureArrays();
            for (int i = 0; i < MaximumSlots; i++)
            {
                if (items[i] == toolType)
                    return i;
            }
            return -1;
        }

        public bool TrySelectSlot(int slotIndex)
        {
            if (!IsLocalPlayer) return false;
            RecalculateCapacity();

            if (slotIndex < 0 || slotIndex >= CurrentCapacity)
                return false;

            SetSelectedSlotLocally(slotIndex);

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_SetSelectedSlot),
                    RpcTarget.Others,
                    slotIndex
                );
            }

            return true;
        }

        public bool TryDropSelectedItem()
        {
            CorrectSelectedSlot();

            if (CurrentTool == ToolType.None)
                return false;

            if (jumpAbility != null && jumpAbility.IsJumping)
                return false;

            int slotIndex = selectedSlotIndex;
            int pickupViewId = GetPickupViewIdAtSlot(slotIndex);

            if (pickupViewId == 0 || pickupViewId == -1)
            {
                Debug.LogError(
                    $"{gameObject.name} has {CurrentTool} in slot {slotIndex + 1}, " +
                    "but the source pickup identity is missing. Drop and collect the item again."
                );
                return false;
            }

            ToolPickup pickup = ToolPickup.FindById(pickupViewId);

            if (pickup == null)
            {
                Debug.LogError($"Could not find ToolPickup with PhotonView {pickupViewId}.");
                return false;
            }

            Vector3 dropPosition =
                transform.position +
                GetDropDirection() * dropDistance +
                Vector3.up * dropHeightOffset;

            pickup.RequestDrop(
                this,
                slotIndex,
                dropPosition,
                dropperRepickDelay
            );

            return true;
        }

        // Compatibility with old calls. It drops the currently selected item.
        public void ClearTool()
        {
            TryDropSelectedItem();
        }

        internal bool CanEquipFromPickup(ToolType toolType, int pickupViewId)
        {
            if (toolType == ToolType.None || pickupViewId == 0)
                return false;

            if (toolType == ToolType.Backpack)
            {
                if (HasToolType(ToolType.Backpack))
                    return false;

                return FindFirstFreeSlot(MaximumSlots) >= 0;
            }

            return FindFirstFreeSlot(CurrentCapacity) >= 0;
        }

        /// <returns>The equipped slot index, or -1 if rejected.</returns>
        internal int MasterEquipFromPickup(ToolType toolType, int pickupViewId)
        {
            if (toolType == ToolType.None || pickupViewId == 0)
                return -1;

            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return -1;

            if (toolType == ToolType.Backpack && HasToolType(ToolType.Backpack))
                return -1;

            RecalculateCapacity();
            int prospectiveCapacity = toolType == ToolType.Backpack
                ? MaximumSlots
                : CurrentCapacity;
            int slotIndex = FindFirstFreeSlot(prospectiveCapacity);
            if (slotIndex < 0)
                return -1;

            SetSlotLocally(slotIndex, toolType, pickupViewId);

            if (PhotonNetwork.InRoom)
            {
                photonView.RPC(
                    nameof(RPC_SetSlot),
                    RpcTarget.OthersBuffered,
                    slotIndex,
                    (int)toolType,
                    pickupViewId
                );
            }

            return slotIndex;
        }

        internal bool MasterClearFromPickup(int slotIndex, int expectedPickupViewId)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;

            if (
                slotIndex < 0 ||
                slotIndex >= MaximumSlots ||
                pickupViewIds[slotIndex] != expectedPickupViewId ||
                items[slotIndex] == ToolType.None
            )
            {
                return false;
            }

            ToolType removedType = items[slotIndex];
            SetSlotLocally(slotIndex, ToolType.None, -1);

            if (PhotonNetwork.InRoom)
            {
                photonView.RPC(
                    nameof(RPC_SetSlot),
                    RpcTarget.OthersBuffered,
                    slotIndex,
                    (int)ToolType.None,
                    -1
                );
            }

            if (removedType == ToolType.Backpack && !suppressOverflowDrops)
                MasterDropOverflowItems();

            return true;
        }

        /// <summary>
        /// Drops exactly one randomly selected eligible carried item at death.
        /// Backpack and DungeonKey are protected so capacity and progression state
        /// cannot be invalidated by a death drop.
        /// </summary>
        public bool MasterDropOneRandomAt(Vector3 deathPosition, float repickDelay = 1.5f, Unoth.DemoGameplay.Enemies.EnemyAIController killer = null)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;

            EnsureArrays();
            var eligibleSlots = new System.Collections.Generic.List<int>();
            for (int i = 0; i < MaximumSlots; i++)
            {
                ToolType type = items[i];
                if (type == ToolType.None || type == ToolType.Backpack || type == ToolType.DungeonKey)
                    continue;
                int id = pickupViewIds[i];
                if (id == 0 || id == -1)
                    continue;
                ToolPickup pickup = ToolPickup.FindById(id);
                if (pickup == null || !pickup.IsTaken || pickup.IsConsumed)
                    continue;
                eligibleSlots.Add(i);
            }

            if (eligibleSlots.Count == 0)
                return false;

            int slotIndex = eligibleSlots[UnityEngine.Random.Range(0, eligibleSlots.Count)];
            int pickupId = pickupViewIds[slotIndex];
            ToolPickup selectedPickup = ToolPickup.FindById(pickupId);
            if (selectedPickup == null)
                return false;
            if(killer!=null&&selectedPickup.MasterSteal(this,slotIndex,killer.GetComponent<Unoth.DemoGameplay.Enemies.EnemyLootCarrier>()))return true;

            Vector3 direction = GetDropDirection();
            if (direction.sqrMagnitude < 0.001f)
                direction = transform.forward;
            Vector3 dropPosition = deathPosition + direction.normalized * 0.8f + Vector3.up * dropHeightOffset;
            RaycastHit[] groundHits = Physics.RaycastAll(
                deathPosition + direction.normalized * 0.8f + Vector3.up * 1.5f,
                Vector3.down, 4f, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            float nearestGround = float.MaxValue;
            for (int i = 0; i < groundHits.Length; i++)
            {
                Collider candidate = groundHits[i].collider;
                if (candidate == null || candidate.transform == transform || candidate.transform.IsChildOf(transform))
                    continue;
                if (groundHits[i].point.y > deathPosition.y + 0.35f)
                    continue;
                if (groundHits[i].distance < nearestGround)
                {
                    nearestGround = groundHits[i].distance;
                    dropPosition.y = groundHits[i].point.y + dropHeightOffset;
                }
            }
            selectedPickup.MasterForceDrop(this, slotIndex, dropPosition, repickDelay);
            RecalculateCapacity();
            CorrectSelectedSlot();
            RefreshLocalUI();
            return true;
        }

        public int MasterDropAllAt(Vector3 deathPosition, float repickDelay = 0.8f)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return 0;

            EnsureArrays();
            int[] snapshotIds = (int[])pickupViewIds.Clone();
            int dropped = 0;
            suppressOverflowDrops = true;

            try
            {
                for (int slotIndex = 0; slotIndex < MaximumSlots; slotIndex++)
                {
                    int pickupId = snapshotIds[slotIndex];
                    if (items[slotIndex] == ToolType.None || pickupId == 0 || pickupId == -1)
                        continue;

                    ToolPickup pickup = ToolPickup.FindById(pickupId);
                    if (pickup == null)
                        continue;

                    float angle = (360f / MaximumSlots) * slotIndex;
                    Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    Vector3 dropPosition = deathPosition +
                        direction * (0.65f + 0.12f * slotIndex) +
                        Vector3.up * dropHeightOffset;

                    pickup.MasterForceDrop(this, slotIndex, dropPosition, repickDelay);
                    dropped++;
                }
            }
            finally
            {
                suppressOverflowDrops = false;
                RecalculateCapacity();
                CorrectSelectedSlot();
                RefreshLocalUI();
            }

            return dropped;
        }

        public void MasterNotifyOwner(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            if (!PhotonNetwork.InRoom || photonView.ViewID == 0)
            {
                ShowNotificationLocally(message);
                return;
            }

            if (!PhotonNetwork.IsMasterClient)
                return;

            photonView.RPC(nameof(RPC_ShowNotification), photonView.Owner, message);
        }

        [PunRPC]
        private void RPC_ShowNotification(string message)
        {
            if (IsLocalPlayer)
                ShowNotificationLocally(message);
        }

        [PunRPC]
        private void RPC_SetSlot(int slotIndex, int toolValue, int pickupViewId)
        {
            SetSlotLocally(slotIndex, (ToolType)toolValue, pickupViewId);
        }

        [PunRPC]
        private void RPC_SetSelectedSlot(int slotIndex, PhotonMessageInfo info)
        {
            if (info.Sender != photonView.Owner) return;
            RecalculateCapacity();

            if (slotIndex < 0 || slotIndex >= CurrentCapacity)
                return;

            SetSelectedSlotLocally(slotIndex);
        }

        private void HandleSelectionInput()
        {
            for (int slotIndex = 0; slotIndex < MaximumSlots; slotIndex++)
            {
                KeyCode fallbackKey = slotIndex == 0
                    ? selectSlot1Key
                    : slotIndex == 1
                        ? selectSlot2Key
                        : slotIndex == 2
                            ? selectSlot3Key
                            : (KeyCode)((int)KeyCode.Alpha1 + slotIndex);
                bool pressed = inputRouter != null
                    ? inputRouter.WasNumberSlotPressed(slotIndex)
                    : Input.GetKeyDown(fallbackKey);

                if (pressed)
                    TrySelectSlot(slotIndex);
            }

            if (!allowMouseWheelSelection || CurrentCapacity <= 1)
                return;

            int direction = inputRouter != null
                ? inputRouter.ReadSlotCycleDirection(true)
                : (Input.mouseScrollDelta.y > 0.01f ? -1 :
                    Input.mouseScrollDelta.y < -0.01f ? 1 : 0);

            if (direction == 0)
                return;
            int nextSlot = selectedSlotIndex;

            for (int attempt = 0; attempt < CurrentCapacity; attempt++)
            {
                nextSlot = (nextSlot + direction + CurrentCapacity) % CurrentCapacity;

                if (GetToolAtSlot(nextSlot) != ToolType.None)
                    break;
            }

            TrySelectSlot(nextSlot);
        }

        private int FindFirstFreeSlot(int capacity)
        {
            RecalculateCapacity();

            int safeCapacity = Mathf.Clamp(capacity, 1, MaximumSlots);
            for (int i = 0; i < safeCapacity; i++)
            {
                if (items[i] == ToolType.None)
                    return i;
            }

            return -1;
        }

        private void RecalculateCapacity()
        {
            CurrentCapacity = HasToolType(ToolType.Backpack)
                ? MaximumSlots
                : BaseCapacity;
        }

        private void MasterDropOverflowItems()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            RecalculateCapacity();
            Vector3 forward = GetDropDirection();
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            int overflowIndex = 0;

            for (int slotIndex = MaximumSlots - 1;
                 slotIndex >= CurrentCapacity;
                 slotIndex--)
            {
                int pickupId = GetPickupViewIdAtSlot(slotIndex);
                if (items[slotIndex] == ToolType.None || pickupId == 0)
                    continue;

                ToolPickup pickup = ToolPickup.FindById(pickupId);
                if (pickup == null)
                    continue;

                float sideSign = overflowIndex % 2 == 0 ? 1f : -1f;
                float sideDistance = 0.45f * (1 + overflowIndex / 2);
                Vector3 dropPosition =
                    transform.position + forward * dropDistance +
                    side * sideSign * sideDistance +
                    Vector3.up * dropHeightOffset;

                pickup.MasterForceDrop(
                    this,
                    slotIndex,
                    dropPosition,
                    dropperRepickDelay
                );
                overflowIndex++;
            }
        }

        private void SetSlotLocally(int slotIndex, ToolType toolType, int pickupViewId)
        {
            EnsureArrays();

            if (slotIndex < 0 || slotIndex >= MaximumSlots)
                return;

            ToolType previousType = items[slotIndex];
            int previousPickupId = pickupViewIds[slotIndex];
            int previousSelectedPickup = CurrentPickupViewId;
            items[slotIndex] = toolType;
            pickupViewIds[slotIndex] = toolType == ToolType.None ? -1 : pickupViewId;

            InventoryItemInfo acquired = InventoryItemCatalog.Get(toolType);
            bool newlyAcquired = toolType != ToolType.None &&
                (previousType != toolType || previousPickupId != pickupViewId);
            bool actionablePickup = acquired != null &&
                (acquired.ActionKind == InventoryActionKind.Direct ||
                 acquired.ActionKind == InventoryActionKind.Consumable ||
                 (acquired.ActionKind == InventoryActionKind.Contextual && acquired.GameplayAction != GameplayAction.Interact));
            // A collected usable item becomes the selected item on every replica.
            // Otherwise dropping Lamp selects a neighbour, and recollecting it
            // leaves R disabled until an unrelated selection/inventory operation.
            if (toolType != ToolType.None && (CurrentTool == ToolType.None || (newlyAcquired && actionablePickup)))
                selectedSlotIndex = slotIndex;

            CorrectSelectedSlot();
            if (previousSelectedPickup != CurrentPickupViewId)
                GetComponent<PlayerActionPresentation>()?.OnEquipmentIdentityChanged();
            UpdateEquippedItemVisuals();
            RefreshLocalUI();
            InventoryChanged?.Invoke();
            ToolChanged?.Invoke(CurrentTool);

            if (
                IsLocalPlayer &&
                toolType != ToolType.None &&
                (previousType != toolType || previousPickupId != pickupViewId)
            )
            {
                ShowNotificationLocally(
                    InventoryItemCatalog.GetDisplayName(toolType) + " obtained"
                );
            }

            Debug.Log(
                $"{gameObject.name} inventory slot {slotIndex + 1}: {toolType}, pickup: {pickupViewIds[slotIndex]}"
            );
        }

        private void SetSelectedSlotLocally(int slotIndex)
        {
            int previousPickup = CurrentPickupViewId;
            selectedSlotIndex = Mathf.Clamp(slotIndex, 0, Mathf.Max(0, CurrentCapacity - 1));
            if (previousPickup != CurrentPickupViewId)
                GetComponent<PlayerActionPresentation>()?.OnEquipmentIdentityChanged();
            UpdateEquippedItemVisuals();
            RefreshLocalUI();
            InventoryChanged?.Invoke();
            ToolChanged?.Invoke(CurrentTool);
        }

        private void CorrectSelectedSlot()
        {
            RecalculateCapacity();
            selectedSlotIndex = Mathf.Clamp(selectedSlotIndex, 0, CurrentCapacity - 1);

            if (GetToolAtSlot(selectedSlotIndex) != ToolType.None)
                return;

            for (int i = 0; i < CurrentCapacity; i++)
            {
                if (GetToolAtSlot(i) != ToolType.None)
                {
                    selectedSlotIndex = i;
                    return;
                }
            }

            selectedSlotIndex = 0;
        }

        private Vector3 GetDropDirection()
        {
            if (movementController != null)
            {
                Vector3 currentDirection = movementController.CurrentMoveDirection;
                currentDirection.y = 0f;

                if (currentDirection.sqrMagnitude > 0.001f)
                    return currentDirection.normalized;

                Vector3 facingDirection = movementController.LastFacingWorldDirection;
                facingDirection.y = 0f;

                if (facingDirection.sqrMagnitude > 0.001f)
                    return facingDirection.normalized;
            }

            return Vector3.back;
        }

        private void RefreshLocalUI()
        {
            if (toolUI == null || !IsLocalPlayer)
                return;

            toolUI.BindOwner(this);
            toolUI.SetInventory(items, CurrentCapacity, selectedSlotIndex);
        }

        private void ShowNotificationLocally(string message)
        {
            PlayerNotificationUI notificationUI =
                GetComponent<PlayerNotificationUI>();
            if (notificationUI != null)
                notificationUI.Show(message);
        }

        private void UpdateEquippedItemVisuals()
        {
            GetComponent<PlayerActionPresentation>()?.OnSelectedItemChanged(CurrentTool);
            // Glove's dedicated held action depends on possession, not selection.
            if (!HasToolType(ToolType.Glove))
                movementController?.ReleaseGrip();
            SetObjectActive(heldLampObject, HasToolType(ToolType.Lamp));
            if (heldLampObject != null)
            {
                FireLightSource heldFire = heldLampObject.GetComponent<FireLightSource>();
                if (heldFire != null)
                    heldFire.SetGameplayActive(HasToolType(ToolType.Lamp));
            }
            SetObjectActive(heldJumpObject, HasToolType(ToolType.Jump));
            SetObjectActive(heldGloveObject, CurrentTool == ToolType.Glove);
            SetObjectActive(heldRadarObject, HasToolType(ToolType.Radar));

            // SwordWorldVisual is no longer the sword presentation. The character's
            // sword locomotion / attack clips contain the sword themselves. Keep the
            // legacy reference supported but never display it. It can safely be left null.
            SetObjectActive(heldSwordObject, false);

            SetObjectActive(heldBowObject, false); // Bow is part of the authored character frames.

            // This method already runs whenever inventory/selected slot changes, including
            // replicated selection changes, so the Animator follows the same equipment
            // state that previously drove SwordWorldVisual.
            if (playerAnimator != null)
            {
                playerAnimator.SetBool(
                    swordEquippedParameterHash,
                    HasToolType(ToolType.Sword) && CurrentTool != ToolType.Bow
                );
            }
        }

        private void EnsureArrays()
        {
            if (items == null || items.Length != MaximumSlots)
            {
                ToolType[] replacement = new ToolType[MaximumSlots];

                if (items != null)
                    Array.Copy(items, replacement, Mathf.Min(items.Length, replacement.Length));

                items = replacement;
            }

            if (pickupViewIds == null || pickupViewIds.Length != MaximumSlots)
            {
                int[] replacement = new int[MaximumSlots];
                for (int i = 0; i < replacement.Length; i++)
                    replacement[i] = -1;

                if (pickupViewIds != null)
                    Array.Copy(pickupViewIds, replacement, Mathf.Min(pickupViewIds.Length, replacement.Length));

                pickupViewIds = replacement;
            }

            for (int i = 0; i < MaximumSlots; i++)
            {
                if (items[i] == ToolType.None)
                    pickupViewIds[i] = -1;
            }
        }

        private static void SetObjectActive(GameObject targetObject, bool active)
        {
            if (targetObject != null && targetObject.activeSelf != active)
                targetObject.SetActive(active);
        }
    }
}
