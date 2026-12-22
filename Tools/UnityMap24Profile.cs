using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Unity.Profiling;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Enemies;
using Behaviors;

[InitializeOnLoad]
public static class UnityMap24Profile
{
    static UnityMap24Profile(){EditorApplication.update+=Tick;}
    public static void Run(){UnityOrgateMapTests.Run();SessionState.SetBool("OrgateMap",false);SessionState.SetBool("Map24Profile",true);}
    static void Tick(){
        if(!SessionState.GetBool("Map24Profile",false)||!EditorApplication.isPlaying)return;
        if(UnityEngine.Object.FindObjectOfType<Map24Sampler>()==null)GameObject.Find("MapAcceptanceNaika").AddComponent<Map24Sampler>();
    }
}
public class Map24Sampler:MonoBehaviour
{
    readonly string[] names={"UNOTH.Map.Update","UNOTH.Map.Layout","UNOTH.Map.Positions","UNOTH.Map.Registry","UNOTH.Map.Geometry","Canvas.BuildBatch","Canvas.SendWillRenderCanvases","Camera.Render"};
    readonly List<Recorder> recorders=new List<Recorder>();
    ProfilerRecorder gc,main;
    string output;
    IEnumerator Start(){
        Application.runInBackground=true;Time.captureFramerate=0;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        var move=GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        transform.position=new Vector3(-11,.5f,6);move.Body.position=transform.position;
        GetComponent<PlayerInteractor>().enabled=false;
        var holder=GetComponent<PlayerToolHolder>();holder.enabled=false;
        var map=GetComponent<PlayerMapDisplay>();
        move.camera.targetTexture=new RenderTexture(1920,1080,24);move.camera.aspect=16f/9;
        foreach(var e in FindObjectsOfType<EnemyAIController>()){
            // Same real scene enemies and deterministic stationary workload before/after.
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            typeof(EnemyAIController).GetField("patrolSpeed",flags).SetValue(e,0f);
            typeof(EnemyAIController).GetField("chaseSpeed",flags).SetValue(e,0f);
            typeof(EnemyAIController).GetField("detectionRadius",flags).SetValue(e,.1f);e.enabled=true;
        }
        output=Path.GetFullPath("../../Map24Profile");Directory.CreateDirectory(output);
        Profiler.logFile=Path.Combine(output,"UnityProfile.raw");Profiler.enableBinaryLog=true;Profiler.enabled=true;
        foreach(var n in names){var r=Recorder.Get(n);r.enabled=true;recorders.Add(r);}
        gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
        main=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread",1);
        yield return Sample("no_map",map,false);
        var item=FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar&&!p.IsTaken);
        item.transform.position=transform.position+Vector3.right*.4f;Physics.SyncTransforms();
        if(!item.MasterTryAssignToHolder(holder))throw new Exception("Profile Map pickup failed");
        yield return Sample("small",map,false);
        if(!map.ToggleExpandedMap())throw new Exception("Profile Map open failed");
        yield return Sample("expanded",map,false);
        yield return Sample("toggle",map,true);map.CloseExpandedMap();
        for(int i=0;i<12;i++){
            var extra=Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Goblin_Sword"),new Vector3(30+i%4,0,10+i/4),Quaternion.identity).GetComponent<EnemyAIController>();
            var f=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            foreach(var n in new[]{"patrolSpeed","chaseSpeed","detectionRadius"})typeof(EnemyAIController).GetField(n,f).SetValue(extra,0f);
        }
        map.ToggleExpandedMap();yield return Sample("dense",map,false);
        map.CloseExpandedMap();yield return Sample("movement",map,false);
        transform.position=new Vector3(-11,.5f,6);move.Body.position=transform.position;
        map.ToggleExpandedMap();yield return Sample("crossings",map,false);
        yield return Sample("range_changes",map,false);
        Profiler.enabled=false;Profiler.enableBinaryLog=false;gc.Dispose();main.Dispose();
        SessionState.SetBool("Map24Profile",false);Debug.Log("MAP24_PROFILE_COMPLETE");EditorApplication.Exit(0);
    }
    IEnumerator Sample(string phase,PlayerMapDisplay map,bool toggle){
        for(int i=0;i<45;i++)yield return null;
        var movingEnemy=EnemyAIController.ActiveEnemies.FirstOrDefault(e=>e!=null&&e.IsAlive);
        var movingItem=FindObjectsOfType<ToolPickup>().FirstOrDefault(p=>p.IsAvailable);
        var pickup=map.CarriedMapItem;
        var levelField=typeof(ToolPickup).GetField("mapLevel",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        var waypoints=new[]{new Vector3(-14,.5f,7),new Vector3(10,.5f,7),new Vector3(10,.5f,-13),new Vector3(10,.5f,-33),new Vector3(34,.5f,-13)};
        var rows=new double[240,4+names.Length*2]; var lines=new List<string>{"frame,wall_ms,main_ms,gc_bytes,"+string.Join(",",names.Select(n=>n+"_ms,"+n+"_calls"))};
        double prev=Time.realtimeSinceStartupAsDouble;
        for(int i=0;i<240;i++){
            if(toggle&&i%20==0)map.ToggleExpandedMap();
            if(phase=="movement"){
                int segment=Mathf.Min(i/60,3);transform.position=Vector3.Lerp(waypoints[segment],waypoints[segment+1],(i%60)/59f);GetComponent<Rigidbody>().position=transform.position;
            }
            if(phase=="crossings"){
                Vector3 p=transform.position+Vector3.right*(24+5*Mathf.Sin(i*.18f));
                if(movingEnemy!=null){movingEnemy.transform.position=p;movingEnemy.GetComponent<Rigidbody>().position=p;}
                if(movingItem!=null)movingItem.transform.position=p+Vector3.forward*2;
            }
            if(phase=="range_changes"&&i%30==0)levelField.SetValue(pickup,1+(i/30)%4);
            yield return null;
            double now=Time.realtimeSinceStartupAsDouble;
            rows[i,0]=i;rows[i,1]=(now-prev)*1000;rows[i,2]=main.LastValue/1e6;rows[i,3]=gc.LastValue;
            for(int j=0;j<recorders.Count;j++){rows[i,4+j*2]=recorders[j].elapsedNanoseconds/1e6;rows[i,5+j*2]=recorders[j].sampleBlockCount;}
            prev=now;
        }
        for(int i=0;i<240;i++){var values=new string[rows.GetLength(1)];for(int j=0;j<values.Length;j++)values[j]=rows[i,j].ToString("F4",System.Globalization.CultureInfo.InvariantCulture);lines.Add(string.Join(",",values));}        File.WriteAllLines(Path.Combine(output,phase+".csv"),lines);Debug.Log("MAP24_PROFILE_PHASE "+phase+" frames=240 enemies="+EnemyAIController.ActiveEnemies.Count());
    }
}
