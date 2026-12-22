using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using Behaviors;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Radar;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Dungeon;
using Unoth.DemoGameplay.World;

[InitializeOnLoad]
public static class UnityRadarBridgeTests
{
    const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;
    static IEnumerator routine; static double resume; static int passed,errors;
    public static string Output=>Path.GetFullPath("../../../Tools/RadarBridgeReview/Ownership-2026-12-05");
    public static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    public static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,F).GetValue(o);
    public static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;Debug.Log("RADAR_BRIDGE_PASS "+message);}
    static UnityRadarBridgeTests(){EditorApplication.update+=Tick;}
    public static void Bake(){
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        var bridge=UnityEngine.Object.FindObjectOfType<RadarOnlyBridge>();
        RadarOnlyBridgeEditor.Bake(bridge);Directory.CreateDirectory(Output);
        var rows=new List<string>{"  mapFootprints:"};var inventory=new List<string>();
        foreach(var b in bridge.MapFootprints){
            long id=(long)GlobalObjectId.GetGlobalObjectIdSlow(b.source).targetObjectId;
            rows.Add("  - source: {fileID: "+id+"}");rows.Add("    points:");
            foreach(var p in b.points)rows.Add("    - {x: "+p.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+p.y.ToString("R",CultureInfo.InvariantCulture)+"}");
            inventory.Add(b.source.name+" "+b.source.bounds+" points="+string.Join(";",b.points.Select(p=>p.ToString("F4"))));
        }
        foreach(var chest in UnityEngine.Object.FindObjectsOfType<ChestInteractable>())inventory.Add("CHEST "+chest.name+" "+chest.transform.position.ToString("F4"));
        File.WriteAllLines(Path.Combine(Output,"Footprints.yaml.txt"),rows);File.WriteAllLines(Path.Combine(Output,"World-inventory.txt"),inventory);
        Debug.Log("RADAR_BRIDGE_BAKED "+bridge.MapFootprints.Count);EditorApplication.Exit(0);
    }
    public static void Run(){
        UnityElevatorRegressionTests.Run();SessionState.SetBool("ElevatorRegression",false);
        UnityEngine.Object.FindObjectOfType<RadarOnlyBridge>().enabled=true;
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());SessionState.SetBool("RadarBridge",true);
    }
    static void Tick(){if(!SessionState.GetBool("RadarBridge",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null)routine=Checks();if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Check(errors==0,"No new Play Mode errors or exceptions");Debug.Log("RADAR_BRIDGE_COMPLETE "+passed);EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    public static void Position(GameObject a,Vector3 p){a.transform.position=p;var rb=a.GetComponent<Rigidbody>();rb.position=p;rb.velocity=Vector3.zero;Physics.SyncTransforms();}
    public static void Stand(GameObject actor,Collider block){
        var body=actor.GetComponent<Rigidbody>();float offset=body.position.y-PlanarCollisionProbe.PhysicsBounds(actor.GetComponent<Collider>()).min.y;
        Position(actor,new Vector3(block.bounds.center.x,block.bounds.max.y+offset+.025f,block.bounds.center.z));
    }
    public static void Capture(Camera camera,string label){
        Directory.CreateDirectory(Output);var prior=camera.targetTexture;var active=RenderTexture.active;
        var rt=new RenderTexture(1920,1080,24);camera.targetTexture=rt;camera.aspect=16f/9;Canvas.ForceUpdateCanvases();camera.Render();
        RenderTexture.active=rt;var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1920,1080),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(Output,label+".png"),image.EncodeToPNG());camera.targetTexture=prior;RenderTexture.active=active;UnityEngine.Object.Destroy(image);rt.Release();UnityEngine.Object.Destroy(rt);
    }
    public static int BridgeVertices(PlayerMapDisplay map,bool expanded){
        var graphic=Get<DungeonMapGraphic>(map,expanded?"expandedGraphic":"smallGraphic");if(graphic==null||!graphic.gameObject.activeInHierarchy)return 0;
        Canvas.ForceUpdateCanvases();return Get<List<UIVertex>>(graphic,"geometryStream").Count(v=>v.color.g>150&&v.color.b>160&&v.color.r<90);
    }
    static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
    static bool InTriangle(Vector2 p,Vector2 a,Vector2 b,Vector2 c){float x=Cross(b-a,p-a),y=Cross(c-b,p-b),z=Cross(a-c,p-c);return (x>=0&&y>=0&&z>=0)||(x<=0&&y<=0&&z<=0);}
    static void VerifyFootprints(RadarOnlyBridge bridge){
        var bounds=bridge.MapFootprints[0].source.bounds;foreach(var b in bridge.MapFootprints)bounds.Encapsulate(b.source.bounds);
        int samples=0,solid=0,empty=0;
        for(float x=bounds.min.x-.4f;x<bounds.max.x+.4f;x+=.23f)for(float z=bounds.min.z-.4f;z<bounds.max.z+.4f;z+=.23f){
            Vector2 p=new Vector2(x,z);bool drawn=false,physical=false;
            foreach(var block in bridge.MapFootprints){for(int i=0;i<block.points.Length;i+=3)drawn|=InTriangle(p,block.points[i],block.points[i+1],block.points[i+2]);
                physical|=block.source.Raycast(new Ray(new Vector3(x,bounds.max.y+2,z),Vector3.down),out var hit,5)&&hit.normal.y>=.5f;}
            if(drawn!=physical)throw new Exception("Map/collision mismatch at "+p+" drawn="+drawn+" solid="+physical);
            samples++;if(physical)solid++;else empty++;
        }
        Check(solid>0&&empty>0,"Actual collider raycasts match map triangles at "+samples+" samples (solid="+solid+", empty="+empty+"); turns and gaps preserved");
    }
    static IEnumerator Checks(){
        Application.runInBackground=true;yield return .4f;Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception||t==LogType.Error)errors++;};
        foreach(var enemy in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())enemy.gameObject.SetActive(false);
        foreach(var pickup in UnityEngine.Object.FindObjectsOfType<ToolPickup>())Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);
        var bridge=UnityEngine.Object.FindObjectOfType<RadarOnlyBridge>();var sections=bridge.GetComponentsInChildren<MeshRenderer>();var blocks=bridge.GetComponentsInChildren<MeshCollider>();
        var actor=GameObject.Find("MapAcceptanceNaika");var holder=actor.GetComponent<PlayerToolHolder>();var map=actor.GetComponent<PlayerMapDisplay>();var movement=actor.GetComponent<PlayerActionsBehaviour>();var body=actor.GetComponent<Rigidbody>();
        movement.SetMovementLock(PlayerMovementLockReason.Map,true);actor.GetComponent<PlayerHealth>().MasterRespawnFull(1000);
        Check(sections.Length==16&&blocks.Length==16&&bridge.MapFootprints.Count==16,"All 16 authored blocks have collider-derived map footprints");
        VerifyFootprints(bridge);
        Check(sections.All(r=>!r.enabled)&&blocks.All(c=>c.enabled&&!c.isTrigger),"No Radar: world invisible, all physical colliders solid");
        Check(!map.CanShowRadarBridges&&!map.ToggleExpandedMap(),"No physical Map grants no access");
        var block=blocks[7];Stand(actor,block);yield return .6f;float initial=body.position.y;
        yield return 1f;Check(Mathf.Abs(body.position.y-initial)<.03f,"Actual Naika stands on invisible bridge without Radar");
        var radar=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar&&!p.IsTaken);
        radar.enabled=true;radar.transform.position=actor.transform.position;Physics.SyncTransforms();
        Check(radar.MasterTryAssignToHolder(holder),"Acquire actual physical Radar");holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Radar));yield return .2f;
        Check(map.CanShowRadarBridges&&BridgeVertices(map,false)>0,"Selected Radar draws footprint on existing small map");
        Check(sections.All(r=>!r.enabled),"Selecting Radar never reveals 3D bridge");
        Capture(movement.camera,"Local-small-radar");Check(map.ToggleExpandedMap(),"Existing map toggle opens expanded map");yield return .2f;
        Check(BridgeVertices(map,true)==bridge.MapFootprints.Sum(b=>b.points.Length),"Expanded mesh contains every actual support triangle, with no added connecting geometry");Capture(movement.camera,"Local-expanded-radar");
        int revision=map.GeometryRevision;yield return .25f;Check(map.GeometryRevision==revision,"Stationary bridge geometry remains cached");map.CloseExpandedMap();
        var sword=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/DynamicItems/SwordPickup"),actor.transform.position,Quaternion.identity).GetComponent<ToolPickup>();
        Set(sword,"nextLocalRequestTime",float.PositiveInfinity);yield return .1f;Check(sword.MasterTryAssignToHolder(holder),"Acquire alternate equipment through inventory");
        holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Sword));Canvas.ForceUpdateCanvases();
        Check(map.CanShowRadarBridges&&BridgeVertices(map,false)>0,"Radar ownership with Sword selected retains cyan bridge in minimap");
        Stand(actor,blocks[2]);yield return .4f;initial=body.position.y;
        Capture(movement.camera,"Sword-selected-minimap-cyan");
        Check(map.ToggleExpandedMap(),"Carrying unselected Map keeps normal map available");yield return .1f;
        Check(BridgeVertices(map,true)==bridge.MapFootprints.Sum(b=>b.points.Length),"Expanded map with Sword selected contains all 16 cyan bridge footprints");Capture(movement.camera,"Sword-selected-expanded-cyan");map.CloseExpandedMap();
        holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Radar));yield return .1f;
        Check(BridgeVertices(map,false)>0&&sections.All(r=>!r.enabled),"Reselect Radar restores map alone");
        var occlusion=actor.GetComponent<LocalCameraOcclusion>();var camera=movement.camera;Vector3 original=camera.transform.position;Quaternion rotation=camera.transform.rotation;
        for(int angle=0;angle<4;angle++){camera.transform.position=actor.transform.position+Quaternion.Euler(0,angle*90,0)*new Vector3(0,5,-7);camera.transform.LookAt(actor.transform.position);yield return .15f;camera.Render();Check(sections.All(r=>!r.enabled&&!occlusion.IsSectionFaded(r)),"Camera angle "+angle+" never reveals or fades bridge");}
        camera.transform.SetPositionAndRotation(original,rotation);
        Check(holder.TryDropSelectedItem(),"Normal Q/drop path releases Radar");yield return .2f;
        Check(!map.HasMapAccess&&!map.CanShowRadarBridges&&sections.All(r=>!r.enabled),"Drop removes access without physical visibility change");
        Check(!map.ToggleExpandedMap(),"No Radar cannot open expanded map; existing access rule preserved");Capture(movement.camera,"Dropped-radar-no-map-invisible-world");
        yield return 1.2f;radar.transform.position=actor.transform.position;Physics.SyncTransforms();
        Check(radar.MasterTryAssignToHolder(holder),"Reacquire original physical Radar after drop");holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Sword));yield return .2f;
        Check(map.CanShowRadarBridges&&BridgeVertices(map,false)>0,"Reacquisition refreshes cached cyan path while Sword remains selected");
        Check(Mathf.Abs(body.position.y-initial)<.03f,"Selection, camera and drop retain actual physical support");
        Stand(actor,blocks[7]);yield return .4f;initial=body.position.y;
        movement.SetMovementLock(PlayerMovementLockReason.Map,false);movement.enabled=false;
        var walk=actor.AddComponent<RadarBridgeWalkingProbe>();walk.Move=movement;walk.Target=blocks[9].bounds.center;
        double end=Time.timeAsDouble+5;
        while(new Vector2(body.position.x-walk.Target.x,body.position.z-walk.Target.z).magnitude>.15f&&Time.timeAsDouble<end)yield return .05f;
        Check(new Vector2(body.position.x-walk.Target.x,body.position.z-walk.Target.z).magnitude<.2f&&Mathf.Abs(body.position.y-initial)<.08f,"Actual movement controller walks across hidden block seams without falling");
        UnityEngine.Object.Destroy(walk);movement.enabled=true;movement.SetMovementLock(PlayerMovementLockReason.Map,true);
        foreach(var b in bridge.MapFootprints){Check(b.source.sharedMesh==b.source.GetComponent<MeshFilter>().sharedMesh,"Visual/collider mesh matches "+b.source.name);}
        var elevators=UnityEngine.Object.FindObjectsOfType<DungeonPitElevator>().Where(e=>e.enabled).ToArray();
        Check(elevators.Length==8&&bridge.GetComponentInChildren<DungeonPitElevator>()==null,"Current eight active elevators remain outside the static Radar bridge");
        Debug.Log("RADAR_BRIDGE_BASELINE Existing scene has three active EastPit01 copies; bridge implementation does not alter their identities");
        Check(!actor.GetComponent<PlayerRadarAbility>().TryScan(),"Map scene retains existing no-manual-scan policy");
    }
}
public class RadarBridgeWalkingProbe:MonoBehaviour
{
    public PlayerActionsBehaviour Move;public Vector3 Target;
    void FixedUpdate(){Vector3 delta=Target-transform.position;delta.y=0;UnityRadarBridgeTests.Set(Move,"moveVector",delta.magnitude>.1f?delta.normalized*.5f:Vector3.zero);typeof(PlayerActionsBehaviour).GetMethod("FixedUpdate",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(Move,null);}
}
