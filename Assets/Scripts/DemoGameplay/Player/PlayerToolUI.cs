using System;
using UnityEngine;
using UnityEngine.UI;
using Unoth.DemoGameplay.Core;

namespace Unoth.DemoGameplay.Player
{
    /// <summary>
    /// Local HUD renderer for the unified item inventory.
    /// This component intentionally does not inherit from MonoBehaviourPun:
    /// it is usually placed on a UI child that has no PhotonView. The owning
    /// PlayerToolHolder already prevents remote players from updating this HUD.
    /// </summary>
    public class PlayerToolUI : MonoBehaviour
    {
        [Serializable]
        private struct ToolIconEntry
        {
            public ToolType toolType;
            public Sprite icon;
        }

        [Serializable]
        private class SlotBinding
        {
            [Tooltip("The individual slot object: Item1 through Item5. Do not assign the complete ItemsEquipped panel here.")]
            public GameObject slotRoot;

            [Tooltip("Assign when the slot icon uses SpriteRenderer.")]
            public SpriteRenderer spriteRenderer;

            [Tooltip("Assign instead when the slot icon uses a Unity UI Image.")]
            public Image image;

            [Tooltip("Optional highlight, border or arrow for the selected slot.")]
            public GameObject selectedIndicator;

            [Tooltip("Optional action label above the icon. Created automatically when empty.")]
            public Text actionPrompt;
            [NonSerialized] public RectTransform keycap;
            [NonSerialized] public GameObject spacebar;
            [NonSerialized] public GameplayAction action;
            [NonSerialized] public bool promptEligible;
            [NonSerialized] public ToolType contextualItem;
            [NonSerialized] public Image bowCharge;

            public bool HasVisual => spriteRenderer != null || image != null;
        }

        [Header("Inventory Slots - Item1 through Item5")]
        [SerializeField] private SlotBinding[] slots =
            new SlotBinding[PlayerToolHolder.MaximumSlots];

        [Tooltip("Automatically finds or creates children named Item1 through Item5.")]
        [SerializeField] private bool autoBindSlotsByName = true;

        [Header("Item Icons")]
        [SerializeField] private ToolIconEntry[] toolIcons;

        private bool warnedAboutMissingSlots;
        private GameplayInputRouter inputRouter;
        private PlayerInteractor interactor;
        private readonly SlotBinding worldPrompt = new SlotBinding();
        private Component worldTarget;
        private Collider[] worldTargetColliders;
        [SerializeField] private PlayerToolHolder owner;

        public void BindOwner(PlayerToolHolder player)
        {
            if (player == null) return;
            owner = player;
            GameplayInputRouter router = player.GetComponent<GameplayInputRouter>();
            if (router != inputRouter)
            {
                if (inputRouter != null) inputRouter.DeviceChanged -= RefreshDisplayedInventory;
                inputRouter = router;
                if (inputRouter != null) inputRouter.DeviceChanged += RefreshDisplayedInventory;
            }
            interactor = player.GetComponent<PlayerInteractor>();
        }
        private RectTransform promptOverlay;
        private Canvas promptCanvas;
        private ToolType[] displayedItems;
        private int displayedCapacity = PlayerToolHolder.BaseCapacity;
        private int displayedSelectedSlot;
        private RectTransform inventoryContainer;
        private RectTransform inventoryBoard;
        private RectTransform[] boardBackgrounds;
        private float[] baseBackgroundWidths;
        private float slotSpacing = 69f;
        private float slotCenterX;
        private float slotCenterY;
        private readonly Vector3[] slotWorldCorners = new Vector3[4];
        [Header("Keycap presentation (pixels at 1080p)")]
        [SerializeField] private float keycapHeight = 22f;
        [SerializeField] private float keycapGap = 6f;

        private void Awake()
        {
            BindOwner(owner != null ? owner : GetComponentInParent<PlayerToolHolder>());
            EnsureSlotArray();

            if (autoBindSlotsByName)
                AutoBindMissingSlots(false);

            CreateMissingRuntimeSlots();
            AutoBindMissingSlots(false);
            BindOwner(owner != null ? owner : GetComponentInParent<PlayerToolHolder>());
            CacheInventoryLayout();
            EnsurePromptOverlay();
            MoveLegacyPromptsToOverlay();
            for (int i = 0; i < slots.Length; i++) CreateKeycap(slots[i], i);
            CreateKeycap(worldPrompt, PlayerToolHolder.MaximumSlots);
            if (worldPrompt.keycap != null) worldPrompt.keycap.name = "WorldActionPrompt";
        }

