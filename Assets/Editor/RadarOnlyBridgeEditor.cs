using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Unoth.DemoGameplay.Radar;

[CustomEditor(typeof(RadarOnlyBridge))]
public sealed class RadarOnlyBridgeEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.HelpBox("World geometry stays invisible in Play Mode. Carry Radar to see its solid surfaces on the existing map, regardless of selected equipment. Rebuild after editing block positions or meshes.", MessageType.Info);
        using (new EditorGUI.DisabledScope(Application.isPlaying))
            if (GUILayout.Button("Rebuild map footprints from colliders")) Bake((RadarOnlyBridge)target);
    }

    public static void Bake(RadarOnlyBridge bridge)
    {
        Undo.RecordObject(bridge, "Bake Radar bridge footprints");
        var serialized = new SerializedObject(bridge);
        var renderers = serialized.FindProperty("bridgeRenderers");
        var footprints = serialized.FindProperty("mapFootprints");
        var sources = new List<MeshCollider>();
        var surfaces = new List<Vector2[]>();
        for (int i = 0; i < renderers.arraySize; i++)
        {
            var renderer = renderers.GetArrayElementAtIndex(i).objectReferenceValue as MeshRenderer;
            var collider = renderer != null ? renderer.GetComponent<MeshCollider>() : null;
            if (collider == null || collider.sharedMesh == null || collider.isTrigger || !collider.enabled)
                throw new InvalidOperationException("Bridge sections require an enabled solid MeshCollider: " + renderer);
            if (collider.convex)
                throw new InvalidOperationException("Bake from a non-convex authored surface mesh, rather than approximating a cooked convex hull: " + renderer);
            var vertices = collider.sharedMesh.vertices;
            var indices = collider.sharedMesh.triangles;
            var points = new List<Vector2>();
            // Project only actual upward-facing support triangles. Never fill a hull
            // around concave meshes or connect separate blocks across an authored gap.
            for (int j = 0; j < indices.Length; j += 3)
            {
                Vector3 a=collider.transform.TransformPoint(vertices[indices[j]]);
                Vector3 b=collider.transform.TransformPoint(vertices[indices[j+1]]);
                Vector3 c=collider.transform.TransformPoint(vertices[indices[j+2]]);
                Vector3 normal=Vector3.Cross(b-a,c-a);
                if (normal.sqrMagnitude<.00000001f || normal.normalized.y<.5f) continue;
                points.Add(new Vector2(a.x,a.z));points.Add(new Vector2(b.x,b.z));points.Add(new Vector2(c.x,c.z));
            }
            if (points.Count == 0) throw new InvalidOperationException("No walkable bridge surface: " + renderer.name);
            sources.Add(collider); surfaces.Add(points.ToArray());
        }
        footprints.arraySize = sources.Count;
        for (int i = 0; i < sources.Count; i++)
        {
            var entry = footprints.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("source").objectReferenceValue = sources[i];
            var points = entry.FindPropertyRelative("points"); points.arraySize = surfaces[i].Length;
            for (int j = 0; j < surfaces[i].Length; j++) points.GetArrayElementAtIndex(j).vector2Value = surfaces[i][j];
        }
        serialized.ApplyModifiedProperties();EditorUtility.SetDirty(bridge);
    }
}
