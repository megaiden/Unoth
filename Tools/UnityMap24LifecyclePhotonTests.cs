using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Photon.Pun;
using Photon.Realtime;
using Behaviors;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Combat;

// Focused supplement: automatic identity, actual marker motion and pooled lifecycle.
[InitializeOnLoad]
public static class UnityMap24LifecyclePhotonTests
{
    [Serializable] class Config { public string appId,room; }
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;static double deadline,resume;static int passed,errors,snapshots;
    static object Get(object o,string n)=>o.GetType().GetField(n,F|BindingFlags.Public).GetValue(o);
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static void Check(bool ok,string s){if(!ok)throw new Exception(s);passed++;Debug.Log("MAP24_LIFECYCLE_PASS "+s);}
    static UnityMap24LifecyclePhotonTests(){EditorApplication.update+=Tick;}
    public static void Run(){PrepareTextResources();UnityMap24PhotonTests.Run();SessionState.SetBool("Map24Photon",false);SessionState.SetBool("Map24Lifecycle",true);}
    static void PrepareTextResources(){
        // The disposable test project's dependency copier omits Resources-only TMP settings.
        // Restore the real project's assets and remap their MonoScripts to its compiled DLL.
        var scripts=new Dictionary<string,MonoScript>();
        foreach(var dll in Directory.GetFiles("Assets/Plugins","*.dll"))
            foreach(var script in AssetDatabase.LoadAllAssetsAtPath(dll).OfType<MonoScript>())scripts[script.name]=script;
        var mappings=new Dictionary<string,string>();
        foreach(var line in File.ReadAllLines("ScriptGuids.txt")){
            var parts=line.Split('|');
            if(scripts.TryGetValue(parts[1],out var script)&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script,out string guid,out long id))mappings[parts[0]]="{fileID: "+id+", guid: "+guid+", type: 3}";
        }
        foreach(var path in Directory.GetFiles("Assets/TextMesh Pro","*.asset",SearchOption.AllDirectories)){
            string old=File.ReadAllText(path),next=System.Text.RegularExpressions.Regex.Replace(old,@"\{fileID: 11500000, guid: (\w+), type: 3\}",m=>mappings.TryGetValue(m.Groups[1].Value,out var value)?value:m.Value);
            if(old!=next)File.WriteAllText(path,next);
        }
        AssetDatabase.Refresh();
        if(Resources.Load<TMPro.TMP_Settings>("TMP Settings")==null)throw new Exception("Real TMP Settings missing from disposable test project");
        foreach(var window in Resources.FindObjectsOfTypeAll<EditorWindow>())if(window.GetType().Name=="TMP_PackageResourceImporterWindow")window.Close();
    }
    static void Tick(){
        if(!SessionState.GetBool("Map24Lifecycle",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+180;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Lifecycle timeout "+PhotonNetwork.NetworkClientState);
            foreach(var p in UnityEngine.Object.FindObjectsOfType<ToolPickup>())Set(p,"nextLocalRequestTime",float.PositiveInfinity);
            if(Time.timeAsDouble<resume)return;
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float t?t:0);return;}
            Debug.Log("MAP24_LIFECYCLE_COMPLETE "+passed);Finish(0);
        }catch(Exception e){Debug.LogError("MAP24_LIFECYCLE_FAIL "+e);Finish(1);}
    }
    static void Finish(int code){SessionState.SetBool("Map24Lifecycle",false);PhotonNetwork.Disconnect();EditorApplication.Exit(code);}
    static bool Stage(string n)=>PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(n);
    static void Mark(string n,object value=null)=>PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable{{n,value??true}});
    static EnemyAIController[] Enemies()=>UnityEngine.Object.FindObjectsOfType<EnemyAIController>().Where(e=>e.photonView.InstantiationId>0).OrderBy(e=>e.photonView.ViewID).ToArray();
    static string Lives()=>string.Join(",",Enemies().Select(e=>e.GetComponent<EnemyLootCarrier>().LifeId));
    static bool Valid(ToolPickup p)=>Enemies().All(e=>!string.IsNullOrEmpty(e.GetComponent<EnemyLootCarrier>().LifeId)&&p.TracksEnemy(e));
    static object Marker(PlayerMapDisplay map,Transform target){foreach(DictionaryEntry entry in (IDictionary)Get(map,"markers"))if((Transform)Get(entry.Value,"Target")==target)return entry.Value;return null;}
    static bool Visible(PlayerMapDisplay m,Transform t){var v=Marker(m,t);return v!=null&&((Image)Get(v,"Image")).isActiveAndEnabled;}
    static Vector2 Position(PlayerMapDisplay m,Transform t)=>( (RectTransform)Get(Marker(m,t),"Rect")).anchoredPosition;
    static GameObject Actor(){var a=PhotonNetwork.Instantiate("Naika",new Vector3(PhotonNetwork.IsMasterClient?-11:-14,.5f,6),Quaternion.Euler(60,0,0));a.GetComponent<PlayerActionsBehaviour>().enabled=false;a.GetComponent<Rigidbody>().isKinematic=true;a.GetComponent<PlayerToolHolder>().enabled=false;a.GetComponent<PlayerInteractor>().enabled=false;return a;}
    static IEnumerator Checks(){
        Application.runInBackground=true;Time.captureFramerate=0;
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Error||t==LogType.Exception)errors++;};
        PhotonNetwork.NetworkingClient.EventReceived+=ev=>{
            if(ev.Code!=200||!(ev.CustomData is ExitGames.Client.Photon.Hashtable h))return;
            string method=h.ContainsKey((byte)3)?h[(byte)3] as string:null;
            if(method==null&&h.ContainsKey((byte)5)){int index=Convert.ToInt32(h[(byte)5]);var list=PhotonNetwork.PhotonServerSettings.RpcList;if(index<list.Count)method=list[index];}
            if(method=="RPC_EnemyTrackingSnapshot")snapshots++;
        };
        var cfg=JsonUtility.FromJson<Config>(File.ReadAllText("PhotonTestConfig.json"));
        PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime=cfg.appId;PhotonNetwork.PhotonServerSettings.AppSettings.FixedRegion="us";
        PhotonNetwork.GameVersion="unoth-map24-lifecycle";PhotonNetwork.ConnectUsingSettings();while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
        PhotonNetwork.JoinOrCreateRoom(cfg.room+"-map24-lifecycle",new RoomOptions{MaxPlayers=2,IsVisible=false},TypedLobby.Default);while(!PhotonNetwork.InRoom)yield return .1f;
        bool master=PhotonNetwork.IsMasterClient;var actor=Actor();var display=actor.GetComponent<PlayerMapDisplay>();var holder=actor.GetComponent<PlayerToolHolder>();
        while(PhotonNetwork.CurrentRoom.PlayerCount<2)yield return .1f;
        if(master){
            var map=PhotonNetwork.InstantiateRoomObject("NetworkTestMap",actor.transform.position+Vector3.right*.5f,Quaternion.identity).GetComponent<ToolPickup>();
            for(int i=0;i<3;i++){var e=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Goblin_Sword",new Vector3(-8+i*3,0,7),Quaternion.identity).GetComponent<EnemyAIController>();Set(e,"detectionRadius",.1f);Set(e,"patrolSpeed",0f);Set(e,"chaseSpeed",0f);}
            yield return .4f;Check(display.CarriedMapItem==map||map.MasterTryAssignToHolder(holder),"Master holds physical Map");yield return 1.3f;
            Check(Enemies().Length==3&&Valid(map),"All three active network enemies automatically registered");
            Check(Enemies().Select(e=>e.GetComponent<EnemyLootCarrier>().LifeId).Distinct().Count()==3,"Enemy identities are nonempty and unique");
            display.ToggleExpandedMap();yield return .3f;Check(Enemies().All(e=>Visible(display,e.transform)),"Three actual enemy UI markers appear without scan");
            Mark("lives",Lives());while(!Stage("initialObserved"))yield return .1f;
            var tracked=Enemies()[0];Vector2 before=Position(display,tracked.transform);var newPosition=new Vector3(0,0,8);
            tracked.transform.position=newPosition;tracked.GetComponent<Rigidbody>().position=newPosition;Physics.SyncTransforms();yield return 1.5f;
            Check((Position(display,tracked.transform)-before).magnitude>20,"Actual UI marker follows moved enemy in unvisited room");
            Mark("moved");while(!Stage("motionObserved"))yield return .1f;
            var existing=Marker(display,tracked.transform);
            tracked.transform.position=new Vector3(25,0,8);tracked.GetComponent<Rigidbody>().position=tracked.transform.position;yield return 1.2f;
            Check(!Visible(display,tracked.transform)&&map.TracksEnemy(tracked),"Network enemy outside radius hidden without losing tracked life");
            Mark("outside");while(!Stage("outsideObserved"))yield return .1f;
            tracked.transform.position=new Vector3(0,0,8);tracked.GetComponent<Rigidbody>().position=tracked.transform.position;yield return 1.2f;
            Check(Visible(display,tracked.transform)&&ReferenceEquals(existing,Marker(display,tracked.transform)),"Re-entry reuses exact network marker instance");
            Mark("returned");while(!Stage("returnObserved"))yield return .1f;
            tracked.GetComponent<NetworkHealth>().MasterTakeDamage(999);yield return 1.3f;
            Check(!map.TracksEnemy(tracked)&&!Visible(display,tracked.transform),"Death removes identity and rendered marker");Mark("dead");while(!Stage("deadObserved"))yield return .1f;
            string old=tracked.GetComponent<EnemyLootCarrier>().LifeId;
            Mark("preparePool");while(!Stage("peerPoolReady"))yield return .1f;
            tracked.gameObject.SetActive(false);tracked.GetComponent<NetworkHealth>().ConfigureRuntime(5);tracked.gameObject.SetActive(true);yield return 1.3f;
            Check(tracked.GetComponent<EnemyLootCarrier>().LifeId!=old&&map.TracksEnemy(tracked),"Pooled network object registers fresh life automatically");
            Check(Enemies().Count(e=>Visible(display,e.transform))==3,"Pool reuse restores exactly three actual markers");Mark("pooledLives",Lives());
            while(!Stage("rejoined"))yield return .1f;Check(PhotonNetwork.CurrentRoom.PlayerCount==2,"Reconnected observer joins same room");Mark("done");yield return .6f;
        }else{
            while(!Stage("lives"))yield return .1f;yield return .4f;
            var map=UnityEngine.Object.FindObjectsOfType<ToolPickup>().Single(p=>p.name.StartsWith("NetworkTestMap"));
            Check(Enemies().Length==3&&Valid(map)&&Lives()==(string)PhotonNetwork.CurrentRoom.CustomProperties["lives"],"Both clients agree on all automatic persistent identities");
            Check(snapshots>0,"Tracking RPC counter observes actual received snapshots");Mark("initialObserved");
            while(!Stage("moved"))yield return .1f;yield return .4f;var tracked=Enemies()[0];
            Check(Vector2.Distance(new Vector2(tracked.transform.position.x,tracked.transform.position.z),new Vector2(0,8))<.2f,"Peer receives actual enemy position through existing synchronization");
            int before=snapshots;yield return 2.3f;Check(snapshots==before,"No identity RPCs during unchanged lifecycle across two cleanup intervals");Mark("motionObserved");
            while(!Stage("outside"))yield return .1f;yield return .3f;
            Check(tracked.transform.position.x>24&&map.TracksEnemy(tracked),"Peer preserves identity while enemy is outside holder radius");Mark("outsideObserved");
            while(!Stage("returned"))yield return .1f;yield return .3f;
            Check(Mathf.Abs(tracked.transform.position.x)<.2f&&map.TracksEnemy(tracked),"Peer sees re-entry with same persistent identity");Mark("returnObserved");
            while(!Stage("dead"))yield return .1f;yield return .3f;
            Check(!tracked.IsAlive&&!map.TracksEnemy(tracked),"Peer removes dead enemy identity");Mark("deadObserved");
            while(!Stage("preparePool"))yield return .1f;
            string old=tracked.GetComponent<EnemyLootCarrier>().LifeId;tracked.gameObject.SetActive(false);tracked.GetComponent<NetworkHealth>().ConfigureRuntime(5);tracked.gameObject.SetActive(true);Mark("peerPoolReady");
            while(!Stage("pooledLives"))yield return .1f;yield return .3f;
            Check(tracked.GetComponent<EnemyLootCarrier>().LifeId!=old&&Valid(map)&&Lives()==(string)PhotonNetwork.CurrentRoom.CustomProperties["pooledLives"],"Peer reconstructs fresh pooled identity without stale tracking");Mark("poolObserved");
            PhotonNetwork.Disconnect();while(PhotonNetwork.IsConnected)yield return .1f;yield return .3f;
            PhotonNetwork.ConnectUsingSettings();while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;PhotonNetwork.JoinRoom(cfg.room+"-map24-lifecycle");while(!PhotonNetwork.InRoom)yield return .1f;yield return 1.5f;
            map=UnityEngine.Object.FindObjectsOfType<ToolPickup>().Single(p=>p.name.StartsWith("NetworkTestMap"));
            Check(Enemies().Length==3&&Valid(map)&&Lives()==(string)PhotonNetwork.CurrentRoom.CustomProperties["pooledLives"],"Reconnect reconstructs all latest pooled lives from buffered snapshots");
            Check(!display||!display.HasMapAccess,"Reconnect does not grant observer Map access");Mark("rejoined");while(!Stage("done"))yield return .1f;
        }
        Check(errors==0,"No new lifecycle Play Mode errors or exceptions");
    }
}



