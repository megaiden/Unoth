// Headless synthetic-scene tests against the compiled, real gameplay assembly.
// Does not exercise Photon transport, actual Orgate geometry, or keyboard input.
using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using Behaviors;
using Photon.Pun;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.World;

public static class UnityPolishIntegrationTests
{
    private static int passed;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAILED: " + label);
        passed++;
        Debug.Log("PASS: " + label);
    }
    private static void Awake(Component c) =>
        c.GetType().GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(c, null);
    private static GameObject Box(string name, Vector3 position, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.position = position;
        go.AddComponent<BoxCollider>().size = size;
        return go;
    }
    private static bool Push(PushableObject cube, PlayerActionsBehaviour player, Vector3 direction, float dt, out Vector3 moved)
    {
        Vector3 delta = cube.TryMoveGripped(player, direction, direction, dt);
        moved = delta.sqrMagnitude > 0 ? direction : Vector3.zero;
        return delta.sqrMagnitude > 0;
    }
    private static void BeginGripFixture(PlayerActionsBehaviour player, Vector3 facing)
    {
        player.ReleaseGrip();
        var f = typeof(PlayerActionsBehaviour).GetField("lastFacingDirection", BindingFlags.NonPublic | BindingFlags.Instance);
        int direction = Mathf.Abs(facing.x) > .5f ? (facing.x < 0 ? 2 : 3) : (facing.z > 0 ? 1 : 0);
        f.SetValue(player, Enum.ToObject(f.FieldType, direction));
        var interactor = player.GetComponent<PlayerInteractor>();
        if (interactor == null) interactor = player.gameObject.AddComponent<PlayerInteractor>();
        Awake(interactor);
        interactor.UpdateGloveHold(true);
        if (!player.IsGripping) throw new Exception("Fixture could not acquire held cube facing " + facing);
    }
    public static void Run()
    {
        bool originalSimulation = Physics.autoSimulation;
        try
        {
            Physics.autoSimulation = false;
            TestImportedGlove();
            var floor = Box("Floor", new Vector3(0, -.5f, 0), new Vector3(30, 1, 30));
            var cube = Box("Cube", Vector3.zero, Vector3.one * 2);
            cube.GetComponent<BoxCollider>().center = Vector3.up;
            cube.AddComponent<Rigidbody>();
            cube.AddComponent<PhotonView>();
            var pushable = cube.AddComponent<PushableObject>();
            Awake(pushable);
            var actor = new GameObject("Player");
            actor.transform.position = new Vector3(-1.56f, 1, 0);
            var body = actor.AddComponent<CapsuleCollider>();
            body.height = 2; body.radius = .5f;
            var rigidbody = actor.AddComponent<Rigidbody>();
            rigidbody.useGravity = false;
            rigidbody.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
            actor.AddComponent<PhotonView>();
            var movement = actor.AddComponent<PlayerActionsBehaviour>();
            Awake(movement);
            var holder = actor.AddComponent<PlayerToolHolder>();
            Awake(holder);
            Check(!pushable.CanGrip(movement, Vector3.right) &&
                !Push(pushable, movement, Vector3.right, .02f, out _), "Empty hands cannot manipulate");
            ToolPickup glove = CreatePickup(ToolType.Glove, holder);
            Check(glove.MasterTryAssignToHolder(holder) && holder.CurrentPickupViewId == glove.PickupId,
                "Glove occupies a real pickup-backed slot");
            Physics.SyncTransforms();
            Check(pushable.CanGrip(movement, Vector3.right), "Accessible face can grip");
            Check(!pushable.CanGrip(movement, Vector3.left), "Facing away cannot grip");
            BeginGripFixture(movement, Vector3.right);
            Vector3 beforeCube = cube.transform.position, beforePlayer = actor.transform.position;
            Vector3 step = pushable.TryMoveGripped(movement, Vector3.left, Vector3.right, .02f);
            Check(step.x < 0 && Mathf.Abs(step.magnitude - .021f) < .001f, "Pull accepts correct speed/direction");
            Physics.Simulate(.02f);
            Check(Vector3.Distance(cube.transform.position - beforeCube,
                actor.transform.position - beforePlayer) < .003f, "Both bodies move the same displacement");
            Check(cube.transform.position.x > actor.transform.position.x, "Cube remains on same side");
            Check(pushable.TryMoveGripped(movement, Vector3.right, Vector3.right, .02f).x > 0, "The same grip pushes forward");
            Physics.Simulate(.02f);
            var wall = Box("RetreatWall", actor.transform.position + Vector3.left * 1.02f, new Vector3(1, 3, 3));
            Physics.SyncTransforms();
            beforeCube = cube.transform.position; beforePlayer = actor.transform.position;
            Check(pushable.TryMoveGripped(movement, Vector3.left, Vector3.right, .05f) == Vector3.zero, "Blocked player rejects whole pull");
            Physics.Simulate(.02f);
            Check(Vector3.Distance(beforeCube, cube.transform.position) < .001f &&
                Vector3.Distance(beforePlayer, actor.transform.position) < .001f, "Blocked pull leaves both stationary");
            UnityEngine.Object.DestroyImmediate(wall);
            var pushWall = Box("PushWall", cube.transform.position + new Vector3(1.52f, 1, 0), new Vector3(1, 3, 3));
            Physics.SyncTransforms();
            bool handled = Push(pushable, movement, Vector3.right, .05f, out Vector3 direction);
            Check(!handled && direction == Vector3.zero, "Blocked push reports failure and produces no player step");
            UnityEngine.Object.DestroyImmediate(pushWall);
            movement.SetMovementLock(PlayerMovementLockReason.Stunned, true);
            Check(!pushable.CanGrip(movement, Vector3.right), "Stun prevents manipulation");
            movement.SetMovementLock(PlayerMovementLockReason.Stunned, false);
            Physics.SyncTransforms();
            BeginGripFixture(movement, Vector3.right);
            Check(Push(pushable, movement, Vector3.right, .02f, out direction) && direction == Vector3.right, "Normal push remains available");
            Physics.Simulate(.02f);
            floor.GetComponent<BoxCollider>().enabled = false;
            Physics.SyncTransforms();
            Check(pushable.TryMoveGripped(movement, Vector3.left, Vector3.right, .02f) == Vector3.zero, "Missing ground rejects pull");
            floor.GetComponent<BoxCollider>().enabled = true;
            Physics.SyncTransforms();
            var facingField = typeof(PlayerActionsBehaviour).GetField("lastFacingDirection",
                BindingFlags.NonPublic | BindingFlags.Instance);
            facingField.SetValue(movement, Enum.ToObject(facingField.FieldType, 3));
            Check(movement.TryBeginGrip(), "Movement controller can acquire nearby cube");
            ToolPickup lamp = CreatePickup(ToolType.Lamp, holder);
            Check(lamp.MasterTryAssignToHolder(holder) && holder.TrySelectSlot(1) && movement.IsGripping &&
                pushable.CanGrip(movement, Vector3.right), "Lamp selection preserves possession-based held grip");
            holder.TrySelectSlot(0);
            BeginGripFixture(movement, Vector3.right);
            Check(movement.IsGripping, "Selecting Glove again and holding permits grip");
            Check(holder.TryDropSelectedItem() && glove.IsAvailable && !movement.IsGripping &&
                !movement.HasActiveGlove, "Q drop path releases grip and returns the real glove to world");
            Check(RepickAfterGrace(glove,holder), "Dropped glove can be collected again through pickup validation");
            holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Glove));
            movement.OnDisconnected(Photon.Realtime.DisconnectCause.DisconnectByClientLogic);
            Check(!movement.IsGripping, "Disconnect releases toggle grip");
            TestGripCorner(pushable, movement);
            TestCardinalMovement(pushable, movement);
            TestContextualPrompts(holder, movement, pushable, lamp);
            TestPlateOverlapRules(pushable, movement);
            TestPresentation();
            TestHud(holder, movement, pushable);
            TestOrgateFloorSection(pushable, movement);
            Debug.Log("UNOTH_INTEGRATION_TESTS_PASS " + passed);
            Physics.autoSimulation = originalSimulation;
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Physics.autoSimulation = originalSimulation;
            EditorApplication.Exit(1);
        }
    }

    public static void DiagnoseGloveAcquisition() => AcquisitionMatrix(false);
    public static void VerifyGloveAcquisition() => AcquisitionMatrix(true);
    private static void AcquisitionMatrix(bool verify)
    {
        try
        {
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (bool expanded in new[] {false, true})
            foreach (bool lampFirst in new[] {false, true})
            {
                var cubeObject = Box("AcquisitionCube", Vector3.zero, Vector3.one * 2);
                cubeObject.GetComponent<BoxCollider>().center = Vector3.up;
                cubeObject.AddComponent<Rigidbody>(); cubeObject.AddComponent<PhotonView>();
                var cube = cubeObject.AddComponent<PushableObject>(); Awake(cube);
                var actor = new GameObject("AcquisitionPlayer"); actor.AddComponent<PhotonView>();
                actor.transform.position = new Vector3(-1.56f, 1, 0);
                var capsule = actor.AddComponent<CapsuleCollider>(); capsule.height = 2; capsule.radius = .5f;
                actor.AddComponent<Rigidbody>().useGravity = false;
                var movement = actor.AddComponent<PlayerActionsBehaviour>(); Awake(movement);
                var holder = actor.AddComponent<PlayerToolHolder>(); Awake(holder);
                var interactor = actor.AddComponent<PlayerInteractor>(); Awake(interactor);
                var facing = typeof(PlayerActionsBehaviour).GetField("lastFacingDirection", flags);
                facing.SetValue(movement, Enum.ToObject(facing.FieldType, 3));
                var pickups = new List<ToolPickup>();
                if (expanded)
                    foreach (var type in new[] {ToolType.Backpack, ToolType.Sword, ToolType.Jump})
                    { var p = CreatePickup(type, holder); pickups.Add(p); Check(p.MasterTryAssignToHolder(holder), "Expanded inventory filler acquired"); }
                var glove = CreatePickup(ToolType.Glove, holder); var lamp = CreatePickup(ToolType.Lamp, holder);
                pickups.Add(glove); pickups.Add(lamp);
                Check((lampFirst ? lamp : glove).MasterTryAssignToHolder(holder), "First pickup assigned");
                Check((lampFirst ? glove : lamp).MasterTryAssignToHolder(holder), "Second pickup assigned");
                Physics.SyncTransforms();
                Action<string> check = stage => {
                    bool prompt = interactor.TryGetWorldPrompt(out Component target, out GameplayAction action) && target == cube && action == GameplayAction.Glove;
                    interactor.UpdateGloveHold(true);
                    Debug.Log("ACQUISITION expanded=" + expanded + " lampFirst=" + lampFirst + " stage=" + stage + " selected=" + holder.SelectedTool + " hasGlove=" + holder.HasToolType(ToolType.Glove) + " prompt=" + prompt + " grip=" + movement.IsGripping);
                    if (verify) Check(prompt && movement.IsGripping, "Possession grip and prompt: " + stage);
                    interactor.UpdateGloveHold(false);
                    if (verify) Check(!movement.IsGripping, "Release immediate: " + stage);
                };
                check("first-frame-before-Start");
                typeof(PlayerToolHolder).GetMethod("Start", flags).Invoke(holder, null);
                holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Lamp)); check("Lamp-selected");
                holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Glove)); check("Glove-selected");
                holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Lamp));
                Check(holder.TryDropSelectedItem(), "Drop Lamp through pickup system"); check("Lamp-dropped");
                Check(RepickAfterGrace(lamp,holder), "Reacquire Lamp"); check("Lamp-reacquired");
                holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Glove));
                Check(holder.TryDropSelectedItem(), "Drop Glove through pickup system");
                if (verify) Check(!movement.CanManipulate && !interactor.TryGetWorldPrompt(out _, out _), "Dropping Glove removes cube action");
                holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Lamp)); holder.TryDropSelectedItem();
                Check(RepickAfterGrace(lamp,holder) && RepickAfterGrace(glove,holder), "Reorder items through pickup slots");
                holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Lamp)); check("reordered-Lamp-selected");
                if (verify)
                {
                    actor.SetActive(false);
                    var initial = UnityEngine.Object.Instantiate(actor);
                    Awake(initial.GetComponent<PlayerActionsBehaviour>());
                    Awake(initial.GetComponent<PlayerToolHolder>());
                    Awake(initial.GetComponent<PlayerInteractor>());
                    // A newly loaded player faces down; place the cube in
                    // front of that default facing, not beside the player.
                    initial.transform.position = new Vector3(0, 1, 1.56f);
                    initial.GetComponent<Rigidbody>().position = initial.transform.position;
                    initial.SetActive(true); Physics.SyncTransforms();
                    var initialInteractor = initial.GetComponent<PlayerInteractor>();
                    Check(initial.GetComponent<PlayerToolHolder>().SelectedTool == ToolType.Lamp &&
                        initialInteractor.TryGetWorldPrompt(out Component initialTarget, out _) && initialTarget == cube,
                        "Serialized initial inventory resolves cube before Start with Lamp selected");
                    initialInteractor.UpdateGloveHold(true);
                    Check(initial.GetComponent<PlayerActionsBehaviour>().IsGripping, "Initial equipped inventory grips without repick");
                    UnityEngine.Object.DestroyImmediate(initial);
                }
                UnityEngine.Object.DestroyImmediate(actor); UnityEngine.Object.DestroyImmediate(cubeObject);
                foreach (var p in pickups) UnityEngine.Object.DestroyImmediate(p.gameObject);
            }
            Debug.Log("UNOTH_ACQUISITION_" + (verify ? "PASS " : "DIAGNOSED ") + passed); EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    private static void TestImportedGlove()
    {
        const string path = "Assets/Resources/Prefabs/DynamicItems/GlovePickup.prefab";
        string yaml = File.ReadAllText(path);
        foreach (var entry in new[] {
            new[] {"Assets/Plugins/UnothGameplay.dll", "ToolPickup", "6baac95f7fb2d1c4aace212eff051fce"},
            new[] {"Assets/Plugins/PhotonUnityNetworking.dll", "PhotonView", "aa584fbee541324448dd18d8409c7a41"} })
        {
            MonoScript script = AssetDatabase.LoadAllAssetsAtPath(entry[0]).OfType<MonoScript>()
                .First(s => s.GetClass() != null && s.GetClass().Name == entry[1]);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script, out string guid, out long id);
            yaml = yaml.Replace("fileID: 11500000, guid: " + entry[2], "fileID: " + id + ", guid: " + guid);
        }
        File.WriteAllText(path, yaml); // disposable test copy only
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var prefab = Resources.Load<GameObject>(InventoryItemCatalog.Get(ToolType.Glove).PickupResourcePath);
        Check(prefab != null && prefab.GetComponent<ToolPickup>()?.ToolType == ToolType.Glove &&
            prefab.GetComponents<PhotonView>().Length == 1, "Actual Glove prefab imports and resolves through catalog Resources path");
        Sprite icon = Resources.Load<Sprite>(InventoryItemCatalog.Get(ToolType.Glove).IconResourcePath);
        Check(icon != null && icon.bounds.size.x > .9f && icon.bounds.size.x < 1.1f &&
            prefab.GetComponentInChildren<SpriteRenderer>(true).sprite == icon,
            "Actual imported glove icon and world sprite agree, one-unit dimensions");
        var actor = new GameObject("ChestRecipient"); actor.AddComponent<PhotonView>();
        var holder = actor.AddComponent<PlayerToolHolder>(); Awake(holder);
        var chest = new GameObject("GloveChest"); chest.AddComponent<PhotonView>();
        var reward = chest.AddComponent<ChestInteractable>();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(ChestInteractable).GetField("rewardType", flags).SetValue(reward, ToolType.Glove);
        typeof(ChestInteractable).GetMethod("CreatePersistentWorldReward", flags).Invoke(reward, new object[] {holder});
        Check(holder.CurrentTool == ToolType.None, "Chest leaves reward in world instead of silently awarding inventory");
        var pickup = UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p => p.ToolType == ToolType.Glove);
        Awake(pickup);
        pickup.transform.position=actor.transform.position;
        typeof(ToolPickup).GetField("isEmerging",flags).SetValue(pickup,false); // Finish the reveal in this edit-mode fixture.
        Check(pickup.MasterTryAssignToHolder(holder) && holder.CurrentTool == ToolType.Glove,
            "World chest reward can be collected into one real slot");
        Check(holder.TryDropSelectedItem() && pickup.IsAvailable, "Actual prefab supports existing drop path");
        Check(!pickup.MasterTryAssignToHolder(holder), "Immediate repick respects the owner's drop grace");
        typeof(ToolPickup).GetField("blockedUntilNetworkTime",flags).SetValue(pickup,0f);
        pickup.transform.position=actor.transform.position;
        Check(pickup.MasterTryAssignToHolder(holder), "Actual prefab supports repick after grace");
        UnityEngine.Object.DestroyImmediate(pickup.gameObject);
        UnityEngine.Object.DestroyImmediate(chest);
        UnityEngine.Object.DestroyImmediate(actor);
    }

    // Edit-mode tests have no elapsed game clock; test immediate grace separately above.
    private static bool RepickAfterGrace(ToolPickup pickup, PlayerToolHolder holder)
    {
        typeof(ToolPickup).GetField("blockedUntilNetworkTime",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(pickup,0f);
        pickup.transform.position=holder.transform.position+Vector3.up*.1f;
        return pickup.MasterTryAssignToHolder(holder);
    }
    private static ToolPickup CreatePickup(ToolType type, PlayerToolHolder holder)
    {
        var go = new GameObject(type + "Pickup");
        go.transform.position=holder.transform.position+Vector3.up*.1f;
        go.AddComponent<PhotonView>();
        go.AddComponent<BoxCollider>().isTrigger = true;
        var pickup = go.AddComponent<ToolPickup>();
        typeof(ToolPickup).GetField("toolType", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(pickup, type);
        Awake(pickup);
        return pickup;
    }

    private static Vector3 YamlVector(string text, string field)
    {
        Match m = Regex.Match(text, field + @": \{x: ([^,]+), y: ([^,]+), z: ([^,}]+)");
        return new Vector3(float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
            float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), float.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
    }
    private static void TestOrgateFloorSection(PushableObject cube, PlayerActionsBehaviour player)
    {
        string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        string scene = File.ReadAllText(Path.Combine(repo, "Assets/Scenes/Multiplayer/Orgate.unity"));
        var blocks = Regex.Matches(scene, @"(?ms)^--- !u!\d+ &(\d+).*?(?=^--- !u!|\z)")
            .Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => m.Value);
        var meshes = new Dictionary<string, Mesh>();
        foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] {"Assets/OrgateGeometry"}))
        foreach (Mesh mesh in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)).OfType<Mesh>())
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh, out string assetGuid, out long id);
            meshes[assetGuid + ":" + id] = mesh;
        }
        Vector3 translation = new Vector3(1000, 0, 1000);
        int imported = 0;
        foreach (string block in blocks.Values)
        {
            if (!block.StartsWith("--- !u!4 ") || !block.Contains("m_Father: {fileID: 1113042012}")) continue;
            Vector3 p = YamlVector(block, "m_LocalPosition");
            if (Mathf.Abs(p.x + 11.14f) > 5 || Mathf.Abs(p.z - 23.95f) > 5) continue;
            string goId = Regex.Match(block, @"m_GameObject: \{fileID: (\d+)").Groups[1].Value;
            string go = blocks[goId];
            foreach (Match reference in Regex.Matches(go, @"component: \{fileID: (\d+)"))
            {
                string component = blocks[reference.Groups[1].Value];
                if (!component.StartsWith("--- !u!64 ")) continue;
                Match meshRef = Regex.Match(component, @"m_Mesh: \{fileID: (-?\d+), guid: (\w+)");
                if (!meshes.TryGetValue(meshRef.Groups[2].Value + ":" + meshRef.Groups[1].Value, out Mesh mesh)) continue;
                var obj = new GameObject("Orgate:" + Regex.Match(go, @"m_Name: (.*)").Groups[1].Value.Trim());
                obj.transform.position = p + translation;
                obj.transform.localScale = YamlVector(block, "m_LocalScale");
                Vector3 q = YamlVector(block, "m_LocalRotation");
                float w = float.Parse(Regex.Match(block, @"m_LocalRotation: .*w: ([^}]+)").Groups[1].Value, CultureInfo.InvariantCulture);
                obj.transform.rotation = new Quaternion(q.x, q.y, q.z, w);
                obj.layer = int.Parse(Regex.Match(go, @"m_Layer: (\d+)").Groups[1].Value);
                obj.AddComponent<MeshCollider>().sharedMesh = mesh;
                imported++;
            }
        }
        Check(imported >= 10, "Imported actual nearby Orgate floor/edge MeshColliders with authored transforms: " + imported);
        player.GetComponent<PlayerToolHolder>().TrySelectSlot(player.GetComponent<PlayerToolHolder>().FindSlotContainingTool(ToolType.Glove));
        Vector3 start = new Vector3(-11.14f, -.41f, 23.95f) + translation;
        // Initialize at the authored height, just as scene loading does. Reusing
        // the first fixture's Y-frozen body retains its y=0 physics lock anchor.
        UnityEngine.Object.DestroyImmediate(cube.gameObject);
        var cubeObject = Box("OrgateCube", start, Vector3.one * 2);
        cubeObject.GetComponent<BoxCollider>().center = Vector3.up;
        var cubeBody = cubeObject.AddComponent<Rigidbody>();
        cubeObject.AddComponent<PhotonView>();
        cube = cubeObject.AddComponent<PushableObject>();
        Awake(cube);
        player.Body.useGravity = true;
        foreach (var facing in new[] {Vector3.back, Vector3.forward, Vector3.left, Vector3.right})
        {
            cubeBody.position = start;
            Physics.SyncTransforms();
            Bounds pb = player.BodyCollider.bounds;
            float extent = Mathf.Abs(facing.x) > .5f ? pb.extents.x : pb.extents.z;
            Vector3 center = cube.GetComponent<BoxCollider>().bounds.center - facing * (1 + extent + .025f);
            player.Body.position = center + (player.Body.position - pb.center);
            Physics.SyncTransforms();
            Vector3 feet = player.BodyCollider.bounds.center;
            var groundHits = Physics.RaycastAll(feet + Vector3.up * 2, Vector3.down, 5,
                Physics.AllLayers, QueryTriggerInteraction.Ignore).Where(h =>
                    !h.collider.transform.IsChildOf(player.transform) && !h.collider.transform.IsChildOf(cube.transform) && h.normal.y > .65f)
                .OrderBy(h => h.distance).ToArray();
            if (groundHits.Length > 0)
                player.Body.position += Vector3.up * (groundHits[0].point.y + .001f - player.BodyCollider.bounds.min.y);
            player.Body.velocity = Vector3.zero;
            Physics.SyncTransforms();
            // A center ray alone can embed the tilted capsule in a raised tile
            // edge. Let the real solver settle it before testing locomotion.
            for (int step = 0; step < 30; step++) Physics.Simulate(.02f);
            BeginGripFixture(player, facing);
            bool moved = Push(cube, player, facing, .02f, out _);
            var probe = new Unoth.DemoGameplay.World.PlanarCollisionProbe();
            Debug.Log("ORGATE_GEOMETRY_STEP " + facing + " accepted=" + moved + " player=" + player.BodyCollider.bounds +
                " cubeSweep=" + probe.CanMove(cube.GetComponent<BoxCollider>(), facing * .022f, cube.transform, player.transform) +
                " playerSweep=" + probe.CanMove(player.BodyCollider, facing * .022f, player.transform, cube.transform) +
                " ground=" + (groundHits.Length > 0 ? groundHits[0].point.ToString() + " " + groundHits[0].collider.name : "NONE"));
            Check(moved, "Authored Orgate floor section permits initial push " + facing);
            Physics.Simulate(.02f);
            Vector3 pullDelta = -facing * .021f;
            Vector3 gripContact = Unoth.DemoGameplay.World.PlanarCollisionProbe.ClosestPoint(cube.GetComponent<BoxCollider>(), player.BodyCollider.bounds.center);
            Debug.Log("ORGATE_AFTER_PUSH grip=" + cube.CanGrip(player, facing) +
                " pair=" + typeof(PushableObject).GetMethod("CanMovePair", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cube, new object[] {player, pullDelta}) +
                " player=" + player.BodyCollider.bounds + " cube=" + cube.GetComponent<BoxCollider>().bounds +
                " gap=" + Vector3.Distance(gripContact, Unoth.DemoGameplay.World.PlanarCollisionProbe.ClosestPoint(player.BodyCollider, gripContact)) +
                " playerSweep=" + probe.CanMove(player.BodyCollider, pullDelta, player.transform, cube.transform) +
                " cubeSweep=" + probe.CanMove(cube.GetComponent<BoxCollider>(), pullDelta, cube.transform, player.transform));
            if (!probe.CanMove(player.BodyCollider, pullDelta, player.transform, cube.transform))
            {
                Unoth.DemoGameplay.World.PlanarCollisionProbe.GetPhysicsPose(player.BodyCollider, out Vector3 p, out Quaternion r);
                foreach (RaycastHit hit in (RaycastHit[])typeof(Unoth.DemoGameplay.World.PlanarCollisionProbe)
                    .GetField("hits", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(probe))
                {
                    if (hit.collider == null || hit.collider.transform.IsChildOf(player.transform) || hit.collider.transform.IsChildOf(cube.transform)) continue;
                    bool penetrates = Physics.ComputePenetration(player.BodyCollider, p, r, hit.collider,
                        hit.collider.transform.position, hit.collider.transform.rotation, out Vector3 escape, out float depth);
                    Debug.Log("ORGATE_PULL_CONTACT " + hit.collider.name + " distance=" + hit.distance + " normal=" + hit.normal +
                        " overlap=" + penetrates + " escape=" + escape + " depth=" + depth);
                }
            }
            Vector3 playerBeforePull = player.Body.position, cubeBeforePull = cubeBody.position;
            Vector3 pulled = cube.TryMoveGripped(player, -facing, facing, .02f);
            if (facing == Vector3.right)
            {
                // West of the authored cube, floor_A (4)/(17) form a raised
                // corner. Its measured escape normal is ~(.77,.61,-.18):
                // pulling west increases real penetration, not flat-floor contact.
                Check(pulled == Vector3.zero && player.Body.position == playerBeforePull && cubeBody.position == cubeBeforePull,
                    "Authored raised west corner blocks pull without moving either body");
            }
            else
                Check(pulled.sqrMagnitude > 0, "Authored Orgate floor section permits pull back " + facing);
            Physics.Simulate(.02f);
        }
    }

    private static void TestCardinalMovement(PushableObject cube, PlayerActionsBehaviour player)
    {
        // Match Naika's runtime constraints. A synthetic frozen Y keeps the old
        // joint anchor when this fixture is relocated onto the lower Orgate floor.
        player.Body.constraints = RigidbodyConstraints.FreezeRotation;
        var body = (CapsuleCollider)player.BodyCollider;
        body.radius = .13080782f; body.height = .42652065f;
        body.center = new Vector3(-.003880769f, -.07123491f, .14473765f);
        player.transform.rotation = Quaternion.Euler(59.44f, 0, 0);
        player.transform.localScale = new Vector3(4, 4, 1);
        foreach (var facing in new[] {Vector3.back, Vector3.forward, Vector3.left, Vector3.right})
        {
            cube.GetComponent<Rigidbody>().position = Vector3.zero;
            player.Body.position = Vector3.up * 2;
            Physics.SyncTransforms();
            // Place by the actual tilted capsule's bounds, not its visual pivot.
            Bounds cb = cube.GetComponent<BoxCollider>().bounds;
            Bounds pb = body.bounds;
            float extent = Mathf.Abs(facing.x) > .5f ? pb.extents.x : pb.extents.z;
            Vector3 center = cb.center - facing * (1f + extent + .025f);
            Vector3 rootOffset = player.Body.position - pb.center;
            player.Body.position = center + rootOffset;
            Physics.SyncTransforms();
            player.Body.position += Vector3.up * (.001f - body.bounds.min.y);
            player.Body.velocity = Vector3.zero;
            Physics.SyncTransforms();
            Vector3 contact = cube.GetComponent<BoxCollider>().ClosestPoint(body.bounds.center);
            Vector3 reach = contact - body.bounds.center; reach.y = 0;
            Debug.Log("Cardinal diagnostic " + facing + " active=" + player.CanManipulate +
                " body=" + body.bounds + " cube=" + cb + " gap=" +
                Vector3.Distance(contact, body.ClosestPoint(contact)) + " reach=" +
                new Unoth.DemoGameplay.World.PlanarCollisionProbe().CanMove(body, reach, player.transform, cube.transform) +
                " contact=" + contact + " nearest=" + body.ClosestPoint(contact) +
                " explicit=" + Physics.ClosestPoint(contact, body, body.transform.position, body.transform.rotation) +
                " root=" + player.transform.position + " rb=" + player.Body.position);
            Check(cube.CanGrip(player, facing), "Actual Naika capsule can grip " + facing);
            Vector3 beforeCube = cube.GetComponent<Rigidbody>().position, beforePlayer = player.Body.position;
            BeginGripFixture(player, facing);
            Check(Push(cube, player, facing, .02f, out var pushed) && pushed == facing, "Push actual Naika shape " + facing);
            Physics.Simulate(.02f);
            Vector3 cubeDelta = cube.GetComponent<Rigidbody>().position - beforeCube;
            Vector3 playerDelta = player.Body.position - beforePlayer;
            Debug.Log("Cardinal actual displacement cube=" + cubeDelta + " player=" + playerDelta);
            cubeDelta.y = playerDelta.y = 0;
            Check(Vector3.Distance(cubeDelta, playerDelta) < .004f,
                "Push moves both actual bodies together " + facing);
            Check(cube.TryMoveGripped(player, -facing, facing, .02f).magnitude > .02f, "Pull actual Naika shape " + facing);
            Physics.Simulate(.02f);
        }
    }

    private static void TestGripCorner(PushableObject cube, PlayerActionsBehaviour player)
    {
        player.ReleaseGrip();
        cube.GetComponent<Rigidbody>().position = Vector3.zero;
        player.Body.position = new Vector3(-1.56f, 1, 0);
        player.transform.position = player.Body.position;
        var corner = Box("GripReachCorner", new Vector3(-1.1f, 1, .51f), new Vector3(.1f, 2, .1f));
        Physics.SyncTransforms();
        var center = PlanarCollisionProbe.PhysicsBounds(player.BodyCollider).center;
        Vector3 oldReach = PlanarCollisionProbe.ClosestPoint(cube.GetComponent<Collider>(), center) - center;
        oldReach.y = 0;
        Check(!new PlanarCollisionProbe().CanMove(player.BodyCollider, oldReach, player.transform, cube.transform),
            "Reproduced old center-based grip sweep rejecting adjacent corner");
        Check(cube.CanGrip(player, Vector3.right), "Surface-gap grip succeeds beside the same nonpenetrating corner");
        BeginGripFixture(player, Vector3.right);
        Check(cube.TryMoveGripped(player, Vector3.left, Vector3.right, .02f).sqrMagnitude > 0,
            "Corner grip permits retreat, not a permanent stuck state");
        Physics.Simulate(.02f);
        UnityEngine.Object.DestroyImmediate(corner);
        Physics.SyncTransforms();
        for (int step = 0; step < 40; step++)
        {
            Vector3 direction = step % 4 == 0 ? Vector3.right : step % 4 == 1 ? Vector3.forward :
                step % 4 == 2 ? Vector3.left : Vector3.back;
            Check(cube.TryMoveGripped(player, direction, Vector3.right, .02f).sqrMagnitude > 0,
                "Continuous held direction-change step " + step);
            Physics.Simulate(.02f);
        }
        player.GetComponent<PlayerInteractor>().UpdateGloveHold(false);
    }

    private static void TestContextualPrompts(PlayerToolHolder holder, PlayerActionsBehaviour player, PushableObject cube, ToolPickup lamp)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        player.ReleaseGrip();
        var interactor = player.GetComponent<PlayerInteractor>();
        typeof(PlayerInteractor).GetField("interactableLayer", flags).SetValue(interactor, (LayerMask)Physics.AllLayers);
        Awake(interactor);
        Check(interactor.IsItemInteractionAvailable(ToolType.Glove), "Active Glove advertises accessible cube");
        holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Lamp));
        Check(interactor.IsItemInteractionAvailable(ToolType.Glove), "Carried Glove remains available with Lamp selected");
        var torchObject = Box("Torch", player.transform.position + Vector3.right, Vector3.one * .2f);
        torchObject.GetComponent<BoxCollider>().isTrigger = true;
        torchObject.AddComponent<PhotonView>();
        var torch = torchObject.AddComponent<TorchInteractable>();
        Physics.SyncTransforms();
        Check(interactor.IsItemInteractionAvailable(ToolType.Lamp), "Active Lamp + eligible torch shows contextual action");
        typeof(TorchInteractable).GetField("isLit", flags).SetValue(torch, true);
        Check(!interactor.IsItemInteractionAvailable(ToolType.Lamp), "Lit torch hides Lamp action using CanInteract");
        typeof(TorchInteractable).GetField("isLit", flags).SetValue(torch, false);
        torchObject.transform.position += Vector3.right * 10;
        Physics.SyncTransforms();
        Check(!interactor.IsItemInteractionAvailable(ToolType.Lamp), "Torch out of range hides Lamp action");
        UnityEngine.Object.DestroyImmediate(torchObject);
    }

    private static void TestPresentation()
    {
        var root = new GameObject("PosePlayer");
        root.AddComponent<PhotonView>();
        var pose = ConfigurePresentation(root);
        var source = root.GetComponent<SpriteRenderer>();
        var renderer = root.transform.Find("ActionVisual").GetComponent<SpriteRenderer>();
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(PlayerActionPresentation).GetField("actionRenderer", flags).SetValue(pose, renderer);
        Awake(pose);
        var update = typeof(PlayerActionPresentation).GetMethod("LateUpdate", flags);
        foreach (Vector3 facing in new[] {Vector3.back, Vector3.forward, Vector3.left, Vector3.right})
        {
            pose.BeginJump(facing, .8f);
            update.Invoke(pose, null);
            Check(pose.BlocksNewActions && !source.enabled && renderer.enabled &&
                root.transform.localScale == Vector3.one, "Jump owns visual without changing physics root: " + facing);
            typeof(PlayerActionPresentation).GetField("startedAt", flags).SetValue(pose, Time.time - .24f);
            update.Invoke(pose, null);
            Quaternion quarter = renderer.transform.localRotation;
            Check(Quaternion.Angle(quarter, Quaternion.identity) < .01f && renderer.sprite != null,
                "Directional jump stays upright with actual compatible art: " + facing);
            typeof(PlayerActionPresentation).GetField("startedAt", flags).SetValue(pose, Time.time - .4f);
            update.Invoke(pose, null);
            Check(Quaternion.Angle(renderer.transform.localRotation, Quaternion.identity) < .01f &&
                renderer.transform.localScale.y > 1 && root.transform.rotation == Quaternion.identity,
                "Midair pose has mild lift/stretch, no roll and unchanged root: " + facing);
            typeof(PlayerActionPresentation).GetField("startedAt", flags).SetValue(pose, Time.time - .76f);
            update.Invoke(pose, null);
            Check(Quaternion.Angle(renderer.transform.localRotation, Quaternion.identity) < 1f,
                "Upright before landing: " + facing);
            pose.Land();
            update.Invoke(pose, null);
            Check(renderer.transform.localScale.y < 1 && pose.BlocksNewActions, "Landing compression: " + facing);
            pose.Cancel();
            pose.SetGrip(facing, 0);
            typeof(PlayerActionPresentation).GetField("startedAt", flags).SetValue(pose, Time.time - .2f);
            update.Invoke(pose, null);
            Check(pose.OwnsVisual && !pose.BlocksNewActions && renderer.transform.localScale == Vector3.one,
                "Static heavy grip pose: " + facing);
            Check(!renderer.sprite.name.Contains("_GripTorso") && renderer.sprite.texture.name == "NaikaBow" &&
                !root.transform.Find("ActionVisual/GripFeet").GetComponent<SpriteRenderer>().enabled,
                "One full compatible sprite, no independently cropped lower body: " + facing);
            pose.SetGrip(facing, .8f, 1f); update.Invoke(pose, null);
            Quaternion pushing = renderer.transform.localRotation;
            pose.SetGrip(facing, .8f, -1f); update.Invoke(pose, null);
            Check(Quaternion.Angle(pushing, renderer.transform.localRotation) > 10f,
                "Push and pull lean in opposite directions: " + facing);
            pose.SetGrip(facing, 0f, -1f);
            float stoppedStride = (float)typeof(PlayerActionPresentation).GetField("stride", flags).GetValue(pose);
            update.Invoke(pose, null); update.Invoke(pose, null);
            Check((float)typeof(PlayerActionPresentation).GetField("stride", flags).GetValue(pose) == stoppedStride,
                "Blocked effort never advances foot stride: " + facing);
            pose.EndGrip();
            typeof(PlayerActionPresentation).GetField("startedAt", flags).SetValue(pose, Time.time - .2f);
            update.Invoke(pose, null);
            Check(!pose.OwnsVisual && source.enabled && !renderer.enabled, "Release restores original renderer: " + facing);
        }
        var holder = root.AddComponent<PlayerToolHolder>(); Awake(holder); Awake(pose);
        var sword = CreatePickup(ToolType.Sword, holder); sword.MasterTryAssignToHolder(holder);
        foreach (Vector3 facing in new[] {Vector3.left, Vector3.right, Vector3.forward, Vector3.back})
        {
            pose.BeginJump(facing, .8f);
            typeof(PlayerActionPresentation).GetField("startedAt", flags).SetValue(pose, Time.time - .24f);
            update.Invoke(pose, null);
            Check(renderer.sprite.texture.name == "NaikaSword" && root.transform.rotation == Quaternion.identity,
                "Sword stays in upright directional jump, physics root unchanged: " + facing);
            pose.Cancel();
        }
    }

    private static void TestPlateOverlapRules(PushableObject cube, PlayerActionsBehaviour player)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var holder = player.GetComponent<PlayerToolHolder>();
        holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Glove));
        var cubeBody = cube.GetComponent<Rigidbody>();
        var cubeCollider = cube.GetComponent<BoxCollider>();
        foreach (bool pull in new[] { false, true })
        {
            var plateObject = new GameObject("PlateWithOrgateCollider");
            plateObject.transform.position = new Vector3(0, .028f, 5);
            var trigger = plateObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(.833385f, .1926326f, .7334938f);
            trigger.center = new Vector3(.02423358f, .09630204f, .040442348f);
            plateObject.AddComponent<PhotonView>();
            var plate = plateObject.AddComponent<PressurePlateSwitch>();
            var doorObject = new GameObject("PlateDoor"); doorObject.AddComponent<PhotonView>();
            var door = doorObject.AddComponent<Unoth.DemoGameplay.Dungeon.DoorController>();
            typeof(PressurePlateSwitch).GetField("doorToOpen", flags).SetValue(plate, door);
            Awake(plate);
            cubeBody.position = new Vector3(-3, 0, 5);
            Physics.SyncTransforms();
            Vector3 facing = pull ? Vector3.left : Vector3.right;
            Bounds pb = player.BodyCollider.bounds;
            Vector3 center = cubeCollider.bounds.center - facing * (1 + pb.extents.x + .025f);
            player.Body.position = center + (player.Body.position - pb.center);
            Physics.SyncTransforms();
            player.Body.position += Vector3.up * (.001f - player.BodyCollider.bounds.min.y);
            player.Body.velocity = Vector3.zero;
            Physics.SyncTransforms();
            BeginGripFixture(player, facing);
            bool wasInside = false, entered = false, exited = false;
            for (int stepIndex = 0; stepIndex < 62; stepIndex++)
            {
                Physics.SyncTransforms();
                bool moved = pull ? cube.TryMoveGripped(player, Vector3.right, facing, .1f).sqrMagnitude > 0 :
                    Push(cube, player, Vector3.right, .1f, out _);
                if (!moved) throw new Exception("Plate traversal blocked at " + cubeBody.position + " pull=" + pull);
                Physics.Simulate(.1f);
                bool inside = Physics.ComputePenetration(cubeCollider, cubeBody.position, cubeBody.rotation,
                    trigger, trigger.transform.position, trigger.transform.rotation, out _, out _);
                // Exercise actual overlap qualification and the existing trigger
                // handlers. Native Play Mode callback delivery is a separate test.
                if (inside && !wasInside)
                {
                    entered = true;
                    typeof(PressurePlateSwitch).GetMethod("OnTriggerEnter", flags).Invoke(plate, new object[] {cubeCollider});
                    typeof(PressurePlateSwitch).GetField("candidateStartTime", flags).SetValue(plate, Time.time - .2f);
                }
                if (inside) typeof(PressurePlateSwitch).GetMethod("OnTriggerStay", flags).Invoke(plate, new object[] {cubeCollider});
                if (!inside && wasInside)
                {
                    exited = true;
                    typeof(PressurePlateSwitch).GetMethod("OnTriggerExit", flags).Invoke(plate, new object[] {cubeCollider});
                }
                wasInside = inside;
            }
            Check(entered && exited && plate.IsActivated && door.IsOpen,
                (pull ? "Pull" : "Push") + " onto/off authored-size pressure trigger activates and retains latched door state");
            Check(typeof(PressurePlateSwitch).GetField("candidate", flags).GetValue(plate) == null,
                "Leaving pressure zone clears candidate, not latched activation");
            UnityEngine.Object.DestroyImmediate(plateObject); UnityEngine.Object.DestroyImmediate(doorObject);
        }
    }

    private static void TestHud(PlayerToolHolder realHolder, PlayerActionsBehaviour movement, PushableObject cube)
    {
        var root = new GameObject("HudPlayer");
        root.AddComponent<PhotonView>();
        var router = root.AddComponent<GameplayInputRouter>();
        Awake(router);
        var hudOwner = root.AddComponent<PlayerToolHolder>(); Awake(hudOwner);
        var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        canvasObject.transform.SetParent(root.transform, false);
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var board = new GameObject("SmallBoard", typeof(RectTransform));
        board.transform.SetParent(canvasObject.transform, false);
        board.transform.localScale = Vector3.one * .2f;
        var backing = new GameObject("Image", typeof(RectTransform), typeof(Image));
        backing.transform.SetParent(board.transform, false);
        backing.GetComponent<RectTransform>().sizeDelta = new Vector2(237.66f, 99.03f);
        var items = new GameObject("ItemsEquipped", typeof(RectTransform));
        items.transform.SetParent(board.transform, false);
        for (int i = 0; i < 3; i++)
        {
            var slot = new GameObject("Item" + (i+1), typeof(RectTransform), typeof(SpriteRenderer));
            slot.transform.SetParent(items.transform, false);
            slot.transform.localScale = new Vector3(50, 50, 1);
            slot.GetComponent<RectTransform>().sizeDelta = Vector2.one * 1.28f;
            slot.GetComponent<RectTransform>().anchoredPosition = new Vector2(-123 + i*69, -18);
        }
        var hud = root.AddComponent<PlayerToolUI>();
        Awake(hud);
        hud.SetInventory(new[] { ToolType.Sword, ToolType.Jump, ToolType.Radar }, 3, 0);
        Canvas.ForceUpdateCanvases();
        typeof(PlayerToolUI).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(hud, null);
        var overlay = canvasObject.transform.Find("InventoryActionPrompts");
        Check(overlay.childCount == 6, "Five inventory keycaps plus one reusable world keycap");
        Check(overlay.Find("Prompt1/ActionPrompt").GetComponent<Text>().text == "F", "Sword uses actual F binding");
        Check(overlay.Find("Prompt2/Spacebar").gameObject.activeSelf &&
            !overlay.Find("Prompt2/ActionPrompt").gameObject.activeSelf, "Jump uses graphic instead of SPACE text");
        Check(overlay.Find("Prompt3/ActionPrompt").GetComponent<Text>().text == "T", "Radar uses actual T binding");
        var cap1 = overlay.Find("Prompt1").GetComponent<RectTransform>();
        var cap2 = overlay.Find("Prompt2").GetComponent<RectTransform>();
        Check(cap1.localScale == cap2.localScale && cap1.sizeDelta.y == cap2.sizeDelta.y &&
            Mathf.Abs(cap1.anchoredPosition.y - cap2.anchoredPosition.y) < .01f,
            "Letter and spacebar share height and baseline");
        Vector2 original = items.transform.Find("Item1").GetComponent<RectTransform>().anchoredPosition;
        hud.SetInventory(new[] {ToolType.Sword,ToolType.Jump,ToolType.Radar,ToolType.Lamp,ToolType.Backpack},5,0);
        Check(items.transform.Find("Item1").GetComponent<RectTransform>().anchoredPosition == original &&
            items.transform.Find("Item5").gameObject.activeSelf, "Backpack extends right without displacing original slots");
        Check(overlay.Find("Prompt4").gameObject.activeSelf && !overlay.Find("Prompt5").gameObject.activeSelf,
            "Carried Lamp retains binding; passive Backpack has no prompt");
        hud.SetInventory(new[] {ToolType.Jump,ToolType.Sword,ToolType.Radar},3,0);
        Check(overlay.childCount == 6 && !items.transform.Find("Item5").gameObject.activeSelf,
            "Inventory updates reuse keycaps and restore three slots");
        var setDevice = typeof(GameplayInputRouter).GetMethod("SetDevice", BindingFlags.NonPublic | BindingFlags.Instance);
        setDevice.Invoke(router, new object[] {InputDeviceFamily.PlayStation});
        Check(!overlay.Find("Prompt1/Spacebar").gameObject.activeSelf &&
            overlay.Find("Prompt1/ActionPrompt").GetComponent<Text>().text == "×",
            "Controller switch replaces spacebar with configured jump glyph");
        setDevice.Invoke(router, new object[] {InputDeviceFamily.Xbox});
        Check(overlay.Find("Prompt2/ActionPrompt").GetComponent<Text>().text == "X",
            "Xbox sword prompt follows mapped button");
        typeof(GameplayInputRouter).GetField("swordButton", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(router, KeyCode.JoystickButton5);
        Check(router.GetPrompt(GameplayAction.Sword) == "RB", "Remapped button label follows binding, not action name");
        setDevice.Invoke(router, new object[] {InputDeviceFamily.KeyboardMouse});
        Check(overlay.Find("Prompt1/Spacebar").gameObject.activeSelf &&
            overlay.Find("Prompt2/ActionPrompt").GetComponent<Text>().text == "F",
            "Keyboard prompts restore after controller use");
        hud.SetInventory(new[] {ToolType.Sword, ToolType.Jump, ToolType.Glove, ToolType.Lamp, ToolType.Radar}, 5, 0);
        Canvas.ForceUpdateCanvases();
        typeof(PlayerToolUI).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(hud, null);
        for (int slot = 1; slot <= 5; slot++)
            Check(overlay.Find("Prompt" + slot).gameObject.activeSelf, "Carried binding remains visible with no target in slot " + slot);
        Check(overlay.Find("Prompt3/ActionPrompt").GetComponent<Text>().text == "E" &&
            overlay.Find("Prompt4/ActionPrompt").GetComponent<Text>().text == "R", "Unselected Glove and Lamp have permanent E/R labels");
        hud.SetInventory(new[] {ToolType.Backpack, ToolType.DungeonKey, ToolType.None, ToolType.SmallHealthPotion, ToolType.Lamp}, 5, 4);
        Canvas.ForceUpdateCanvases();
        typeof(PlayerToolUI).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(hud, null);
        Check(!overlay.Find("Prompt1").gameObject.activeSelf && !overlay.Find("Prompt2").gameObject.activeSelf &&
            !overlay.Find("Prompt3").gameObject.activeSelf && overlay.Find("Prompt4").gameObject.activeSelf &&
            overlay.Find("Prompt4/ActionPrompt").GetComponent<Text>().text == "G", "Passive/automatic/empty slots stay hidden; carried consumable keeps G");
        TestToggleConflict(realHolder, movement, cube, hud, overlay);
    }

    private static PlayerActionPresentation ConfigurePresentation(GameObject root)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var source = root.GetComponent<SpriteRenderer>();
        if (source == null) source = root.AddComponent<SpriteRenderer>();
        var visual = new GameObject("ActionVisual"); visual.transform.SetParent(root.transform, false);
        var renderer = visual.AddComponent<SpriteRenderer>();
        visual.AddComponent<Animator>();
        var legs = new GameObject("GripFeet"); legs.transform.SetParent(visual.transform, false);
        legs.AddComponent<Animator>();
        var lamp = new GameObject("ActionLamp"); lamp.transform.SetParent(visual.transform, false);
        lamp.transform.localScale = new Vector3(.18f, .18f, 1);
        var lampRenderer = lamp.AddComponent<SpriteRenderer>();
        lampRenderer.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/13.png");
        var pose = root.AddComponent<PlayerActionPresentation>();
        foreach (var pair in new[] {
            new object[] {"sourceRenderer", source}, new object[] {"actionRenderer", renderer},
            new object[] {"gripFeetRenderer", legs.AddComponent<SpriteRenderer>()}, new object[] {"lampRenderer", lampRenderer}})
            typeof(PlayerActionPresentation).GetField((string)pair[0], flags).SetValue(pose, pair[1]);
        string[][] groups = {
            new[] {"idlePoses", "Iddle", "IddleUp", "IddleLeft", "IddleRight"},
            new[] {"swordPoses", "IddleSwordDown", "IddleSwordUp", "IddleSwordLeft", "IddleSwordRight"},
            new[] {"pullSteps", "walkDown", "walkUp", "walkLeft", "walkRight"},
            new[] {"gripPoses", "NaikaReachDown", "NaikaReachUp", "NaikaReachLeft", "NaikaReachRight"}};
        foreach (string[] group in groups)
        {
            AnimationClip[] clips = group.Skip(1).Select(n => AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/NaikaArt/Animation/" + n + ".anim")).ToArray();
            Check(clips.All(c => c != null), "Actual Naika directional clips imported: " + group[0]);
            foreach (var clip in clips)
            {
                var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).First();
                var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                if (keys.Any(k => k.value == null))
                    throw new Exception("Missing actual sprite references in " + clip.name);
                clip.SampleAnimation(renderer.gameObject, .2f);
                Debug.Log("ACTUAL_CLIP " + clip.name + " first=" + keys[0].value.name + " sampled=" + (renderer.sprite != null ? renderer.sprite.name : "NULL"));
            }
            typeof(PlayerActionPresentation).GetField(group[0], flags).SetValue(pose, clips);
        }
        Awake(pose);
        return pose;
    }

    private static void TestToggleConflict(PlayerToolHolder holder, PlayerActionsBehaviour player,
        PushableObject cube, PlayerToolUI hud, Transform overlay)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var pose = ConfigurePresentation(player.gameObject); Awake(player);
        var interactor = player.GetComponent<PlayerInteractor>(); Awake(interactor);
        var router = holder.InputRouter; Awake(router);
        var late = typeof(PlayerToolUI).GetMethod("LateUpdate", flags);
        var poseLate = typeof(PlayerActionPresentation).GetMethod("LateUpdate", flags);
        cube.GetComponent<Rigidbody>().position = new Vector3(0, 0, -6);
        player.Body.position = new Vector3(-1.56f, 1, -6);
        // Use the original simple capsule for the input integration scenarios.
        player.transform.rotation = Quaternion.identity; player.transform.localScale = Vector3.one;
        var capsule = (CapsuleCollider)player.BodyCollider;
        capsule.center = Vector3.zero; capsule.height = 2; capsule.radius = .5f;
        player.ReleaseGrip(); Physics.SyncTransforms();
        var facingField = typeof(PlayerActionsBehaviour).GetField("lastFacingDirection", flags);
        facingField.SetValue(player, Enum.ToObject(facingField.FieldType, 3));
        var parent = new GameObject("ScenePlayerContainer");
        player.transform.SetParent(parent.transform, true);
        // Parenting an interpolated body preserves its render pose, not the
        // pending physics teleport. Complete the fixture placement afterwards.
        player.transform.position = new Vector3(-1.56f, 1, -6);
        player.Body.position = player.transform.position; player.Body.velocity = Vector3.zero;
        hud.BindOwner(holder); // actual HUD must not resolve the scene root
        var torchObject = Box("EligibleTorchBesideCube", player.Body.position + Vector3.forward, Vector3.one * .2f);
        torchObject.GetComponent<BoxCollider>().isTrigger = true;
        torchObject.AddComponent<PhotonView>(); var torch = torchObject.AddComponent<TorchInteractable>(); Awake(torch);
        Physics.SyncTransforms();
        int gloveSlot = holder.FindSlotContainingTool(ToolType.Glove), lampSlot = holder.FindSlotContainingTool(ToolType.Lamp);
        Action refresh = () => {
            hud.SetInventory(Enumerable.Range(0, 5).Select(holder.GetToolAtSlot).ToArray(), 3, holder.SelectedSlotIndex);
            Canvas.ForceUpdateCanvases(); late.Invoke(hud, null);
        };
        holder.TrySelectSlot(lampSlot); refresh();
        // Free use: no target, all four facings, no explicit gesture cancellation.
        torchObject.SetActive(false); Physics.SyncTransforms();
        for (int direction = 0; direction < 4; direction++)
        {
            facingField.SetValue(player, Enum.ToObject(facingField.FieldType, direction));
            Check(interactor.TryInteract(GameplayAction.Lamp) && pose.IsUsingLamp && !torch.IsLit,
                "Free Lamp use without a target facing " + direction);
            poseLate.Invoke(pose, null);
            Check(player.transform.Find("ActionVisual/ActionLamp").GetComponent<SpriteRenderer>().enabled &&
                player.transform.Find("ActionVisual").GetComponent<SpriteRenderer>().sprite.texture.name == "NaikaBow",
                "Free Lamp is attached and sword-free facing " + direction);
            Check(!interactor.TryInteract(GameplayAction.Lamp), "Lamp gesture prevents repeated-action spam");
            holder.TrySelectSlot(gloveSlot);
            Check(!pose.BlocksNewActions, "Glove selection immediately cancels free Lamp pose");
            holder.TrySelectSlot(lampSlot);
        }
        facingField.SetValue(player, Enum.ToObject(facingField.FieldType, 3));
        torchObject.SetActive(true); Physics.SyncTransforms(); refresh();
        Debug.Log("CONTEXT_DIAGNOSTIC selected=" + holder.SelectedTool + " lampSlot=" + lampSlot + " gloveSlot=" + gloveSlot +
            " available=" + interactor.IsItemInteractionAvailable(ToolType.Lamp) + " active=" + overlay.Find("Prompt" + (lampSlot + 1)).gameObject.activeSelf +
            " text=" + overlay.Find("Prompt" + (lampSlot + 1) + "/ActionPrompt").GetComponent<Text>().text +
            " root=" + player.transform.position + " rb=" + player.Body.position + " torch=" + torchObject.transform.position);
        Check(holder.HasToolType(ToolType.Glove) && overlay.Find("Prompt" + (lampSlot + 1)).gameObject.activeSelf &&
            overlay.Find("Prompt" + (lampSlot + 1) + "/ActionPrompt").GetComponent<Text>().text == "R", "Both carried: selected Lamp shows real R keycap under nested player hierarchy");
        Check(!interactor.TryInteract() && !torch.IsLit, "Generic E cannot light the selected Lamp's torch");
        Check(router.GetPrompt(GameplayAction.Radar) == "T" && router.GetPrompt(GameplayAction.Lamp) == "R", "Radar and Lamp use distinct bindings");
        Check(interactor.TryInteract(GameplayAction.Lamp) && torch.IsLit && pose.BlocksNewActions, "Lamp R lights torch and starts success gesture");
        poseLate.Invoke(pose, null);
        Check(player.transform.Find("ActionVisual/ActionLamp").GetComponent<SpriteRenderer>().enabled &&
            player.transform.Find("ActionVisual").GetComponent<SpriteRenderer>().sprite.texture.name == "NaikaBow",
            "Lamp gesture uses weapon-free actual frames and attached torch sprite");
        // No clock advance and no explicit Cancel: selection itself must unlock.
        holder.TrySelectSlot(gloveSlot); refresh();
        Check(!pose.BlocksNewActions && !player.IsActionRecovering && holder.HasToolType(ToolType.Lamp),
            "Immediate Lamp-to-Glove switch clears gesture lock without dropping or waiting");
        typeof(TorchInteractable).GetField("isLit", flags).SetValue(torch, false);
        holder.TrySelectSlot(gloveSlot); refresh();
        Check(holder.HasToolType(ToolType.Lamp) && torch.CanInteract(holder) &&
            overlay.Find("Prompt" + (gloveSlot + 1)).gameObject.activeSelf, "Selected Glove shows E; carried Lamp remains eligible for its separate R action");
        Check(cube.TryMoveGripped(player, Vector3.right, Vector3.right, .02f) == Vector3.zero,
            "Selected Glove without held input cannot move cube");
        Vector3 untouched = cube.GetComponent<Rigidbody>().position;
        typeof(PlayerActionsBehaviour).GetField("touchingPushable", flags).SetValue(player, cube);
        typeof(PlayerActionsBehaviour).GetField("moveVector", flags).SetValue(player, Vector3.right);
        typeof(PlayerActionsBehaviour).GetMethod("FixedUpdate", flags).Invoke(player, null); Physics.Simulate(.02f);
        Check(cube.GetComponent<Rigidbody>().position == untouched, "Walking into cube has no automatic push path");
        Check(interactor.TryInteract(GameplayAction.Lamp) && torch.IsLit, "Explicit R lights torch while Glove is selected");
        typeof(TorchInteractable).GetField("isLit", flags).SetValue(torch, false);
        Check(!interactor.TryInteract() && !player.IsGripping, "E press alone no longer toggles grip");
        interactor.UpdateGloveHold(true);
        Check(player.IsGripping && !torch.IsLit, "Held Glove action grabs without lighting carried Lamp's nearby torch");
        typeof(PlayerActionsBehaviour).GetMethod("Update", flags).Invoke(player, null);
        Check(player.IsGripping, "Held Glove state retains grip");
        foreach (Vector3 direction in new[] {Vector3.right, Vector3.left, Vector3.forward, Vector3.back})
        {
            Vector3 offset = player.Body.position - cube.GetComponent<Rigidbody>().position;
            Check(cube.TryMoveGripped(player, direction, Vector3.right, .02f).sqrMagnitude > 0, "Held grip accepts coherent direction " + direction);
            Physics.Simulate(.02f);
            Vector3 changed = player.Body.position - cube.GetComponent<Rigidbody>().position - offset; changed.y = 0;
            Check(changed.magnitude < .004f, "Lateral/push/pull preserves pair contact offset " + direction);
        }
        var wall = Box("BlockingGripWall", player.Body.position + Vector3.left * .99f, new Vector3(1, 3, 3)); Physics.SyncTransforms();
        Check(cube.TryMoveGripped(player, Vector3.left, Vector3.right, .02f) == Vector3.zero && player.IsGripping,
            "Blocked movement retains held grip");
        UnityEngine.Object.DestroyImmediate(wall); Physics.SyncTransforms();
        Check(cube.TryMoveGripped(player, Vector3.right, Vector3.right, .02f).sqrMagnitude > 0, "Different direction works after blocked attempt");
        Physics.Simulate(.02f); refresh();
        interactor.UpdateGloveHold(false);
        Check(overlay.Find("Prompt" + (gloveSlot + 1)).gameObject.activeSelf && !player.IsGripping && !torch.IsLit &&
            cube.TryMoveGripped(player, Vector3.right, Vector3.right, .02f) == Vector3.zero,
            "Releasing E immediately releases grip and forbids further cube movement");
        pose.Cancel();
        interactor.UpdateGloveHold(true);
        Check(player.IsGripping, "Holding again can reacquire after release");
        holder.TrySelectSlot(lampSlot); refresh();
        Check(player.IsGripping && !interactor.TryInteract(GameplayAction.Lamp), "Selection does not release held grip; Lamp waits for E release");
        interactor.UpdateGloveHold(false);
        Check(interactor.TryInteract(GameplayAction.Lamp) && torch.IsLit, "R works after E release with Lamp still selected");
        interactor.UpdateGloveHold(true);
        Check(player.IsGripping && !pose.IsUsingLamp && holder.SelectedTool == ToolType.Lamp, "E interrupts Lamp gesture without changing selection");
        pose.Cancel(); holder.TrySelectSlot(gloveSlot);
        interactor.UpdateGloveHold(false);
        typeof(GameplayInputRouter).GetMethod("SetDevice", flags).Invoke(router, new object[] {InputDeviceFamily.Xbox});
        Check(router.GetPrompt(GameplayAction.Glove) == "B" && router.GetPrompt(GameplayAction.Lamp) == "Y", "Separate Xbox Glove/Lamp bindings");
        typeof(GameplayInputRouter).GetMethod("SetDevice", flags).Invoke(router, new object[] {InputDeviceFamily.PlayStation});
        Check(router.GetPrompt(GameplayAction.Glove) == "○" && router.GetPrompt(GameplayAction.Lamp) == "△", "Separate PlayStation Glove/Lamp bindings");
        typeof(GameplayInputRouter).GetMethod("SetDevice", flags).Invoke(router, new object[] {InputDeviceFamily.KeyboardMouse});
        TestWorldPrompts(holder, player, cube, hud, overlay, torch);
        UnityEngine.Object.DestroyImmediate(torchObject);
        player.transform.SetParent(null, true); UnityEngine.Object.DestroyImmediate(parent);
        // Restore production collider before the real floor-section regression.
        capsule.radius = .13080782f; capsule.height = .42652065f;
        capsule.center = new Vector3(-.003880769f, -.07123491f, .14473765f);
        player.transform.rotation = Quaternion.Euler(59.44f, 0, 0); player.transform.localScale = new Vector3(4, 4, 1);
        Physics.SyncTransforms();
    }

    private static void TestWorldPrompts(PlayerToolHolder holder, PlayerActionsBehaviour player,
        PushableObject cube, PlayerToolUI hud, Transform overlay, TorchInteractable torch)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var interactor = player.GetComponent<PlayerInteractor>();
        var late = typeof(PlayerToolUI).GetMethod("LateUpdate", flags);
        int lampSlot = holder.FindSlotContainingTool(ToolType.Lamp), gloveSlot = holder.FindSlotContainingTool(ToolType.Glove);
        var cameraObject = new GameObject("PromptCamera"); var camera = cameraObject.AddComponent<Camera>();
        camera.transform.position = player.Body.position + new Vector3(0, 7, -8);
        camera.transform.LookAt(player.Body.position); player.camera = camera;
        Action refresh = () => { Canvas.ForceUpdateCanvases(); late.Invoke(hud, null); };
        holder.TrySelectSlot(lampSlot); interactor.UpdateGloveHold(false); refresh();
        Vector3 nearPosition = player.Body.position;
        player.Body.position = nearPosition + Vector3.left * 8; Physics.SyncTransforms(); refresh();
        Check(!interactor.TryGetWorldPrompt(out _, out _), "Leaving cube range hides prompt without reselection");
        player.Body.position = nearPosition; Physics.SyncTransforms(); refresh();
        Check(interactor.TryGetWorldPrompt(out Component target, out GameplayAction action) && target == cube && action == GameplayAction.Glove,
            "World cube prompt and grip use the same target");
        Check(overlay.Find("WorldActionPrompt").gameObject.activeSelf &&
            overlay.Find("WorldActionPrompt/ActionPrompt").GetComponent<Text>().text == "E", "Projected cube keycap displays E");
        interactor.UpdateGloveHold(true); refresh();
        Check(player.IsGripping && !overlay.Find("WorldActionPrompt").gameObject.activeSelf &&
            overlay.Find("Prompt" + (gloveSlot + 1)).gameObject.activeSelf, "Grip hides WORLD E but keeps inventory E");
        interactor.UpdateGloveHold(false); refresh();
        Check(overlay.Find("WorldActionPrompt").gameObject.activeSelf, "Release restores world E without reselecting Glove");
        holder.TrySelectSlot(lampSlot);
        cube.gameObject.SetActive(false); Physics.SyncTransforms();
        typeof(TorchInteractable).GetField("isLit", flags).SetValue(torch, false); refresh();
        Check(interactor.TryGetWorldPrompt(out target, out action) && target == torch && action == GameplayAction.Lamp &&
            overlay.Find("WorldActionPrompt/ActionPrompt").GetComponent<Text>().text == "R", "Selected Lamp world prompt displays R");
        typeof(TorchInteractable).GetField("isLit", flags).SetValue(torch, true); refresh();
        Check(!interactor.TryGetWorldPrompt(out target, out action) && !overlay.Find("WorldActionPrompt").gameObject.activeSelf,
            "Lit torch and unavailable cube hide world keycap");
        var pose = player.GetComponent<PlayerActionPresentation>();
        Check(interactor.TryInteract(GameplayAction.Lamp) && pose.IsUsingLamp && torch.IsLit && !torch.CanInteract(holder),
            "Lit torch allows free gesture without another ignition target");
        holder.TrySelectSlot(gloveSlot); holder.TrySelectSlot(lampSlot);

        var chestObject = Box("PromptChest", player.Body.position + Vector3.back * .6f, Vector3.one * .3f);
        chestObject.GetComponent<BoxCollider>().isTrigger = true; chestObject.AddComponent<PhotonView>();
        var chest = chestObject.AddComponent<ChestInteractable>(); Awake(chest);
        typeof(ChestInteractable).GetField("rewardType", flags).SetValue(chest, ToolType.Glove);
        cube.gameObject.SetActive(true); Physics.SyncTransforms(); refresh();
        Check(interactor.TryGetWorldPrompt(out target, out action) && target == cube && !interactor.TryInteract() && !chest.IsOpen,
            "Eligible cube deterministically reserves E over overlapping chest while Lamp selected");
        interactor.UpdateGloveHold(true);
        Check(player.IsGripping && !interactor.TryInteract() && !chest.IsOpen, "Held cube never opens overlapping chest");
        interactor.UpdateGloveHold(false); cube.gameObject.SetActive(false);
        Physics.SyncTransforms(); refresh();
        Check(interactor.TryGetWorldPrompt(out target, out action) && target == chest && action == GameplayAction.Interact &&
            overlay.Find("WorldActionPrompt/ActionPrompt").GetComponent<Text>().text == "E", "Closed nearby chest advertises E");
        int count = holder.ItemCount;
        Check(interactor.TryInteract() && chest.IsOpen && !interactor.TryInteract() && holder.ItemCount == count,
            "Chest E dispatch opens once and leaves reward in world");
        refresh();
        Check(!overlay.Find("WorldActionPrompt").gameObject.activeSelf, "Open chest hides keycap");
        typeof(ChestInteractable).GetField("isOpen", flags).SetValue(chest, false);
        typeof(ChestInteractable).GetField("claimCommitted", flags).SetValue(chest, false);
        chestObject.transform.position += Vector3.back * 10; Physics.SyncTransforms(); refresh();
        Check(!interactor.TryGetWorldPrompt(out target, out action), "Out-of-range chest has no prompt");
        Check(overlay.GetComponentsInChildren<RectTransform>(true).Count(t => t.name == "WorldActionPrompt") == 1,
            "Target changes reuse exactly one world keycap");
        UnityEngine.Object.DestroyImmediate(chestObject);
        cube.gameObject.SetActive(true); Physics.SyncTransforms();
        player.camera = null; UnityEngine.Object.DestroyImmediate(cameraObject);
        holder.TrySelectSlot(gloveSlot);
    }

    public static void VerifyBindings()
    {
        try
        {
            var actor = new GameObject("BindingCheck"); actor.AddComponent<PhotonView>();
            var router = actor.AddComponent<GameplayInputRouter>(); Awake(router);
            var setDevice = typeof(GameplayInputRouter).GetMethod("SetDevice", BindingFlags.NonPublic | BindingFlags.Instance);
            var actions = new[] {GameplayAction.Sword, GameplayAction.Jump, GameplayAction.Glove,
                GameplayAction.Lamp, GameplayAction.Radar, GameplayAction.UseSelectedConsumable};
            var families = new[] {InputDeviceFamily.KeyboardMouse, InputDeviceFamily.Xbox, InputDeviceFamily.PlayStation};
            var labels = new[] {new[] {"F", "SPACE", "E", "R", "T", "G"},
                new[] {"X", "A", "B", "Y", "VIEW", "RS"}, new[] {"□", "×", "○", "△", "SHARE", "R3"}};
            for (int device = 0; device < families.Length; device++)
            {
                setDevice.Invoke(router, new object[] {families[device]});
                for (int i = 0; i < actions.Length; i++)
                    Check(router.GetPrompt(actions[i]) == labels[device][i], families[device] + " binding " + actions[i]);
                Check(router.UsesSpacebar(GameplayAction.Jump) == (device == 0), "Space rendered as graphic only on keyboard");
            }
            UnityEngine.Object.DestroyImmediate(actor);
            Debug.Log("UNOTH_BINDINGS_TESTS_PASS " + passed); EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    public static void VerifyJumpTrajectories()
    {
        bool simulation = Physics.autoSimulation;
        try
        {
            Physics.autoSimulation = false;
            float normal = MeasureJump("open", false);
            foreach (string layout in new[] {"cube", "parallel", "two", "selected", "held", "released", "wall"})
                Check(Mathf.Abs(MeasureJump(layout, false) - normal) < .03f, "Normal jump height preserved: " + layout);
            Check(MeasureJump("overhead", false) < normal * .6f, "Real overhead obstruction still limits jump");
            Physics.autoSimulation = simulation;
            Debug.Log("UNOTH_JUMP_TESTS_PASS " + passed); EditorApplication.Exit(0);
        }
        catch (Exception e) { Physics.autoSimulation = simulation; Debug.LogException(e); EditorApplication.Exit(1); }
    }

    public static void DiagnoseJumpContacts()
    {
        bool simulation = Physics.autoSimulation;
        try
        {
            Physics.autoSimulation = false;
            foreach (bool slippery in new[] {false, true})
            foreach (string layout in new[] {"open", "cube", "parallel", "two", "wall", "overhead"})
                MeasureJump(layout, slippery);
            Physics.autoSimulation = simulation;
            Debug.Log("UNOTH_JUMP_DIAGNOSTICS_DONE"); EditorApplication.Exit(0);
        }
        catch (Exception e) { Physics.autoSimulation = simulation; Debug.LogException(e); EditorApplication.Exit(1); }
    }

    private static float lastHorizontal, lastLandingHeight;
    private static void RunTraversal(bool verify)
    {
        bool simulation = Physics.autoSimulation;
        try
        {
            Physics.autoSimulation = false;
            float openPeak = 0f;
            foreach (string layout in new[] {"open", "neutralRight", "neutralLeft", "neutralUp", "neutralDown", "neutralReleased", "brake", "reverse", "reverseZ", "cube", "tallLeft", "tallUp", "tallDown", "nearTooTall", "ontoRight", "ontoLeft", "ontoUp", "ontoDown", "ontoStanding", "ontoBetween", "parallel", "ontoReleased", "wall", "overhead"})
            {
                float peak = MeasureJump(layout, false);
                if (layout == "open") openPeak = peak;
                if (!verify) continue;
                if (layout != "overhead") Check(Mathf.Abs(peak - openPeak) < .01f, "No wall climbing or side-induced height loss: " + layout);
                if (layout.StartsWith("neutral") || layout == "ontoStanding")
                    Check(Mathf.Abs(lastHorizontal) < (layout == "ontoStanding" ? .01f : .001f) && Mathf.Abs(lastLandingHeight) < .01f, "Neutral jump has no automatic planar launch: " + layout);
                if (layout.StartsWith("onto") && layout != "ontoStanding")
                    Check(lastHorizontal > .55f && Mathf.Abs(lastLandingHeight - 1f) < .08f,
                        "Traverses reachable top and lands without teleport: " + layout);
                if (layout == "open") Check(lastHorizontal > 2f && peak > 1.5f, "Open jump keeps normal travel and height");
                if (layout == "cube" || layout == "wall" || layout.StartsWith("tall") || layout == "nearTooTall")
                    Check(lastHorizontal < .2f && Mathf.Abs(lastLandingHeight) < .02f, "Too-tall obstacle remains solid: " + layout);
                if (layout == "overhead") Check(peak < 1f, "Ceiling remains solid");
            }
            Physics.autoSimulation = simulation;
            Debug.Log("UNOTH_TRAVERSAL_" + (verify ? "PASS " : "DIAGNOSED ") + passed); EditorApplication.Exit(0);
        }
        catch (Exception e) { Physics.autoSimulation = simulation; Debug.LogException(e); EditorApplication.Exit(1); }
    }
    public static void DiagnoseTraversal() => RunTraversal(false);
    public static void VerifyTraversal() => RunTraversal(true);

    private static float MeasureJump(string layout, bool slippery)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var floor = Box("TrajectoryFloor", new Vector3(0, -.5f, 0), new Vector3(30, 1, 30));
        var actor = new GameObject("TrajectoryPlayer"); actor.AddComponent<PhotonView>();
        actor.transform.rotation = Quaternion.Euler(59.44f, 0, 0); actor.transform.localScale = new Vector3(4, 4, 1);
        var capsule = actor.AddComponent<CapsuleCollider>();
        capsule.radius = .13080782f; capsule.height = .42652065f;
        capsule.center = new Vector3(-.003880769f, -.07123491f, .14473765f);
        var rb = actor.AddComponent<Rigidbody>(); rb.constraints = RigidbodyConstraints.FreezeRotation;
        actor.transform.position = Vector3.up * -PlanarCollisionProbe.PhysicsBounds(capsule).min.y;
        rb.position = actor.transform.position;
        var movement = actor.AddComponent<PlayerActionsBehaviour>(); Awake(movement);
        var holder = actor.AddComponent<PlayerToolHolder>(); Awake(holder);
        var feather = CreatePickup(ToolType.Jump, holder); feather.MasterTryAssignToHolder(holder);
        var jump = actor.AddComponent<PlayerJumpAbility>(); Awake(jump);
        typeof(PlayerJumpAbility).GetField("jumpHeight", flags).SetValue(jump, 1.6f);
        var facing = typeof(PlayerActionsBehaviour).GetField("lastFacingDirection", flags);
        Vector3 travel = layout.EndsWith("Left") ? Vector3.left : layout.EndsWith("Up") || layout == "parallel" || layout == "reverseZ" ? Vector3.forward :
            layout.EndsWith("Down") ? Vector3.back : Vector3.right;
        facing.SetValue(movement, Enum.ToObject(facing.FieldType, travel.x < -.5f ? 2 : travel.x > .5f ? 3 : travel.z > 0 ? 1 : 0));
        bool neutral = layout.StartsWith("neutral") || layout == "ontoStanding";
        var moveInput = typeof(PlayerActionsBehaviour).GetField("moveVector", flags);
        moveInput.SetValue(movement, neutral ? Vector3.zero : travel);
        if (layout == "neutralReleased") { moveInput.SetValue(movement, travel); movement.ReadMovementInput(); }
        var obstacles = new List<GameObject>();
        Bounds body = PlanarCollisionProbe.PhysicsBounds(capsule);
        bool reachable = layout.StartsWith("onto");
        bool hasObstacle = layout != "open" && !layout.StartsWith("neutral") && layout != "brake" && !layout.StartsWith("reverse");
        if (hasObstacle)
        {
            Vector3 normal = reachable || layout.StartsWith("tall") ? travel : Vector3.right;
            float extent = Mathf.Abs(normal.x) > .5f ? body.extents.x : body.extents.z;
            float obstacleHeight = reachable ? 1f : layout == "nearTooTall" ? 1.6f : 2f;
            Vector3 center = body.center + normal * (extent + 1.005f); center.y = obstacleHeight * .5f;
            obstacles.Add(Box("TrajectoryObstacle", center, new Vector3(2, obstacleHeight, 2)));
        }
        if (layout == "ontoBetween") obstacles.Add(Box("CorridorCube", new Vector3(body.min.x - 1.005f, .5f, body.center.z), new Vector3(2, 1, 2)));
        if (obstacles.Count > 0 && layout != "overhead" && layout != "wall")
        { obstacles[0].AddComponent<PhotonView>(); obstacles[0].AddComponent<Rigidbody>(); Awake(obstacles[0].AddComponent<PushableObject>()); }
        if (layout == "two") obstacles.Add(Box("SecondCube", new Vector3(body.min.x - 1.015f, 1, body.center.z), new Vector3(2, 2, 4)));
        if (layout == "wall") obstacles[0].GetComponent<BoxCollider>().size = new Vector3(2, 8, 4);
        if (layout == "overhead") obstacles.Add(Box("Ceiling", new Vector3(0, body.max.y + .65f, 0), new Vector3(10, .2f, 10)));
        PhysicMaterial material = null;
        if (slippery)
        {
            material = new PhysicMaterial("DiagnosticNoFriction") {dynamicFriction = 0, staticFriction = 0, frictionCombine = PhysicMaterialCombine.Minimum};
            capsule.sharedMaterial = material;
        }
        Physics.SyncTransforms();
        ToolPickup glove = null;
        if (layout == "selected" || layout == "held" || layout == "released" || layout == "ontoReleased")
        {
            glove = CreatePickup(ToolType.Glove, holder); glove.MasterTryAssignToHolder(holder);
            holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Glove));
            if (layout != "selected")
            {
                BeginGripFixture(movement, Vector3.right);
                if (layout == "released" || layout == "ontoReleased") actor.GetComponent<PlayerInteractor>().UpdateGloveHold(false);
            }
        }
        PhysicMaterial originalContact = capsule.sharedMaterial;
        if (!jump.TryJump()) throw new Exception("Trajectory jump did not start " + layout);
        Check(!movement.IsGripping, "Jump releases any grip before launch: " + layout);
        Vector3 startPosition = rb.position;
        float start = rb.position.y, peak = 0, peakTime = 0;
        var update = typeof(PlayerJumpAbility).GetMethod("FixedUpdate", flags);
        bool gainedUpwardVelocity = false;
        Vector3 beforeSteer = Vector3.zero, afterSteer = Vector3.zero;
        for (int i = 0; i < 80; i++)
        {
            // Simulate the held direction supplied by movement Update during
            // the jump lock; standing jumps deliberately retain no input.
            Vector3 input = neutral || (layout == "brake" && i >= 15) ? Vector3.zero :
                layout.StartsWith("reverse") && i >= 15 ? -travel : travel;
            moveInput.SetValue(movement, input);
            float previousUpward = rb.velocity.y;
            update.Invoke(jump, null); Physics.Simulate(.02f);
            if (i == 14) beforeSteer = rb.position;
            if (i == 29) afterSteer = rb.position;
            if (previousUpward > .1f && rb.velocity.y > previousUpward + .001f) gainedUpwardVelocity = true;
            float height = rb.position.y - start;
            if (height > peak) { peak = height; peakTime = (i + 1) * .02f; }
        }
        lastHorizontal = Vector3.Dot(rb.position - startPosition, travel);
        lastLandingHeight = rb.position.y - start;
        Debug.Log("JUMP_XZ layout=" + layout + " travel=" + lastHorizontal + " landedHeight=" + lastLandingHeight);
        if (layout == "brake" || layout.StartsWith("reverse"))
        {
            float segment = Vector3.Dot(afterSteer - beforeSteer, travel);
            Debug.Log("AIR_STEER layout=" + layout + " segment=" + segment);
            Check(layout == "brake" ? Mathf.Abs(segment) < .001f : segment < -.5f, "Current input brakes/reverses midair: " + layout);
        }
        Debug.Log("JUMP_TRAJECTORY layout=" + layout + " slippery=" + slippery + " peak=" + peak + " apexTime=" + peakTime + " locked=" + movement.IsMovementLocked);
        Check(!movement.IsMovementLocked && !jump.IsJumping, "Trajectory ends without stale locks: " + layout);
        Check(!gainedUpwardVelocity, "Contact never adds upward velocity during ascent: " + layout);
        Check(capsule.sharedMaterial == originalContact, "Landing restores original contact material: " + layout);
        if (hasObstacle && !reachable && layout != "parallel" && !layout.StartsWith("tall"))
            Check(PlanarCollisionProbe.PhysicsBounds(capsule).max.x < obstacles[0].GetComponent<Collider>().bounds.min.x + .03f, "Side obstacle remains solid: " + layout);
        if (glove != null) UnityEngine.Object.DestroyImmediate(glove.gameObject);
        UnityEngine.Object.DestroyImmediate(actor); UnityEngine.Object.DestroyImmediate(feather.gameObject);
        UnityEngine.Object.DestroyImmediate(floor);
        foreach (var obstacle in obstacles) UnityEngine.Object.DestroyImmediate(obstacle);
        if (material != null) UnityEngine.Object.DestroyImmediate(material);
        return peak;
    }

    // Focused continuation checks: no rerun of the already-passing full suite.
    // Competing ownership is simulated lease state, not live Photon transport.
    public static void VerifyReleaseAndRender()
        => RunReleaseChecks(true);

    public static void VerifyRelease()
        => RunReleaseChecks(false);

    private static void RunReleaseChecks(bool render)
    {
        try
        {
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var cubeObject = Box("ReleaseCube", Vector3.zero, Vector3.one * 2);
            cubeObject.GetComponent<BoxCollider>().center = Vector3.up;
            cubeObject.AddComponent<Rigidbody>(); cubeObject.AddComponent<PhotonView>();
            var cube = cubeObject.AddComponent<PushableObject>(); Awake(cube);
            var actor = new GameObject("ReleasePlayer");
            actor.transform.position = new Vector3(-1.56f, 1, 0);
            var capsule = actor.AddComponent<CapsuleCollider>(); capsule.height = 2; capsule.radius = .5f;
            actor.AddComponent<Rigidbody>().useGravity = false; actor.AddComponent<PhotonView>();
            var player = actor.AddComponent<PlayerActionsBehaviour>(); Awake(player);
            var holder = actor.AddComponent<PlayerToolHolder>(); Awake(holder);
            var glove = CreatePickup(ToolType.Glove, holder);
            Check(glove.MasterTryAssignToHolder(holder), "Release fixture has a real selected Glove");
            Physics.SyncTransforms();
            foreach (var reason in new[] {PlayerMovementLockReason.Stunned, PlayerMovementLockReason.Webbed, PlayerMovementLockReason.Dead})
            {
                BeginGripFixture(player, Vector3.right);
                player.SetMovementLock(reason, true);
                Check(!player.IsGripping && !player.CanManipulate, "Active grip releases on " + reason);
                player.SetMovementLock(reason, false);
            }
            BeginGripFixture(player, Vector3.right);
            player.OnDisconnected(Photon.Realtime.DisconnectCause.DisconnectByClientLogic);
            Check(!player.IsGripping, "Disconnect releases an actively held cube");
            BeginGripFixture(player, Vector3.right);
            typeof(PushableObject).GetField("controllingActor", flags).SetValue(cube, 2);
            typeof(PushableObject).GetField("controllingPlayerId", flags).SetValue(cube, 999);
            typeof(PushableObject).GetField("leaseUntil", flags).SetValue(cube, Time.timeAsDouble + 10d);
            typeof(PlayerActionsBehaviour).GetMethod("Update", flags).Invoke(player, null);
            Check(!player.IsGripping, "Competing lease releases grip before further movement (simulated state)");
            cube.OnMasterClientSwitched(null);
            BeginGripFixture(player, Vector3.right);
            typeof(PlayerActionsBehaviour).GetField("gripRequestedAt", flags).SetValue(player, Time.time - 2f);
            typeof(PlayerActionsBehaviour).GetMethod("Update", flags).Invoke(player, null);
            Check(!player.IsGripping, "Unanswered authority request times out instead of sticking grip");
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(cubeObject);
            UnityEngine.Object.DestroyImmediate(glove.gameObject);
            Debug.Log("UNOTH_RELEASE_CHECKS_PASS " + passed);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); return; }
        if (render) RenderVisuals(); else EditorApplication.Exit(0);
    }

    // Optional isolated render, with a real graphics device (omit -nographics).
    // This is visual QA of imported Naika art, not an Orgate playthrough.
    public static void RenderVisuals()
    {
        try
        {
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var late = typeof(PlayerActionPresentation).GetMethod("LateUpdate", flags);
            var material = new Material(Shader.Find("Sprites/Default"));
            string[] labels = {"Jump 0", "Jump 25%", "Jump 50%", "Jump 75%", "Push", "Pull", "Blocked", "Lamp"};
            Vector3[] directions = {Vector3.back, Vector3.forward, Vector3.left, Vector3.right};
            for (int row = 0; row < 4; row++)
            for (int col = 0; col < labels.Length; col++)
            {
                var actor = new GameObject("Preview_" + row + "_" + col); actor.AddComponent<PhotonView>();
                actor.transform.position = new Vector3(col * 1.3f, -row * 1.6f, 0);
                actor.transform.localScale = Vector3.one * 2f;
                var holder = actor.AddComponent<PlayerToolHolder>(); Awake(holder);
                var lamp = CreatePickup(ToolType.Lamp, holder); lamp.MasterTryAssignToHolder(holder);
                var pose = ConfigurePresentation(actor);
                if (col < 4) pose.BeginJump(directions[row], 1f);
                else if (col == 7) pose.BeginLampUse(directions[row]);
                else pose.SetGrip(directions[row], col == 6 ? 0f : .8f, col == 5 ? -1f : 1f);
                float elapsed = col < 4 ? col * .25f : col == 7 ? .2f : .3f;
                typeof(PlayerActionPresentation).GetField("startedAt", flags).SetValue(pose, Time.time - elapsed);
                typeof(PlayerActionPresentation).GetField("stride", flags).SetValue(pose, .25f);
                late.Invoke(pose, null);
                foreach (var sprite in actor.GetComponentsInChildren<SpriteRenderer>(true)) sprite.sharedMaterial = material;
                var label = new GameObject("Label");
                label.transform.position = actor.transform.position + Vector3.up * .75f;
                var text = label.AddComponent<TextMesh>(); text.text = labels[col]; text.fontSize = 32;
                text.characterSize = .065f; text.anchor = TextAnchor.MiddleCenter; text.color = Color.white;
            }
            var camera = new GameObject("PreviewCamera").AddComponent<Camera>();
            camera.transform.position = new Vector3(4.55f, -2.15f, -10);
            camera.orthographic = true; camera.orthographicSize = 3.35f;
            camera.backgroundColor = new Color(.12f, .14f, .18f); camera.clearFlags = CameraClearFlags.SolidColor;
            var target = new RenderTexture(1600, 900, 24); camera.targetTexture = target; camera.Render();
            RenderTexture.active = target;
            var result = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            result.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); result.Apply();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../DirectionalPresentation.png"));
            File.WriteAllBytes(path, result.EncodeToPNG());
            Debug.Log("UNOTH_VISUAL_PREVIEW " + path);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
