using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
public static class UnityStairCollisionAssets
{
    public static void Generate()
    {
        string folder="Assets/Collision/OrgateStairs";
        Directory.CreateDirectory(folder); AssetDatabase.Refresh();
        foreach(string variant in new[]{"wallsAll","wallLeft","wallRight","noWalls"})
        {
            string path="Assets/ZerinLabs_enviroKit_RetroBundleDungeons/Meshes/Meshes_sewers/arch_sewers_stairs_"+variant+".FBX";
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<MeshFilter>().sharedMesh;
            var v=source.vertices;var idx=source.triangles;var vertices=new List<Vector3>();var triangles=new List<int>();
            for(int i=0;i<idx.Length;i+=3){var a=v[idx[i]];var b=v[idx[i+1]];var c=v[idx[i+2]];
                if(Mathf.Abs(Vector3.Cross(b-a,c-a).normalized.x)<.99f)continue;
                int n=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);triangles.AddRange(new[]{n,n+1,n+2});
            }
            int first=vertices.Count;vertices.AddRange(new[]{new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,2,-1),new Vector3(-1,2,-1)});
            triangles.AddRange(new[]{first,first+1,first+2,first,first+2,first+3});
            var mesh=new Mesh{name="StairRamp_"+variant};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();mesh.RecalculateNormals();
            AssetDatabase.CreateAsset(mesh,folder+"/"+mesh.name+".asset");
            Debug.Log("STAIR_ASSET "+variant+" original="+idx.Length/3+" collision="+triangles.Count/3);
        }
        AssetDatabase.CreateAsset(new PhysicMaterial("StairRampFriction"){dynamicFriction=0,staticFriction=0,frictionCombine=PhysicMaterialCombine.Minimum},folder+"/StairRampFriction.physicMaterial");
        AssetDatabase.SaveAssets();Debug.Log("STAIR_ASSETS_COMPLETE");EditorApplication.Exit(0);
    }
}
