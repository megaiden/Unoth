using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using Behaviors;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Core;

[InitializeOnLoad]
public static class UnityMapPhotonTests
{
    [Serializable] class Config{public string appId,room;}
    static IEnumerator routine;static double deadline,resume;static int passed,exceptions;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);passed++;Debug.Log("MAP_PHOTON_PASS "+text);}
    static void Set(object o,string n,object value)=>o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(o,value);
    static UnityMapPhotonTests(){EditorApplication.update+=Tick;}
    public static void Run(){
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        var map=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar);
        PrefabUtility.SaveAsPrefabAsset(map.gameObject,"Assets/Resources/NetworkTestMap.prefab");
        foreach(var b in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!(b is PhotonView))b.enabled=false;
        foreach(var item in UnityEngine.Object.FindObjectsOfType<ToolPickup>())foreach(var collider in item.GetComponentsInChildren<Collider>())collider.enabled=false;
        EditorSceneManager.SaveScene(scene);SessionState.SetBool("MapPhoton",true);EditorApplication.EnterPlaymode();
    }
    static void Tick(){
        if(!SessionState.GetBool("MapPhoton",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+180;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Timeout state="+PhotonNetwork.NetworkClientState);
            foreach(var item in UnityEngine.Object.FindObjectsOfType<ToolPickup>())Set(item,"nextLocalRequestTime",float.PositiveInfinity);
            if(Time.timeAsDouble<resume)return;
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float delay?delay:0);return;}
            Debug.Log("MAP_PHOTON_COMPLETE "+passed);Finish(0);
        }catch(Exception e){Debug.LogError("MAP_PHOTON_FAIL "+e);Finish(1);}
    }
    static void Finish(int code){SessionState.SetBool("MapPhoton",false);PhotonNetwork.Disconnect();EditorApplication.Exit(code);}
    static bool Stage(string key)=>PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(key);
    static void Mark(string key)=>PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable{{key,true}});
    static void Move(GameObject actor,Vector3 pos){actor.transform.position=pos;actor.GetComponent<Rigidbody>().position=pos;Physics.SyncTransforms();}
    static IEnumerator Checks(){
        Application.runInBackground=true;
        Application.logMessageReceived+=(message,stack,type)=>{if(type==LogType.Exception)exceptions++;};
        var cfg=JsonUtility.FromJson<Config>(File.ReadAllText("PhotonTestConfig.json"));
        PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime=cfg.appId;PhotonNetwork.PhotonServerSettings.AppSettings.FixedRegion="us";
        PhotonNetwork.GameVersion="unoth-map-20261119";PhotonNetwork.ConnectUsingSettings();
        while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
        PhotonNetwork.JoinOrCreateRoom(cfg.room+"-map19",new RoomOptions{MaxPlayers=2,IsVisible=false},TypedLobby.Default);
        while(!PhotonNetwork.InRoom)yield return .1f;
        bool master=PhotonNetwork.IsMasterClient;
        var actor=PhotonNetwork.Instantiate("Naika",new Vector3(master?-11:-10,0,6),Quaternion.Euler(60,0,0));
        actor.GetComponent<PlayerActionsBehaviour>().enabled=false;actor.GetComponent<Rigidbody>().isKinematic=true;
        actor.GetComponent<PlayerToolHolder>().enabled=false;actor.GetComponent<PlayerInteractor>().enabled=false;
        var holder=actor.GetComponent<PlayerToolHolder>();var display=actor.GetComponent<PlayerMapDisplay>();
        while(PhotonNetwork.CurrentRoom.PlayerCount<2 || UnityEngine.Object.FindObjectsOfType<PlayerMapDisplay>().Count(p=>p.photonView.ViewID>1000)<2)yield return .1f;
        Check(display.DungeonDefinition!=null,"Actual Orgate and actual Naika map reference on independent client");
        Check(!display.HasMapAccess&&!display.ToggleExpandedMap(),"Non-carrier has no UI access");
        if(master){
            var pickup=PhotonNetwork.InstantiateRoomObject("NetworkTestMap",actor.transform.position+new Vector3(0,.6f,.5f),Quaternion.identity).GetComponent<ToolPickup>();
            Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);yield return .2f;
            Check(pickup.MasterTryAssignToHolder(holder),"Master assigns physical network Map");yield return .5f;
            Check(display.HasMapAccess&&display.IsRoomDiscovered("entry"),"Owner discovers entry on item");
            Check(display.ToggleExpandedMap(),"Owner opens local overlay");Mark("owned");
            while(!Stage("peerNoAccess"))yield return .1f;
            display.CloseExpandedMap();Move(actor,new Vector3(10,0,-33));
            while(!display.IsRoomDiscovered("secret_south"))yield return .1f;
            Mark("secret");while(!Stage("peerSecretSnapshot"))yield return .1f;
            Check(display.ToggleExpandedMap(),"Owner opens discovered map before transfer");
            holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Radar));Check(holder.TryDropSelectedItem(),"Drop open map uses authoritative inventory path");yield return .2f;
            Check(!display.HasMapAccess&&!display.IsExpanded&&!actor.GetComponent<PlayerActionsBehaviour>().IsMovementLocked,"Former owner loses UI and map lock");
            pickup.MasterPlaceInWorld(new Vector3(10.5f,.5f,-32));Mark("dropped");
            while(!Stage("peerAcquired"))yield return .1f;
            Check(!display.HasMapAccess&&pickup.HasMapDiscovery("Orgate","secret_south"),"Transfer retains discoveries without granting former owner UI");
            Mark("done");while(!Stage("peerDone"))yield return .1f;
        }else{
            while(!Stage("owned"))yield return .1f;yield return .3f;
            var pickup=UnityEngine.Object.FindObjectsOfType<ToolPickup>().Single(p=>p.name.StartsWith("NetworkTestMap"));
            Check(!display.HasMapAccess&&!display.IsExpanded,"Teammate carrying Map does not grant local access");
            var remote=UnityEngine.Object.FindObjectsOfType<PlayerMapDisplay>().Single(p=>p.photonView.ViewID>1000&&!p.photonView.IsMine);
            Check(!remote.IsExpanded,"Other client's overlay is not networked");Mark("peerNoAccess");
            while(!Stage("secret"))yield return .1f;yield return .3f;
            Check(pickup.HasMapDiscovery("Orgate","secret_south")&&!display.HasMapAccess,"Authoritative discovery snapshot received, still no map access");Mark("peerSecretSnapshot");
            while(!Stage("dropped"))yield return .1f;
            Move(actor,new Vector3(10,0,-32));yield return .6f;
            pickup.photonView.RPC("RPC_RequestPickup",RpcTarget.MasterClient,holder.photonView.ViewID);
            while(!holder.HasToolType(ToolType.Radar))yield return .1f;yield return .3f;
            Check(display.HasMapAccess&&display.CarriedMapItem==pickup,"Peer collects same Map through live pickup RPC");
            Check(display.IsRoomDiscovered("entry")&&display.IsRoomDiscovered("secret_south"),"Transferred discovery set preserved on peer");
            Check(display.ToggleExpandedMap(),"Transferred owner opens map");
            Check(!actor.GetComponent<GameplayInputRouter>().IsActionAvailable(GameplayAction.Sword),"Peer overlay blocks local attack");
            display.CloseExpandedMap();Check(!actor.GetComponent<PlayerActionsBehaviour>().IsMovementLocked,"Peer closing restores movement");Mark("peerAcquired");
            while(!Stage("done"))yield return .1f;
            Check(PhotonNetwork.CurrentRoom.PlayerCount==2,"Both independent Photon clients remained connected");Mark("peerDone");yield return .5f;
        }
        Check(exceptions==0,"No Play Mode exceptions on network client");
    }
}
