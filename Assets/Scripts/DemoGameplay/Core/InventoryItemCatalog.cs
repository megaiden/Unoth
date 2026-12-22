using System.Collections.Generic;

namespace Unoth.DemoGameplay.Core
{
    public enum InventoryActionKind
    {
        None,
        Direct,
        Contextual,
        Consumable,
        Passive
    }

    public enum GameplayAction
    {
        None,
        Sword,
        Jump,
        Radar,
        Interact,
        UseSelectedConsumable,
        DropSelected,
        PreviousSlot,
        NextSlot,
        Glove,
        Lamp,
        Bow
    }

    public sealed class InventoryItemInfo
    {
        public readonly ToolType ToolType;
        public readonly string DisplayName;
        public readonly string PickupResourcePath;
        public readonly string IconResourcePath;
        public readonly InventoryActionKind ActionKind;
        public readonly GameplayAction GameplayAction;
        public readonly int HealAmount;

        public InventoryItemInfo(
            ToolType toolType,
            string displayName,
            string pickupResourcePath,
            string iconResourcePath,
            InventoryActionKind actionKind,
            GameplayAction gameplayAction = GameplayAction.None,
            int healAmount = 0
        )
        {
            ToolType = toolType;
            DisplayName = displayName;
            PickupResourcePath = pickupResourcePath;
            IconResourcePath = iconResourcePath;
            ActionKind = actionKind;
            GameplayAction = gameplayAction;
            HealAmount = healAmount;
        }
    }

    /// <summary>
    /// Central metadata for inventory behavior, display names and Resources paths.
    /// Existing item visuals assigned in PlayerToolUI still take precedence.
    /// </summary>
    public static class InventoryItemCatalog
    {
        private const string DynamicItemRoot =
            "Prefabs/DynamicItems/";

        private static readonly Dictionary<ToolType, InventoryItemInfo> Items =
            new Dictionary<ToolType, InventoryItemInfo>
            {
                { ToolType.Lamp, Item(ToolType.Lamp, "Lamp", InventoryActionKind.Contextual, GameplayAction.Lamp) },
                { ToolType.Jump, Item(ToolType.Jump, "Feather", InventoryActionKind.Direct, GameplayAction.Jump) },
                { ToolType.Glove, new InventoryItemInfo(ToolType.Glove, "Glove",
                    DynamicItemRoot + "GlovePickup", "Inventory/Icons/Glove",
                    InventoryActionKind.Contextual, GameplayAction.Glove) },
                { ToolType.Radar, Item(ToolType.Radar, "Radar", InventoryActionKind.Direct, GameplayAction.Radar) },
                {
                    ToolType.Sword,
                    new InventoryItemInfo(
                        ToolType.Sword,
                        "Sword",
                        DynamicItemRoot + "SwordPickup",
                        "Inventory/Icons/Sword",
                        InventoryActionKind.Direct,
                        GameplayAction.Sword
                    )
                },
                { ToolType.Bow, new InventoryItemInfo(ToolType.Bow, "Bow", DynamicItemRoot + "BowPickup", "Inventory/Icons/Bow", InventoryActionKind.Direct, GameplayAction.Bow) },
                {
                    ToolType.DungeonKey,
                    new InventoryItemInfo(
                        ToolType.DungeonKey,
                        "Dungeon Key",
                        DynamicItemRoot + "DungeonKeyPickup",
                        "Inventory/Icons/DungeonKey",
                        InventoryActionKind.Contextual,
                        GameplayAction.Interact
                    )
                },
                {
                    ToolType.Backpack,
                    new InventoryItemInfo(
                        ToolType.Backpack,
                        "Backpack",
                        DynamicItemRoot + "BackpackPickup",
                        "Inventory/Icons/Backpack",
                        InventoryActionKind.Passive
                    )
                },
                {
                    ToolType.SmallHealthPotion,
                    new InventoryItemInfo(
                        ToolType.SmallHealthPotion,
                        "Small Health Potion",
                        DynamicItemRoot + "SmallHealthPotionPickup",
                        "Inventory/Icons/SmallHealthPotion",
                        InventoryActionKind.Consumable,
                        GameplayAction.UseSelectedConsumable,
                        1
                    )
                },
                {
                    ToolType.LargeHealthPotion,
                    new InventoryItemInfo(
                        ToolType.LargeHealthPotion,
                        "Large Health Potion",
                        DynamicItemRoot + "LargeHealthPotionPickup",
                        "Inventory/Icons/LargeHealthPotion",
                        InventoryActionKind.Consumable,
                        GameplayAction.UseSelectedConsumable,
                        3
                    )
                }
            };

        public static InventoryItemInfo Get(ToolType toolType)
        {
            Items.TryGetValue(toolType, out InventoryItemInfo info);
            return info;
        }

        public static string GetDisplayName(ToolType toolType)
        {
            InventoryItemInfo info = Get(toolType);
            return info != null ? info.DisplayName : toolType.ToString();
        }

        private static InventoryItemInfo Item(
            ToolType type,
            string displayName,
            InventoryActionKind actionKind,
            GameplayAction action = GameplayAction.None
        )
        {
            return new InventoryItemInfo(
                type,
                displayName,
                string.Empty,
                string.Empty,
                actionKind,
                action
            );
        }
    }
}
