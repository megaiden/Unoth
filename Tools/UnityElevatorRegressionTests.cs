using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Behaviors;
using Unoth.DemoGameplay.Dungeon;
using Unoth.DemoGameplay.Player;
[InitializeOnLoad]
public static class UnityElevatorRegressionTests
{
    const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;
    static IEnumerator routine;static double resume;static int errors;
    static string Output=>Path.GetFullPath("../../ElevatorReview");
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,F).GetValue(o);
    static UnityElevatorRegressionTests(){EditorApplication.update+=Tick;}
    public static void Inspect(){
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");Directory.CreateDirectory(Output);
        var rows=new List<string>();
        foreach(var e in UnityEngine.Object.FindObjectsOfType<DungeonPitElevator>()){
            var b=e.GetComponent<Rigidbody>();var top=Get<Transform>(e,"topPoint");var bottom=Get<Transform>(e,"bottomPoint");
            rows.Add("ELEVATOR "+e.name+" key="+e.RoomPropertyKey+" position="+e.transform.position.ToString("F4")+" rotation="+e.transform.eulerAngles+" scale="+e.transform.lossyScale+" parent="+e.transform.parent+" auto="+Get<bool>(e,"startAutomatically")+" top="+top+" "+top.position+" bottom="+bottom+" "+bottom.position+" topChild="+top.IsChildOf(e.transform)+" bottomChild="+bottom.IsChildOf(e.transform));
            rows.Add("BODY enabled="+e.enabled+" kinematic="+b.isKinematic+" gravity="+b.useGravity+" constraints="+b.constraints+" interpolation="+b.interpolation+" detection="+b.collisionDetectionMode+" layer="+e.gameObject.layer);
            foreach(var c in e.GetComponentsInChildren<Collider>(true))rows.Add("COLLIDER "+c.name+" type="+c.GetType().Name+" enabled="+c.enabled+" trigger="+c.isTrigger+" bounds="+c.bounds+" mesh="+(c is MeshCollider m?m.sharedMesh.name:"")+" convex="+(c is MeshCollider mc&&mc.convex));
            if(e.name=="wall_box (18)")foreach(var c in Physics.OverlapBox((top.position+bottom.position)*.5f,new Vector3(2,Mathf.Abs(top.position.y-bottom.position.y)*.5f+2,2)))rows.Add("NEIGHBOR "+c.name+" layer="+c.gameObject.layer+" trigger="+c.isTrigger+" bounds="+c.bounds);
        }
        File.WriteAllLines(Path.Combine(Output,"ElevatorInventory.txt"),rows);Debug.Log("ELEVATOR_INSPECTION_COMPLETE "+rows.Count);EditorApplication.Exit(0);
    }
    public static void Run(){
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        PrepareTextResources();
        Directory.CreateDirectory("Assets/Resources");
        if(Resources.Load<Photon.Pun.ServerSettings>("PhotonServerSettings")==null)
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<Photon.Pun.ServerSettings>(),"Assets/Resources/PhotonServerSettings.asset");
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        foreach(var script in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!(script is DungeonPitElevator))script.enabled=false;
        var actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab"));
        actor.name="MapAcceptanceNaika";actor.transform.position=new Vector3(-14,1,7);
        EditorSceneManager.SaveScene(scene);SessionState.SetBool("ElevatorRegression",true);EditorApplication.EnterPlaymode();
    }
    static void PrepareTextResources(){
        var scripts=new Dictionary<string,MonoScript>();foreach(var dll in Directory.GetFiles("Assets/Plugins","*.dll"))foreach(var s in AssetDatabase.LoadAllAssetsAtPath(dll).OfType<MonoScript>())scripts[s.name]=s;
        var mappings=new Dictionary<string,string>();foreach(var line in File.ReadAllLines("ScriptGuids.txt")){var p=line.Split('|');if(scripts.TryGetValue(p[1],out var s)&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s,out string guid,out long id))mappings[p[0]]="{fileID: "+id+", guid: "+guid+", type: 3}";}
        foreach(var path in Directory.GetFiles("Assets/TextMesh Pro","*.asset",SearchOption.AllDirectories)){string old=File.ReadAllText(path);string next=System.Text.RegularExpressions.Regex.Replace(old,@"\{fileID: 11500000, guid: (\w+), type: 3\}",m=>mappings.TryGetValue(m.Groups[1].Value,out var v)?v:m.Value);if(old!=next)File.WriteAllText(path,next);}AssetDatabase.Refresh();
    }
    static void Capture(Camera camera,string name){var prior=camera.targetTexture;var active=RenderTexture.active;var rt=new RenderTexture(1280,720,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(Output,name+".png"),tex.EncodeToPNG());camera.targetTexture=prior;RenderTexture.active=active;UnityEngine.Object.Destroy(tex);rt.Release();UnityEngine.Object.Destroy(rt);}
    static void Tick(){if(!SessionState.GetBool("ElevatorRegression",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null)routine=Checks();if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Debug.Log("ELEVATOR_REGRESSION_COMPLETE errors="+errors);EditorApplication.Exit(errors==0?0:1);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    static IEnumerator Checks(){
        Application.runInBackground=true;Directory.CreateDirectory(Output);yield return .2f;
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception||t==LogType.Error)errors++;};
        var actor=GameObject.Find("MapAcceptanceNaika");var move=actor.GetComponent<PlayerActionsBehaviour>();var body=actor.GetComponent<Rigidbody>();
        // Real controller FixedUpdate continues; disable input polling only by locking it with Map.
        foreach(var ai in UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Enemies.EnemyAIController>())ai.gameObject.SetActive(false);
        var platforms=UnityEngine.Object.FindObjectsOfType<DungeonPitElevator>();
        var elevator=platforms.Single(e=>e.name=="wall_box (18)"&&e.enabled);
        var collider=elevator.GetComponents<Collider>().Single(c=>c.enabled&&!c.isTrigger);var platform=elevator.GetComponent<Rigidbody>();var occlusion=actor.GetComponent<LocalCameraOcclusion>();
        var probe=actor.AddComponent<ElevatorContactProbe>();
        actor.GetComponent<PlayerHealth>().MasterRespawnFull(1000);move.enabled=true;move.SetMovementLock(PlayerMovementLockReason.Map,true);
        var rows=new List<string>{"trial,occlusion,time,playerY,platformY,relativeY,standing,fade,collider,deltaY,velocityY,contacts"};
        for(int trial=0;trial<4;trial++){
            bool fade=(trial%2)==0;occlusion.enabled=fade;
            if(trial==3){elevator=platforms.Single(e=>e.name=="wall_box (12)"&&e.enabled);collider=elevator.GetComponents<Collider>().Single(c=>c.enabled&&!c.isTrigger);platform=elevator.GetComponent<Rigidbody>();}
            if(Get<Transform>(elevator,"topPoint").GetComponents<Collider>().Any(c=>c.enabled))throw new Exception("Destination marker is still collidable");
            if(trial==2){move.SetMovementLock(PlayerMovementLockReason.Map,false);move.enabled=false;actor.AddComponent<ElevatorWalkingProbe>().Move=move;}
            if(trial==3){UnityEngine.Object.Destroy(actor.GetComponent<ElevatorWalkingProbe>());move.enabled=true;move.SetMovementLock(PlayerMovementLockReason.Map,true);}
            double start=Time.timeAsDouble-Get<float>(elevator,"descentSeconds")-.4;
            Set(elevator,"activated",true);Set(elevator,"activatedAt",start);
            platform.position=elevator.EvaluatePosition(Time.timeAsDouble);Set(elevator,"lastFixedPosition",platform.position);Set(elevator,"fixedPositionReady",true);Physics.SyncTransforms();
            Vector3 offset=body.position-actor.GetComponent<Collider>().bounds.min;
            body.position=new Vector3(platform.position.x,collider.bounds.max.y+offset.y+.02f,platform.position.z);
            body.velocity=Vector3.zero;Physics.SyncTransforms();yield return .3f;
            float initial=body.position.y-platform.position.y;float maxDrift=0;int faded=0;double begin=Time.timeAsDouble;
            for(int sample=0;sample<140;sample++){
                yield return .1f;
                bool isFaded=occlusion.IsSectionFaded(elevator.GetComponent<MeshRenderer>());if(isFaded)faded++;
                float relative=body.position.y-platform.position.y;maxDrift=Mathf.Max(maxDrift,Mathf.Abs(relative-initial));
                rows.Add(string.Join(",",trial,fade,Time.timeAsDouble-begin,body.position.y,platform.position.y,relative,Get<DungeonPitElevator>(move,"standingElevator")?.name,isFaded,collider.enabled,elevator.FixedStepDelta.y,body.velocity.y,string.Join(";",probe.Contacts)));probe.Contacts.Clear();
                if(sample==35||sample==110)Capture(move.camera,"Elevator-after-"+trial+"-"+sample);
            }
            Debug.Log("ELEVATOR_TRIAL "+trial+" occlusion="+fade+" drift="+maxDrift+" fadedSamples="+faded+" player="+body.position+" platform="+platform.position);
            if(maxDrift>.1f)throw new Exception("Lost physical platform support in trial "+trial+": "+maxDrift);
            File.WriteAllLines(Path.Combine(Output,"ElevatorAfter.csv"),rows);
        }
            File.WriteAllLines(Path.Combine(Output,"ElevatorTrials.csv"),rows);
    }
}
public class ElevatorWalkingProbe : MonoBehaviour {public PlayerActionsBehaviour Move;void FixedUpdate(){var f=BindingFlags.NonPublic|BindingFlags.Instance;typeof(PlayerActionsBehaviour).GetField("moveVector",f).SetValue(Move,Vector3.right*(Mathf.Cos(Time.fixedTime*2)*.12f));typeof(PlayerActionsBehaviour).GetMethod("FixedUpdate",f).Invoke(Move,null);}}
public class ElevatorContactProbe : MonoBehaviour {
    public readonly HashSet<string> Contacts=new HashSet<string>();
    void OnCollisionStay(Collision c){for(int i=0;i<c.contactCount;i++){var p=c.GetContact(i);Contacts.Add(c.collider.name+" n="+p.normal.ToString("F2").Replace(',','/'));}}
}
