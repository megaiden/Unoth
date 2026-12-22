// Standalone Unity 2021.2 editor smoke tests for the actual collision helper.
// Copied with PlanarCollisionProbe.cs into a disposable test project by the runner.
using System;
using UnityEditor;
using UnityEngine;
using Unoth.DemoGameplay.World;

public static class UnityPolishProbeTests
{
    private static int passed;
    private static readonly PlanarCollisionProbe Probe = new PlanarCollisionProbe();

    public static void Run()
    {
        try
        {
            var floor = Box("Floor", new Vector3(0, -0.5f, 0), new Vector3(30, 1, 30));
            var cube = Box("Cube", new Vector3(0, 1, 0), Vector3.one * 2);
            var actor = new GameObject("Player");
            actor.transform.position = new Vector3(-1.55f, 1, 0);
            var body = actor.AddComponent<CapsuleCollider>();
            body.radius = .5f;
            body.height = 2f;
            Physics.SyncTransforms();
            Check(Probe.CanMove(cube, Vector3.right * .02f, cube.transform, actor.transform), "Cube resting on floor can move");
            Check(Probe.CanMove(body, Vector3.left * .02f, actor.transform, cube.transform), "Player resting on floor can retreat");
            var wall = Box("DefaultWall", new Vector3(-2.58f, 1, 0), new Vector3(1, 3, 3));
            Physics.SyncTransforms();
            Check(!Probe.CanMove(body, Vector3.left * .1f, actor.transform, cube.transform), "Default-layer wall blocks player");
            wall.transform.position = new Vector3(1.53f, 1, 0);
            Physics.SyncTransforms();
            Check(!Probe.CanMove(cube, Vector3.right * .1f, cube.transform, actor.transform), "Default-layer wall blocks cube");
            Check(Probe.CanMove(cube, Vector3.left * .05f, cube.transform, actor.transform), "Can withdraw from adjacent wall");
            wall.isTrigger = true;
            Physics.SyncTransforms();
            Check(Probe.CanMove(cube, Vector3.right * .1f, cube.transform, actor.transform), "Pressure-plate trigger does not obstruct");
            wall.isTrigger = false;
            wall.transform.position = new Vector3(1.85f, 1, 0);
            Physics.SyncTransforms();
            Check(!Probe.CanMove(cube, Vector3.right * 2f, cube.transform, actor.transform), "Sweep prevents tunnelling");
            wall.transform.position = new Vector3(5, 1, 0);
            body.transform.rotation = Quaternion.Euler(59.44f, 0, 0);
            body.transform.localScale = new Vector3(4, 4, 1);
            body.radius = .13080782f;
            body.height = .42652065f;
            body.transform.position = new Vector3(-3, 1, 0);
            Physics.SyncTransforms();
            Check(Probe.CanMove(body, Vector3.left * .02f, actor.transform, cube.transform), "Naika rotated nonuniform capsule can move");
            Bounds physical = PlanarCollisionProbe.PhysicsBounds(body);
            Check(Vector3.Distance(physical.center, body.bounds.center) < .001f &&
                Vector3.Distance(physical.extents, body.bounds.extents) < .001f,
                "Physical capsule bounds preserve rotated nonuniform Naika shape");
            // Orgate cube roots sit slightly below the floor and physics contacts
            // can overlap within the contact offset. A zero-distance cast reports
            // -castDirection, NOT the actual support normal, in this case.
            cube.transform.position = new Vector3(0, .98f, 0);
            Physics.SyncTransforms();
            foreach (var direction in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                Check(Probe.CanMove(cube, direction * .022f, cube.transform, actor.transform),
                    "Existing floor contact does not reject horizontal step " + direction);
            Debug.Log("UNOTH_PROBE_TESTS_PASS " + passed);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    private static BoxCollider Box(string name, Vector3 position, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.position = position;
        var collider = go.AddComponent<BoxCollider>();
        collider.size = size;
        return collider;
    }
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAILED: " + name);
        passed++;
        Debug.Log("PASS: " + name);
    }
}
