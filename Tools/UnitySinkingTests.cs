using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Behaviors;
using Photon.Pun;
using Unoth.DemoGameplay.Dungeon;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.World;

[InitializeOnLoad]
public static class UnitySinkingTests
{
    public const string Target="Dungeon/DynamicDungeon/Bridge/wall_box (6)";
    public static string Output=>Path.GetFullPath("../../../Tools/SinkingReview");
    static IEnumerator routine;static double resume;
    public static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);
    public static void Set(object o,string n,object v)=>o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(o,v);
    public static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(o,args);
    public static GameObject Prepare(){
        UnityStoneIdentityTests.Prepare();Directory.CreateDirectory(Output);
        foreach(var script in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!(script is PhotonView))script.enabled=false;
        var actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab"));actor.name="SinkingTestNaika";actor.transform.position=new Vector3(-14,1,7);return actor;
    }
    public static void Baseline(){Prepare();SessionState.SetString("SinkingTest","Baseline");EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());EditorApplication.EnterPlaymode();}
    static UnitySinkingTests(){EditorApplication.update+=Tick;}
    static void Tick(){if(SessionState.GetString("SinkingTest","")==""||!EditorApplication.isPlaying)return;try{
        if(routine==null)routine=BaselineChecks();if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    public static void Stand(GameObject actor,Collider platform,Vector3 offset){
        var body=actor.GetComponent<Rigidbody>();var bounds=PlanarCollisionProbe.PhysicsBounds(actor.GetComponent<Collider>());
        Vector3 p=platform.bounds.center+offset;p.y=platform.bounds.max.y+body.position.y-bounds.min.y+.025f;
        body.position=p;actor.transform.position=p;body.velocity=Vector3.zero;Physics.SyncTransforms();
    }
    static IEnumerator BaselineChecks(){
        Application.runInBackground=true;yield return .3f;
        var p=GameObject.Find(Target).GetComponent<WeightSinkingPlatform>();var actor=GameObject.Find("SinkingTestNaika");
        actor.GetComponent<PlayerActionsBehaviour>().SetMovementLock(PlayerMovementLockReason.Map,true);actor.GetComponent<PlayerHealth>().MasterRespawnFull(1000);
        var mesh=p.GetComponent<MeshCollider>();var box=p.GetComponent<BoxCollider>();Vector3 authored=p.transform.position;
        Stand(actor,mesh,Vector3.zero);yield return .5f;
        string report="AUTHORED "+authored.ToString("F5")+"\nMESH "+mesh.bounds.ToString("F5")+"\nBOX "+box.bounds.ToString("F5")+"\nFEET "+PlanarCollisionProbe.PhysicsBounds(actor.GetComponent<Collider>()).min.y+"\nOLD_COUNT "+Call(p,"CountStandingPlayers")+"\nTOP_MARKER "+Get<Transform>(p,"topPoint").position.ToString("F5")+"\nBOTTOM_MARKER "+Get<Transform>(p,"bottomPoint").position.ToString("F5");
        Debug.Log("SINK_BASELINE "+report);File.WriteAllText(Path.Combine(Output,"Baseline.txt"),report);
        p.enabled=true;yield return .3f;File.AppendAllText(Path.Combine(Output,"Baseline.txt"),"\nAFTER_START "+p.transform.position.ToString("F5")+"\nCOUNT_AFTER_START "+Call(p,"CountStandingPlayers"));
    }
}
