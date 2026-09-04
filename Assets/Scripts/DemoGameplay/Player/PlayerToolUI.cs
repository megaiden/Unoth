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

        private void Awake()
        {
            EnsureSlotArray();

            if (autoBindSlotsByName)
                AutoBindMissingSlots(false);

            CreateMissingRuntimeSlots();
            AutoBindMissingSlots(false);
            inputRouter = transform.root.GetComponent<GameplayInputRouter>();
            if (inputRouter != null)
                inputRouter.DeviceChanged += RefreshDisplayedInventory;
            CacheInventoryLayout();
            EnsurePromptOverlay();
            MoveLegacyPromptsToOverlay();
        }

        private void OnDestroy()
        {
            if (inputRouter != null)
                inputRouter.DeviceChanged -= RefreshDisplayedInventory;
        }

        private void LateUpdate()
        {
            if (promptOverlay == null)
                return;

            Camera uiCamera = promptCanvas != null &&
                promptCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? promptCanvas.worldCamera
                    : null;

            for (int i = 0; i < slots.Length; i++)
            {
                SlotBinding slot = slots[i];
                if (slot == null || slot.slotRoot == null ||
                    slot.actionPrompt == null || !slot.actionPrompt.gameObject.activeSelf)
                {
                    continue;
                }

                RectTransform promptRect = slot.actionPrompt.rectTransform;
                RectTransform slotRect = slot.slotRoot.transform as RectTransform;
                if (slotRect == null)
                    continue;
                slotRect.GetWorldCorners(slotWorldCorners);
                Vector3 topCenter = (slotWorldCorners[1] + slotWorldCorners[2]) * 0.5f;
                Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(uiCamera, topCenter);
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    promptOverlay,
                    screenPoint,
                    uiCamera,
                    out Vector2 localPoint))
                {
                    promptRect.anchoredPosition = localPoint + new Vector2(0f, 22f);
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
            float half = (capacity - 1) * 0.5f;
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
                position.x = slotCenterX;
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
                if (toolIcons[i].toolType == toolType)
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
            Transform playerRoot = transform.root;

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
                 (info.ActionKind == InventoryActionKind.Consumable && selected));

            if (shouldShow && slot.actionPrompt == null)
            {
                EnsurePromptOverlay();
                if (promptOverlay != null)
                    slot.actionPrompt = CreateActionPrompt(promptOverlay);
            }

            if (slot.actionPrompt == null)
                return;

            slot.actionPrompt.gameObject.SetActive(shouldShow);
            if (!shouldShow)
                return;

            if (inputRouter == null)
                inputRouter = transform.root.GetComponent<GameplayInputRouter>();

            slot.actionPrompt.text = inputRouter != null
                ? inputRouter.GetPrompt(info.GameplayAction)
                : string.Empty;
        }

        private void EnsurePromptOverlay()
        {
            if (promptOverlay != null)
                return;

            promptCanvas = GetComponentInParent<Canvas>(true);
            if (promptCanvas == null)
                promptCanvas = transform.root.GetComponentInChildren<Canvas>(true);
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

                RectTransform promptRect = slot.actionPrompt.rectTransform;
                promptRect.SetParent(promptOverlay, false);
                promptRect.anchorMin = new Vector2(0.5f, 0.5f);
                promptRect.anchorMax = new Vector2(0.5f, 0.5f);
                promptRect.pivot = new Vector2(0.5f, 0.5f);
                promptRect.sizeDelta = new Vector2(72f, 26f);
                promptRect.localScale = Vector3.one;
                slot.actionPrompt.fontSize = 15;
            }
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
