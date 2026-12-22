using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Behaviors;
public static class UnityStairLightingReview
{
    public static void Inspect(){
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        var text=new StringBuilder();
        text.AppendLine("PIPELINE "+GraphicsSettings.renderPipelineAsset+" ambient="+RenderSettings.ambientMode+" "+RenderSettings.ambientLight);
        foreach(var stair in UnityEngine.Object.FindObjectsOfType<MeshCollider>().Where(c=>c.sharedMesh!=null&&c.sharedMesh.name.ToLowerInvariant().Contains("stairs"))){
            var t=stair.transform;var mesh=stair.sharedMesh;
            text.AppendLine("STAIR "+t.name+" position="+t.position.ToString("F3")+" rotation="+t.eulerAngles+" scale="+t.lossyScale+" mesh="+AssetDatabase.GetAssetPath(mesh)+" bounds="+mesh.bounds+" worldBounds="+stair.bounds+" convex="+stair.convex+" friction="+stair.sharedMaterial);
            foreach(int axis in new[]{0,1,2})text.AppendLine("AXIS "+axis+" "+string.Join(",",mesh.vertices.Select(v=>Mathf.Round(v[axis]*10000)/10000).Distinct().OrderBy(v=>v)));
            string path=Path.GetFullPath("../../StairLightingEvidence");Directory.CreateDirectory(path);
            File.WriteAllLines(Path.Combine(path,mesh.name+"-triangles.csv"),new[]{"ax,ay,az,bx,by,bz,cx,cy,cz"}.Concat(Enumerable.Range(0,mesh.triangles.Length/3).Select(i=>string.Join(",",new[]{mesh.vertices[mesh.triangles[i*3]],mesh.vertices[mesh.triangles[i*3+1]],mesh.vertices[mesh.triangles[i*3+2]]}.SelectMany(v=>new[]{v.x,v.y,v.z})))));
        }
        var paths=Directory.GetFiles("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies","*.prefab",SearchOption.AllDirectories).Concat(new[]{"Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab"});
        foreach(var path in paths){var obj=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(obj==null)continue;
            foreach(var r in obj.GetComponentsInChildren<SpriteRenderer>(true))text.AppendLine("SPRITE "+path+" child="+r.name+" material="+AssetDatabase.GetAssetPath(r.sharedMaterial)+" shader="+r.sharedMaterial.shader.name+" layer="+r.gameObject.layer+" rotation="+r.transform.eulerAngles+" color="+r.color+" casts="+r.shadowCastingMode+" receives="+r.receiveShadows);
            if(obj.name=="Naika"){var capsule=obj.GetComponent<CapsuleCollider>();text.AppendLine("NAIKA capsule axis="+capsule.direction+" center="+capsule.center+" radius="+capsule.radius+" height="+capsule.height+" root="+obj.transform.eulerAngles+" scale="+obj.transform.lossyScale+" worldAxis="+obj.transform.up+" friction="+capsule.sharedMaterial);}
        }
        foreach(var light in UnityEngine.Object.FindObjectsOfType<Light>())text.AppendLine("LIGHT "+light.name+" type="+light.type+" p="+light.transform.position+" range="+light.range+" intensity="+light.intensity+" mask="+light.cullingMask+" shadows="+light.shadows);
        string output=Path.GetFullPath("../../StairLightingEvidence");Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Inspection.txt"),text.ToString());Debug.Log("STAIR_LIGHTING_INSPECTION_COMPLETE");EditorApplication.Exit(0);
    }
}
