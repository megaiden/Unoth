#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unoth.DemoGameplay.Dungeon;
using Unoth.DemoGameplay.Interactables;

/// <summary>
/// One-time scene installer. Never edits shared ZerinLabs FBX assets or other wall_box instances.
/// Open Orgate scene, then choose UNOTH / Install Orgate Pit Elevator.
/// Running again updates the same setup rather than creating duplicates.
/// </summary>
public static class InstallUnothPitElevator
{
    private const string ScenePath = "Assets/Scenes/Multiplayer/Orgate.unity";
    private const string LeverMeshDirectory = "Assets/ZerinLabs_enviroKit_RetroBundleDungeons/Meshes/Meshes_sewers/";
    private const string SoundPath = "Assets/Audio/SFX/UNOTH_Stone_Lever_Activate.wav";

    [MenuItem("UNOTH/Install Orgate Pit Elevator")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != ScenePath)
        {
            EditorUtility.DisplayDialog("UNOTH Pit Elevator",
                "Open Assets/Scenes/Multiplayer/Orgate.unity first, save your existing changes, then run this menu again.", "OK");
            return;
        }
        GameObject platform = FindSceneObject(scene, "wall_box (12)", new Vector3(-42.001f, -2.005f, 28.7f));
        GameObject leverObject = FindSceneObject(scene, "deco_lever_C (3)", new Vector3(-37.19f, .02f, 21.59f));
        if (platform == null || leverObject == null)
        {
            EditorUtility.DisplayDialog("UNOTH Pit Elevator",
                "Could not identify the original wall_box (12) and deco_lever_C (3) with their original LOCAL coordinates. No changes were made.", "OK");
            return;
        }
        GameObject meshA = AssetDatabase.LoadAssetAtPath<GameObject>(LeverMeshDirectory + "deco_sewers_lever_A.FBX");
        GameObject meshB = AssetDatabase.LoadAssetAtPath<GameObject>(LeverMeshDirectory + "deco_sewers_lever_B.FBX");
        AudioClip audio = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPath);
        if (meshA == null || meshB == null || audio == null)
        {
            EditorUtility.DisplayDialog("UNOTH Pit Elevator",
                "Lever A/B FBX or switch WAV not found. Confirm you copied ALL patch files and that the original ZerinLabs meshes are still installed.", "OK");
            return;
        }
        int interactableLayer = LayerMask.NameToLayer("Interactable");
        if (interactableLayer < 0)
        {
            EditorUtility.DisplayDialog("UNOTH Pit Elevator", "Missing existing 'Interactable' layer. Aborted.", "OK");
            return;
        }

        Undo.RecordObject(platform.transform, "Configure UNOTH elevator");
        Transform top = FindOrCreatePoint(platform.transform.parent, "ElevatorTopPoint_WestPit01");
        Transform bottom = FindOrCreatePoint(platform.transform.parent, "ElevatorBottomPoint_WestPit01");
        top.localPosition = new Vector3(-42.001f, -2.005f, 28.7f);
        bottom.localPosition = new Vector3(-42.001f, -5.996f, 28.7f);
        top.localRotation = platform.transform.localRotation;
        bottom.localRotation = platform.transform.localRotation;
        top.localScale = bottom.localScale = Vector3.one;

        MeshFilter visual = platform.GetComponent<MeshFilter>();
        if (visual == null || visual.sharedMesh == null)
            throw new InvalidOperationException("Selected wall_box (12) has no MeshFilter mesh.");
        MeshCollider oldMesh = platform.GetComponent<MeshCollider>();
        if (oldMesh != null) { Undo.RecordObject(oldMesh, "Disable old static elevator collider"); oldMesh.enabled = false; }
        BoxCollider support = platform.GetComponent<BoxCollider>();
        if (support == null) support = Undo.AddComponent<BoxCollider>(platform);
        support.center = visual.sharedMesh.bounds.center;
        support.size = visual.sharedMesh.bounds.size;
        support.isTrigger = false;

        Rigidbody body = platform.GetComponent<Rigidbody>();
        if (body == null) body = Undo.AddComponent<Rigidbody>(platform);
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.constraints = RigidbodyConstraints.FreezeRotation;

        DungeonPitElevator controller = platform.GetComponent<DungeonPitElevator>();
        if (controller == null) controller = Undo.AddComponent<DungeonPitElevator>(platform);
        // Retain existing scene object names so unrelated lookup code and references survive.
        // The lever remains a static scene object; unlike the moving box, no Rigidbody is required.
        leverObject.layer = interactableLayer;
        MeshRenderer existingPoseC = leverObject.GetComponent<MeshRenderer>();
        if (existingPoseC == null) throw new InvalidOperationException("Original lever C has no MeshRenderer.");
        MeshCollider leverMeshCollider = leverObject.GetComponent<MeshCollider>();
        if (leverMeshCollider != null) { Undo.RecordObject(leverMeshCollider, "Disable C decorative mesh collider"); leverMeshCollider.enabled = false; }
        SphereCollider leverTrigger = leverObject.GetComponent<SphereCollider>();
        if (leverTrigger == null) leverTrigger = Undo.AddComponent<SphereCollider>(leverObject);
        leverTrigger.center = new Vector3(0, .35f, 0);
        leverTrigger.radius = .62f;
        leverTrigger.isTrigger = true;

        MeshRenderer poseA = FindOrCreatePose(leverObject.transform, "LeverPose_A", meshA, existingPoseC.sharedMaterials);
        MeshRenderer poseB = FindOrCreatePose(leverObject.transform, "LeverPose_B", meshB, existingPoseC.sharedMaterials);
        AudioSource source = leverObject.GetComponent<AudioSource>();
        if (source == null) source = Undo.AddComponent<AudioSource>(leverObject);
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 1f;
        source.minDistance = 2f;
        source.maxDistance = 18f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.volume = .7f;
        source.clip = audio;

        DungeonElevatorLever lever = leverObject.GetComponent<DungeonElevatorLever>();
        if (lever == null) lever = Undo.AddComponent<DungeonElevatorLever>(leverObject);
        lever.Configure(controller, poseA, poseB, existingPoseC, source, audio);
        controller.Configure(body, top, bottom, lever, "WestPit01");
        lever.SetPose(0);

        EditorUtility.SetDirty(top); EditorUtility.SetDirty(bottom);
        EditorUtility.SetDirty(platform); EditorUtility.SetDirty(leverObject);
        EditorUtility.SetDirty(controller); EditorUtility.SetDirty(lever);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = platform;
        Debug.Log("UNOTH: Orgate elevator installed. Starts TOP, then cycles down/up automatically after the E lever is activated. Saved Orgate scene.");
        EditorUtility.DisplayDialog("UNOTH Pit Elevator",
            "Installed in Orgate and saved. Starts TOP. E activates A->B->C; then the platform cycles down and up automatically. NEXT: test actual Play Mode rider support, docking clearances and Photon with two clients.", "OK");
    }

    [MenuItem("UNOTH/Validate Orgate Pit Elevator Setup")]
    public static void Validate()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            Debug.LogError("UNOTH elevator validation: open Orgate scene first.");
            return;
        }
        GameObject platform = FindSceneObject(scene, "wall_box (12)",
            new Vector3(-42.001f, -2.005f, 28.7f));
        GameObject lever = FindSceneObject(scene, "deco_lever_C (3)",
            new Vector3(-37.19f, .02f, 21.59f));
        if (platform == null || lever == null)
        {
            Debug.LogError("UNOTH elevator validation: scene installer did not complete.");
            return;
        }
        var component = platform.GetComponent<DungeonPitElevator>();
        var leverComponent = lever.GetComponent<DungeonElevatorLever>();
        var body = platform.GetComponent<Rigidbody>();
        var box = platform.GetComponent<BoxCollider>();
        var old = platform.GetComponent<MeshCollider>();
        var trigger = lever.GetComponent<SphereCollider>();
        var source = lever.GetComponent<AudioSource>();
        bool good = component != null && leverComponent != null &&
            body != null && body.isKinematic && !body.useGravity &&
            box != null && box.enabled && !box.isTrigger &&
            (old == null || !old.enabled) && trigger != null && trigger.isTrigger &&
            lever.layer == LayerMask.NameToLayer("Interactable") &&
            source != null && source.clip != null;
        if (component != null)
        {
            var so = new SerializedObject(component);
            Transform top = so.FindProperty("topPoint").objectReferenceValue as Transform;
            Transform bottom = so.FindProperty("bottomPoint").objectReferenceValue as Transform;
            good &= top != null && bottom != null;
            if (top != null && bottom != null)
            {
                good &= Mathf.Abs(top.localPosition.y + 2.005f) < .03f;
                good &= Mathf.Abs(bottom.localPosition.y + 5.996f) < .03f;
            }
        }
        if (good)
            Debug.Log("UNOTH ELEVATOR SETUP PASS: Orgate platform, TOP/BOTTOM anchors, trigger E, lever, sound and kinematic collider are linked. Actual rider/Photon Play Mode testing still required.", platform);
        else
            Debug.LogError("UNOTH ELEVATOR SETUP FAILED: examine missing/incorrect references in the two Inspector components.", platform);
    }

    private static Transform FindOrCreatePoint(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        if (existing != null) return existing;
        GameObject go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create elevator endpoint");
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static MeshRenderer FindOrCreatePose(Transform root, string name, GameObject imported,
        Material[] materials)
    {
        Transform pose = root.Find(name);
        if (pose == null)
        {
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create lever visual pose");
            go.transform.SetParent(root, false);
            pose = go.transform;
        }
        pose.localPosition = Vector3.zero;
        pose.localRotation = Quaternion.identity;
        pose.localScale = Vector3.one;
        MeshFilter importedFilter = imported.GetComponentInChildren<MeshFilter>(true);
        if (importedFilter == null || importedFilter.sharedMesh == null)
            throw new InvalidOperationException("FBX contains no mesh: " + imported.name);
        MeshFilter filter = pose.GetComponent<MeshFilter>();
        if (filter == null) filter = Undo.AddComponent<MeshFilter>(pose.gameObject);
        filter.sharedMesh = importedFilter.sharedMesh;
        MeshRenderer renderer = pose.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = Undo.AddComponent<MeshRenderer>(pose.gameObject);
        renderer.sharedMaterials = materials;
        return renderer;
    }

    private static GameObject FindSceneObject(Scene scene, string name, Vector3 localPosition)
    {
        GameObject best = null;
        float bestDistance = .4f;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name != name) continue;
                float distance = Vector3.Distance(child.localPosition, localPosition);
                if (distance >= bestDistance) continue;
                best = child.gameObject;
                bestDistance = distance;
            }
        }
        return best;
    }
}
#endif
