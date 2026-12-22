using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using Behaviors;
using Unoth.DemoGameplay.Dungeon;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Combat;
[InitializeOnLoad]
public static class UnityElevatorPhotonTests
{
    [Serializable] class Config{public string appId,room;}
    const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;
    static IEnumerator routine;static double resume,deadline;static int passed;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);passed++;Debug.Log("ELEVATOR_PHOTON_PASS "+text);}
    static T Get<T>(object obj,string name)=>(T)obj.GetType().GetField(name,F).GetValue(obj);
    static void Mark(string key,object value)=>PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable{{key,value}});
    static bool Has(string key)=>PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(key);
    static UnityElevatorPhotonTests(){EditorApplication.update+=Tick;}
    public static void Run(){
        UnityElevatorRegressionTests.Run();SessionState.SetBool("ElevatorRegression",false);
        var actor=GameObject.Find("MapAcceptanceNaika");UnityEngine.Object.DestroyImmediate(actor);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        SessionState.SetBool("ElevatorPhoton",true);
    }
    static void Tick(){if(!SessionState.GetBool("ElevatorPhoton",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+400;}
        if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Photon timeout "+PhotonNetwork.NetworkClientState);
        if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Debug.Log("ELEVATOR_PHOTON_COMPLETE "+passed);PhotonNetwork.Disconnect();EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);PhotonNetwork.Disconnect();EditorApplication.Exit(1);}}
    static void Move(GameObject actor,Vector3 p){actor.transform.position=p;actor.GetComponent<Rigidbody>().position=p;actor.GetComponent<Rigidbody>().velocity=Vector3.zero;Physics.SyncTransforms();}
    static IEnumerator Checks(){
        Application.runInBackground=true;var cfg=JsonUtility.FromJson<Config>(File.ReadAllText("PhotonTestConfig.json"));
        PhotonNetwork.GameVersion="unoth-elevator-20261130";
        PhotonNetwork.ConnectUsingSettings(new Photon.Realtime.AppSettings{AppIdRealtime=cfg.appId,FixedRegion="us",UseNameServer=true});
        while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
        PhotonNetwork.JoinOrCreateRoom(cfg.room,new RoomOptions{MaxPlayers=2,IsVisible=false},TypedLobby.Default);
        while(!PhotonNetwork.InRoom)yield return .1f;
        bool master=PhotonNetwork.IsMasterClient;
        var actor=PhotonNetwork.Instantiate("Naika",new Vector3(-14,1,7),Quaternion.Euler(59.44f,0,0));
        var move=actor.GetComponent<PlayerActionsBehaviour>();var body=actor.GetComponent<Rigidbody>();move.SetMovementLock(PlayerMovementLockReason.Map,true);
        actor.GetComponent<PlayerHealth>().MasterRespawnFull(1000);
        foreach(var e in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())e.gameObject.SetActive(false);
        while(PhotonNetwork.CurrentRoom.PlayerCount<2)yield return .1f;
        foreach(var listener in UnityEngine.Object.FindObjectsOfType<AudioListener>())listener.enabled=listener==actor.GetComponentInChildren<AudioListener>();
        var elevators=UnityEngine.Object.FindObjectsOfType<DungeonPitElevator>().Where(e=>e.enabled).ToArray();
        var elevator=elevators.Single(e=>e.name=="wall_box (18)");var platform=elevator.GetComponent<Rigidbody>();
        Check(elevators.Length==6&&elevators.Select(e=>e.RoomPropertyKey).Distinct().Count()==6,"Six active elevators have independent stable identities");
        while(!elevator.IsActivated)yield return .1f;
        Check(Has(elevator.RoomPropertyKey),"EastPit activation reconstructed from real Photon room property");
        Check(!Get<Transform>(elevator,"topPoint").GetComponent<Collider>().enabled,"Destination marker cannot block rider");
        for(int turn=0;turn<2;turn++){
            bool rider=master==(turn==0);string stage="ride"+turn;
            if(rider){
                if(turn>0){while(!Has("ride0clear"))yield return .1f;while(UnityEngine.Object.FindObjectsOfType<PlayerActionsBehaviour>().Any(p=>p!=move&&Vector3.Distance(p.transform.position,platform.position)<5))yield return .1f;}
                Vector3 bottom=Get<Transform>(elevator,"bottomPoint").position;
                while(Vector3.Distance(platform.position,bottom)>.01f)yield return .05f;
                var support=elevator.GetComponents<Collider>().Single(c=>c.enabled&&!c.isTrigger);
                float rootToFoot=body.position.y-Unoth.DemoGameplay.World.PlanarCollisionProbe.PhysicsBounds(actor.GetComponent<Collider>()).min.y;
                Move(actor,new Vector3(platform.position.x,support.bounds.max.y+rootToFoot+.02f,platform.position.z));yield return .25f;
                Mark(stage+"view",actor.GetComponent<PhotonView>().ViewID);
                float relative=body.position.y-platform.position.y,maxDrift=0,minY=body.position.y,maxY=body.position.y;
                var probe=actor.AddComponent<ElevatorContactProbe>();var trace=new List<string>{"time,playerY,platformY,relativeY,standing,contacts"};
                for(int i=0;i<135;i++){yield return .1f;maxDrift=Mathf.Max(maxDrift,Mathf.Abs(body.position.y-platform.position.y-relative));minY=Mathf.Min(minY,body.position.y);maxY=Mathf.Max(maxY,body.position.y);trace.Add(string.Join(",",Time.timeAsDouble,body.position.y,platform.position.y,body.position.y-platform.position.y,Get<DungeonPitElevator>(move,"standingElevator")?.name,string.Join(";",probe.Contacts)));probe.Contacts.Clear();}
                Directory.CreateDirectory(Path.GetFullPath("../../ElevatorReview"));File.WriteAllLines(Path.GetFullPath("../../ElevatorReview/Photon-"+(master?"Master":"Peer")+".csv"),trace);
                Check(maxDrift<.12f&&maxY-minY>3.8f,(master?"Master":"Remote owner")+" physically rides full up/down cycle drift="+maxDrift);
                Mark(stage+"done",true);while(!Has(stage+"observed"))yield return .1f;
                Move(actor,new Vector3(-14,1,7));
                yield return .5f;Mark(stage+"clear",true);
            }else{
                while(!Has(stage+"view"))yield return .1f;
                int viewId=(int)PhotonNetwork.CurrentRoom.CustomProperties[stage+"view"];
                while(PhotonView.Find(viewId)==null)yield return .1f;
                var remote=PhotonView.Find(viewId).transform;float min=remote.position.y,max=remote.position.y;
                while(!Has(stage+"done")){min=Mathf.Min(min,remote.position.y);max=Mathf.Max(max,remote.position.y);yield return .1f;}
                Check(max-min>3.5f,"Other client observes synchronized actual vertical player travel");Mark(stage+"observed",true);
            }
            while(!Has(stage+"observed"))yield return .1f;
        }
        Mark(master?"masterDone":"peerDone",true);while(!Has(master?"peerDone":"masterDone"))yield return .1f;yield return .3f;
    }
}