        private void OnDestroy()
        {
            if (inputRouter != null)
                inputRouter.DeviceChanged -= RefreshDisplayedInventory;
        }

        private void LateUpdate()
        {
            if (owner == null || inputRouter == null || interactor == null)
                BindOwner(owner != null ? owner : GetComponentInParent<PlayerToolHolder>());
            if (promptOverlay == null)
                return;

            Camera uiCamera = promptCanvas != null &&
                promptCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? promptCanvas.worldCamera
                    : null;

            // Screen-space camera canvases may inherit non-unit scale from the
            // player. Measure their actual projection, not just localScale or
            // CanvasScaler.scaleFactor. Typography is authored at normal size.
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(uiCamera, promptOverlay.TransformPoint(Vector3.zero));
            float pixelsPerUnit = Vector2.Distance(origin,
                RectTransformUtility.WorldToScreenPoint(uiCamera, promptOverlay.TransformPoint(Vector3.up)));
            if (pixelsPerUnit < 0.0001f) return;
            float screenScale = Mathf.Clamp(Screen.height / 1080f, 0.65f, 1.5f);

            // One measurement for the entire row, not per-icon scaling.
            float height = keycapHeight * screenScale;
            UpdateWorldPrompt(uiCamera, pixelsPerUnit, height);
            float baseline = float.NegativeInfinity;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i]?.slotRoot == null || !slots[i].slotRoot.activeInHierarchy) continue;
                RectTransform rect = slots[i].slotRoot.transform as RectTransform;
                if (rect == null) continue;
                rect.GetWorldCorners(slotWorldCorners);
                Vector2 left = RectTransformUtility.WorldToScreenPoint(uiCamera, slotWorldCorners[1]);
                Vector2 right = RectTransformUtility.WorldToScreenPoint(uiCamera, slotWorldCorners[2]);
                height = Mathf.Min(height, Vector2.Distance(left, right) * 0.42f);
                baseline = Mathf.Max(baseline, (left.y + right.y) * 0.5f);
            }

            for (int i = 0; i < slots.Length; i++)
            {
                SlotBinding slot = slots[i];
                if (slot == null || slot.slotRoot == null || slot.keycap == null)
                {
                    continue;
                }
                // Inventory explains the binding, not nearby target availability.
                bool show = slot.promptEligible && slot.slotRoot.activeInHierarchy;
                slot.keycap.gameObject.SetActive(show);
                if (!show) continue;
                bool ready = inputRouter == null || inputRouter.IsPromptAvailable(slot.action);
                if (slot.action == GameplayAction.Bow && slot.bowCharge == null)
                {
                    var bar = new GameObject("BowCharge", typeof(RectTransform), typeof(Image));
                    bar.transform.SetParent(slot.keycap, false);
                    slot.bowCharge = bar.GetComponent<Image>();
                    slot.bowCharge.raycastTarget = false;
                    slot.bowCharge.color = new Color(.4f,.9f,1f,1f);
                    RectTransform rect = slot.bowCharge.rectTransform;
                    rect.anchorMin = new Vector2(0,0); rect.anchorMax = new Vector2(0,0);
                    rect.pivot = new Vector2(0,1); rect.anchoredPosition = new Vector2(0,-3);
                }
                if (slot.bowCharge != null)
                {
                    var bow = owner != null ? owner.GetComponent<Unoth.DemoGameplay.Combat.PlayerBowCombat>() : null;
                    bool charging = slot.action == GameplayAction.Bow && bow != null && bow.IsCharging;
                    slot.bowCharge.gameObject.SetActive(charging);
                    if (charging) slot.bowCharge.rectTransform.sizeDelta = new Vector2(slot.keycap.rect.width * bow.Charge, 3);
                }
                slot.actionPrompt.color = ready ? Color.white : new Color(.6f, .6f, .6f, 1f);
                slot.spacebar.GetComponent<Image>().color = ready ? new Color(.9f, .9f, .85f) : new Color(.6f, .6f, .6f);
                RectTransform promptRect = slot.keycap;
                RectTransform slotRect = slot.slotRoot.transform as RectTransform;
                if (slotRect == null)
                    continue;
                slotRect.GetWorldCorners(slotWorldCorners);
                Vector3 topCenter = (slotWorldCorners[1] + slotWorldCorners[2]) * 0.5f;
                Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(uiCamera, topCenter);
                // Keep the keycap narrower than its slot even on unusual HUD scales.
                float scale = height / (22f * pixelsPerUnit);
                promptRect.localScale = Vector3.one * scale;
                screenPoint.y = baseline + keycapGap * screenScale + height * 0.5f;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    promptOverlay,
                    screenPoint,
                    uiCamera,
                    out Vector2 localPoint))
                {
                    promptRect.anchoredPosition = localPoint;
                }
            }
        }

        private void OnValidate()
        {
            EnsureSlotArray();

            if (autoBindSlotsByName)
                AutoBindMissingSlots(false);

            if (Application.isPlaying)
                CreateMissingRuntimeSlots();
        }

        [ContextMenu("Auto Bind Item1 through Item5")]
        private void AutoBindSlotsFromContextMenu()
        {
            EnsureSlotArray();
            AutoBindMissingSlots(true);
        }

        public void SetInventory(
            ToolType[] items,
            int capacity,
            int selectedSlotIndex
        )
        {
            EnsureSlotArray();

            if (autoBindSlotsByName)
                AutoBindMissingSlots(false);

            int safeCapacity = Mathf.Clamp(
                capacity,
                1,
                PlayerToolHolder.MaximumSlots
            );
            displayedItems = items != null ? (ToolType[])items.Clone() : null;
            displayedCapacity = safeCapacity;
            displayedSelectedSlot = selectedSlotIndex;
            ApplyInventoryLayout(safeCapacity);

            bool foundAtLeastOneVisual = false;

            for (int slotIndex = 0;
                 slotIndex < PlayerToolHolder.MaximumSlots;
                 slotIndex++)
            {
                SlotBinding slot = slots[slotIndex];
                if (slot == null)
                    continue;

                bool slotAvailable = slotIndex < safeCapacity;

                if (
                    slot.slotRoot != null &&
                    slot.slotRoot.activeSelf != slotAvailable
                )
                {
                    slot.slotRoot.SetActive(slotAvailable);
                }

                ToolType item =
                    slotAvailable &&
                    items != null &&
                    slotIndex < items.Length
                        ? items[slotIndex]
                        : ToolType.None;

                Sprite icon = FindIcon(item);

                if (slot.spriteRenderer != null)
                {
                    foundAtLeastOneVisual = true;
                    slot.spriteRenderer.sprite = icon;
                    slot.spriteRenderer.enabled =
                        slotAvailable && icon != null;
                }

                if (slot.image != null)
                {
                    foundAtLeastOneVisual = true;
                    slot.image.sprite = icon;
                    slot.image.enabled =
                        slotAvailable && icon != null;
                }

                if (slot.selectedIndicator != null)
                {
                    slot.selectedIndicator.SetActive(
                        slotAvailable &&
                        slotIndex == selectedSlotIndex
                    );
                }

                UpdateActionPrompt(
                    slot,
                    item,
                    slotAvailable,
                    slotIndex == selectedSlotIndex
                );
            }

            if (!foundAtLeastOneVisual && !warnedAboutMissingSlots)
            {
                warnedAboutMissingSlots = true;
                Debug.LogError(
                    $"PlayerToolUI on {gameObject.name} has no Item1-Item5 visual references. " +
                    "Open its component menu and run Auto Bind, or assign the slots manually."
                );
            }
        }

        private void RefreshDisplayedInventory()
        {
            SetInventory(displayedItems, displayedCapacity, displayedSelectedSlot);
        }

        private void CacheInventoryLayout()
        {
            RectTransform first = slots[0].slotRoot != null
                ? slots[0].slotRoot.transform as RectTransform
                : null;
            if (first == null)
                return;

            inventoryContainer = first.parent as RectTransform;
            inventoryBoard = inventoryContainer != null
                ? inventoryContainer.parent as RectTransform
                : null;

            int measured = 0;
            float totalX = 0f;
            float totalY = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                RectTransform rect = slots[i].slotRoot != null
                    ? slots[i].slotRoot.transform as RectTransform
                    : null;
                if (rect == null)
                    continue;
                if (i < PlayerToolHolder.BaseCapacity)
                {
                    totalX += rect.anchoredPosition.x;
                    totalY += rect.anchoredPosition.y;
                    measured++;
                }
                if (i > 0 && slots[i - 1].slotRoot != null)
                {
                    RectTransform previous = slots[i - 1].slotRoot.transform as RectTransform;
                    float measuredSpacing = Mathf.Abs(
                        rect.anchoredPosition.x - previous.anchoredPosition.x
                    );
                    if (measuredSpacing > 1f)
                        slotSpacing = measuredSpacing;
                }
            }
            if (measured > 0)
            {
                slotCenterX = totalX / measured;
                slotCenterY = totalY / measured;
            }

            if (inventoryBoard == null)
                return;
            Image[] images = inventoryBoard.GetComponentsInChildren<Image>(true);
            System.Collections.Generic.List<RectTransform> backgrounds =
                new System.Collections.Generic.List<RectTransform>();
            for (int i = 0; i < images.Length; i++)
            {
                if (images[i].transform.parent == inventoryBoard &&
                    images[i].rectTransform.sizeDelta.x > 150f)
                {
                    backgrounds.Add(images[i].rectTransform);
                }
            }
            boardBackgrounds = backgrounds.ToArray();
            baseBackgroundWidths = new float[boardBackgrounds.Length];
            for (int i = 0; i < boardBackgrounds.Length; i++)
                baseBackgroundWidths[i] = boardBackgrounds[i].sizeDelta.x;
        }

        private void ApplyInventoryLayout(int capacity)
        {
            if (inventoryContainer == null)
                CacheInventoryLayout();
            float half = (PlayerToolHolder.BaseCapacity - 1) * 0.5f;
            for (int i = 0; i < slots.Length; i++)
            {
                RectTransform rect = slots[i].slotRoot != null
                    ? slots[i].slotRoot.transform as RectTransform
                    : null;
                if (rect == null)
                    continue;
                rect.anchoredPosition = new Vector2(
                    slotCenterX + (i - half) * slotSpacing,
                    slotCenterY
                );
            }

            float expansion = Mathf.Max(0, capacity - PlayerToolHolder.BaseCapacity) *
                slotSpacing;
            for (int i = 0; boardBackgrounds != null && i < boardBackgrounds.Length; i++)
            {
                RectTransform background = boardBackgrounds[i];
                Vector2 size = background.sizeDelta;
                size.x = baseBackgroundWidths[i] + expansion;
                background.sizeDelta = size;
                Vector2 position = background.anchoredPosition;
                position.x = slotCenterX + expansion * 0.5f;
                background.anchoredPosition = position;
            }
        }

        // Compatibility with older scripts that update only the first slot.
        public void SetUtilityTool(ToolType toolType)
        {
            ToolType[] compatibilityItems =
                new ToolType[PlayerToolHolder.MaximumSlots];

            compatibilityItems[0] = toolType;
            SetInventory(compatibilityItems, PlayerToolHolder.BaseCapacity, 0);
        }

        private Sprite FindIcon(ToolType toolType)
        {
            if (toolType == ToolType.None)
                return null;

            for (int i = 0; toolIcons != null && i < toolIcons.Length; i++)
            {
                if (toolIcons[i].toolType == toolType && toolIcons[i].icon != null)
                    return toolIcons[i].icon;
            }

            InventoryItemInfo info = InventoryItemCatalog.Get(toolType);
            if (info != null && !string.IsNullOrEmpty(info.IconResourcePath))
            {
                Sprite catalogIcon = Resources.Load<Sprite>(info.IconResourcePath);
                if (catalogIcon != null)
                    return catalogIcon;
            }

            Debug.LogWarning(
                $"PlayerToolUI: no icon configured for {toolType} on {gameObject.name}."
            );

            return null;
        }

        private void EnsureSlotArray()
        {
            if (
                slots != null &&
                slots.Length == PlayerToolHolder.MaximumSlots
            )
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null)
                        slots[i] = new SlotBinding();
                }

                return;
            }

            SlotBinding[] replacement =
                new SlotBinding[PlayerToolHolder.MaximumSlots];

            for (int i = 0; i < replacement.Length; i++)
            {
                replacement[i] =
                    slots != null &&
                    i < slots.Length &&
                    slots[i] != null
                        ? slots[i]
                        : new SlotBinding();
            }

            slots = replacement;
        }

        private void AutoBindMissingSlots(bool logResults)
        {
            Transform playerRoot = owner != null ? owner.transform : transform;

            for (int i = 0; i < PlayerToolHolder.MaximumSlots; i++)
            {
                SlotBinding slot = slots[i];
                string slotName = $"Item{i + 1}";

                if (slot.slotRoot == null)
                {
                    Transform slotTransform =
                        FindDescendantByExactName(playerRoot, slotName);

                    if (slotTransform != null)
                        slot.slotRoot = slotTransform.gameObject;
                }

                if (slot.slotRoot != null)
                {
                    if (slot.spriteRenderer == null && slot.image == null)
                    {
                        slot.spriteRenderer =
                            slot.slotRoot.GetComponent<SpriteRenderer>();

                        if (slot.spriteRenderer == null)
                        {
                            slot.image =
                                slot.slotRoot.GetComponent<Image>();
                        }

                        if (
                            slot.spriteRenderer == null &&
                            slot.image == null
                        )
                        {
                            slot.spriteRenderer =
                                slot.slotRoot.GetComponentInChildren<SpriteRenderer>(true);

                            if (slot.spriteRenderer == null)
                            {
                                slot.image =
                                    slot.slotRoot.GetComponentInChildren<Image>(true);
                            }
                        }
                    }
                }

                if (slot.selectedIndicator == null)
                {
                    Transform indicator =
                        FindDescendantByExactName(
                            playerRoot,
                            $"Selected{i + 1}"
                        );

                    if (indicator != null)
                        slot.selectedIndicator = indicator.gameObject;
                }

                if (logResults)
                {
                    if (slot.slotRoot == null)
                    {
                        Debug.LogWarning(
                            $"PlayerToolUI could not find {slotName} under {playerRoot.name}."
                        );
                    }
                    else if (!slot.HasVisual)
                    {
                        Debug.LogWarning(
                            $"{slot.slotRoot.name} was found, but it has no SpriteRenderer or UI Image."
                        );
                    }
                    else
                    {
                        Debug.Log(
                            $"PlayerToolUI bound slot {i + 1} to {slot.slotRoot.name}."
                        );
                    }
                }
            }
        }

        private void CreateMissingRuntimeSlots()
        {
            EnsureSlotArray();

            for (int slotIndex = 0;
                 slotIndex < PlayerToolHolder.MaximumSlots;
                 slotIndex++)
            {
                if (slots[slotIndex].slotRoot != null)
                    continue;

                int templateIndex = FindLastBoundSlotBefore(slotIndex);
                if (templateIndex < 0)
                    continue;

                GameObject template = slots[templateIndex].slotRoot;
                GameObject clone = Instantiate(template, template.transform.parent);
                clone.name = $"Item{slotIndex + 1}";
                clone.transform.localPosition =
                    template.transform.localPosition +
                    GetSlotStep(templateIndex) * (slotIndex - templateIndex);

                SlotBinding binding = slots[slotIndex];
                binding.slotRoot = clone;
                binding.spriteRenderer = clone.GetComponent<SpriteRenderer>();
                binding.image = clone.GetComponent<Image>();
                if (binding.spriteRenderer == null && binding.image == null)
                {
                    binding.spriteRenderer = clone.GetComponentInChildren<SpriteRenderer>(true);
                    if (binding.spriteRenderer == null)
                        binding.image = clone.GetComponentInChildren<Image>(true);
                }
                binding.selectedIndicator = null;
                binding.actionPrompt = null;
            }
        }

        private int FindLastBoundSlotBefore(int slotIndex)
        {
            for (int index = slotIndex - 1; index >= 0; index--)
            {
                if (slots[index] != null && slots[index].slotRoot != null)
                    return index;
            }
            return -1;
        }

        private Vector3 GetSlotStep(int templateIndex)
        {
            if (
                templateIndex > 0 &&
                slots[templateIndex - 1] != null &&
                slots[templateIndex - 1].slotRoot != null
            )
            {
                Vector3 step =
                    slots[templateIndex].slotRoot.transform.localPosition -
                    slots[templateIndex - 1].slotRoot.transform.localPosition;
                if (step.sqrMagnitude > 0.0001f)
                    return step;
            }

            return new Vector3(48f, 0f, 0f);
        }

        private void UpdateActionPrompt(
            SlotBinding slot,
            ToolType item,
            bool slotAvailable,
            bool selected
        )
        {
            if (slot == null || slot.slotRoot == null)
                return;

            InventoryItemInfo info = InventoryItemCatalog.Get(item);
            bool shouldShow =
                slotAvailable &&
                info != null &&
                info.GameplayAction != GameplayAction.None &&
                (info.ActionKind == InventoryActionKind.Direct ||
                 (info.ActionKind == InventoryActionKind.Contextual &&
                  (item == ToolType.Lamp || item == ToolType.Glove)) ||
                 info.ActionKind == InventoryActionKind.Consumable);
            slot.contextualItem = info != null && info.ActionKind == InventoryActionKind.Contextual ? item : ToolType.None;
            slot.action = info != null ? info.GameplayAction : GameplayAction.None;
            slot.promptEligible = shouldShow;

            if (slot.actionPrompt == null)
                return;

            if (slot.keycap == null) return;
            slot.keycap.gameObject.SetActive(shouldShow);
            if (!shouldShow)
                return;

            if (inputRouter == null)
                BindOwner(owner != null ? owner : GetComponentInParent<PlayerToolHolder>());

            slot.actionPrompt.text = inputRouter != null
                ? inputRouter.GetPrompt(info.GameplayAction)
                : string.Empty;
            bool space = inputRouter != null && inputRouter.UsesSpacebar(info.GameplayAction);
            slot.actionPrompt.gameObject.SetActive(!space);
            slot.spacebar.SetActive(space);
            slot.keycap.sizeDelta = new Vector2(space ? 36f : Mathf.Max(26f, slot.actionPrompt.text.Length * 9f + 10f), 22f);
            slot.actionPrompt.rectTransform.sizeDelta = slot.keycap.sizeDelta;
        }

        private void UpdateWorldPrompt(Camera uiCamera, float pixelsPerUnit, float height)
        {
            if (worldPrompt.keycap == null) return;
            Component target = null; GameplayAction action = GameplayAction.None;
            bool available = owner != null && interactor != null && inputRouter != null &&
                interactor.TryGetWorldPrompt(out target, out action);
            if (!available) { worldPrompt.keycap.gameObject.SetActive(false); worldTarget = null; return; }
            var movement = owner.GetComponent<Behaviors.PlayerActionsBehaviour>();
            Camera camera = movement != null && movement.camera != null ? movement.camera : Camera.main;
            if (camera == null || target == null) { worldPrompt.keycap.gameObject.SetActive(false); return; }
            if (target != worldTarget)
            { worldTarget = target; worldTargetColliders = target.GetComponentsInChildren<Collider>(); }
            Bounds bounds = new Bounds(target.transform.position, Vector3.zero);
            bool found = false;
            foreach (var collider in worldTargetColliders)
            {
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                if (!found) { bounds = collider.bounds; found = true; } else bounds.Encapsulate(collider.bounds);
            }
            Vector3 screen = camera.WorldToScreenPoint(new Vector3(bounds.center.x, bounds.max.y + .18f, bounds.center.z));
            bool visible = screen.z > 0 && screen.x >= 0 && screen.x <= Screen.width && screen.y >= 0 && screen.y <= Screen.height;
            worldPrompt.keycap.gameObject.SetActive(visible);
            if (!visible) return;
            worldPrompt.actionPrompt.text = inputRouter.GetPrompt(action);
            bool space = inputRouter.UsesSpacebar(action);
            worldPrompt.actionPrompt.gameObject.SetActive(!space); worldPrompt.spacebar.SetActive(space);
            worldPrompt.keycap.sizeDelta = new Vector2(space ? 36f : Mathf.Max(26f, worldPrompt.actionPrompt.text.Length * 9f + 10f), 22f);
            worldPrompt.actionPrompt.rectTransform.sizeDelta = worldPrompt.keycap.sizeDelta;
            worldPrompt.keycap.localScale = Vector3.one * (height / (22f * pixelsPerUnit));
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(promptOverlay, screen, uiCamera, out Vector2 local))
                worldPrompt.keycap.anchoredPosition = local;
        }

        private void EnsurePromptOverlay()
        {
            if (promptOverlay != null)
                return;

            promptCanvas = GetComponentInParent<Canvas>(true);
            if (promptCanvas == null)
                promptCanvas = (owner != null ? owner.transform : transform).GetComponentInChildren<Canvas>(true);
            if (promptCanvas == null)
                return;

            Transform existing = promptCanvas.transform.Find("InventoryActionPrompts");
            if (existing != null)
            {
                promptOverlay = existing as RectTransform;
                return;
            }

            GameObject overlayObject = new GameObject(
                "InventoryActionPrompts",
                typeof(RectTransform)
            );
            overlayObject.transform.SetParent(promptCanvas.transform, false);
            promptOverlay = overlayObject.GetComponent<RectTransform>();
            promptOverlay.anchorMin = Vector2.zero;
            promptOverlay.anchorMax = Vector2.one;
            promptOverlay.offsetMin = Vector2.zero;
            promptOverlay.offsetMax = Vector2.zero;
            promptOverlay.localScale = Vector3.one;
            promptOverlay.SetAsLastSibling();
        }

        private void MoveLegacyPromptsToOverlay()
        {
            if (promptOverlay == null)
                return;

            for (int i = 0; i < slots.Length; i++)
            {
                SlotBinding slot = slots[i];
                if (slot == null || slot.actionPrompt == null)
                    continue;

                slot.actionPrompt.gameObject.SetActive(false);
                Destroy(slot.actionPrompt.gameObject);
                slot.actionPrompt = null;
            }
        }

        private void CreateKeycap(SlotBinding slot, int index)
        {
            if (promptOverlay == null || slot.keycap != null) return;
            GameObject key = new GameObject("Prompt" + (index + 1), typeof(RectTransform), typeof(Image), typeof(Outline));
            key.transform.SetParent(promptOverlay, false);
            slot.keycap = key.GetComponent<RectTransform>();
            slot.keycap.sizeDelta = new Vector2(26f, 22f);
            Image background = key.GetComponent<Image>();
            background.color = new Color(0.035f, 0.04f, 0.045f, 0.88f);
            background.raycastTarget = false;
            Outline border = key.GetComponent<Outline>();
            border.effectColor = new Color(0.8f, 0.8f, 0.72f, 0.5f);
            border.effectDistance = new Vector2(1f, -1f);
            slot.actionPrompt = CreateActionPrompt(key.transform);
            slot.actionPrompt.rectTransform.sizeDelta = new Vector2(26f, 22f);
            slot.actionPrompt.fontSize = 14;
            slot.actionPrompt.fontStyle = FontStyle.Normal;
            slot.actionPrompt.horizontalOverflow = HorizontalWrapMode.Overflow;
            slot.actionPrompt.verticalOverflow = VerticalWrapMode.Overflow;
            GameObject bar = new GameObject("Spacebar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(key.transform, false);
            bar.GetComponent<RectTransform>().sizeDelta = new Vector2(22f, 2f);
            bar.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -3f);
            bar.GetComponent<Image>().raycastTarget = false;
            bar.GetComponent<Image>().color = new Color(0.9f, 0.9f, 0.85f);
            slot.spacebar = bar;
            key.SetActive(false);
        }

        private static Text CreateActionPrompt(Transform overlay)
        {
            GameObject promptObject = new GameObject(
                "ActionPrompt",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Text),
                typeof(Outline)
            );
            promptObject.transform.SetParent(overlay, false);

            RectTransform rect = promptObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(72f, 26f);
            rect.localScale = Vector3.one;

            Text text = promptObject.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = 15;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;

            Outline outline = promptObject.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1f, -1f);
            return text;
        }

        private static Transform FindDescendantByExactName(
            Transform root,
            string targetName
        )
        {
            if (root == null)
                return null;

            Transform[] descendants =
                root.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < descendants.Length; i++)
            {
                if (descendants[i].name == targetName)
                    return descendants[i];
            }

            return null;
        }
    }
}
