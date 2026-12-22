using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Dungeon;

namespace Unoth.DemoGameplay.Radar
{
    // One static-object pass per loaded scene, including inactive authored rooms.
    // Live enemies/items retain their existing spawn/despawn registries.
    public sealed class DungeonMapSceneIndex
    {
        static readonly Dictionary<int, DungeonMapSceneIndex> scenes = new Dictionary<int, DungeonMapSceneIndex>();
        public readonly HashSet<ChestInteractable> Chests = new HashSet<ChestInteractable>();
        public readonly HashSet<Transform> Mechanisms = new HashSet<Transform>();
        static DungeonMapSceneIndex() { SceneManager.sceneUnloaded += scene => scenes.Remove(scene.handle); }
        public static DungeonMapSceneIndex For(Scene scene)
        {
            if (scenes.TryGetValue(scene.handle, out var index)) return index;
            index = new DungeonMapSceneIndex(); scenes.Add(scene.handle, index);
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var chest in root.GetComponentsInChildren<ChestInteractable>(true)) index.Chests.Add(chest);
                foreach (var plate in root.GetComponentsInChildren<PressurePlateSwitch>(true)) index.Mechanisms.Add(plate.transform);
                foreach (var door in root.GetComponentsInChildren<DoorController>(true)) index.Mechanisms.Add(door.transform);
                foreach (var door in root.GetComponentsInChildren<ChargeBreakableDoor>(true)) index.Mechanisms.Add(door.transform);
            }
            return index;
        }
        public static void Register(ChestInteractable chest)
        {
            if (scenes.TryGetValue(chest.gameObject.scene.handle, out var index)) index.Chests.Add(chest);
        }
        public static void Remove(ChestInteractable chest)
        {
            if (scenes.TryGetValue(chest.gameObject.scene.handle, out var index)) index.Chests.Remove(chest);
        }
        public static void RegisterMechanism(Component mechanism)
        {
            if (scenes.TryGetValue(mechanism.gameObject.scene.handle, out var index)) index.Mechanisms.Add(mechanism.transform);
        }
    }
}
