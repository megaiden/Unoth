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
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Combat;

[InitializeOnLoad]
public static class UnityMap24PhotonTests
{
    [Serializable] class Config{public string appId,room;}
    static IEnumerator routine;static double deadline,resume;static int passed,exceptions;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);passed++;Debug.Log("MAP24_PHOTON_PASS "+text);}
    static void Set(object o,string n,object value)=>o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(o,value);
    static UnityMap24PhotonTests(){EditorApplication.update+=Tick;}
    public static void Run(){
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        var map=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar);
        PrefabUtility.SaveAsPrefabAsset(map.gameObject,"Assets/Resources/NetworkTestMap.prefab");
        foreach(var b in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!(b is PhotonView))b.enabled=false;
        foreach(var item in UnityEngine.Object.FindObjectsOfType<ToolPickup>())foreach(var collider in item.GetComponentsInChildren<Collider>())collider.enabled=false;
        EditorSceneManager.SaveScene(scene);SessionState.SetBool("Map24Photon",true);EditorApplication.EnterPlaymode();
    }
    static void Tick(){
        if(!SessionState.GetBool("Map24Photon",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+180;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Timeout state="+PhotonNetwork.NetworkClientState);
            foreach(var item in UnityEngine.Object.FindObjectsOfType<ToolPickup>())Set(item,"nextLocalRequestTime",float.PositiveInfinity);
            if(Time.timeAsDouble<resume)return;
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float delay?delay:0);return;}
            Debug.Log("MAP24_PHOTON_COMPLETE "+passed);Finish(0);
        }catch(Exception e){Debug.LogError("MAP24_PHOTON_FAIL "+e);Finish(1);}
    }
    static void Finish(int code){SessionState.SetBool("Map24Photon",false);PhotonNetwork.Disconnect();EditorApplication.Exit(code);}
    static bool Stage(string key)=>PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(key);
    static void Mark(string key)=>PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable{{key,true}});
    static void Move(GameObject actor,Vector3 pos){actor.transform.position=pos;actor.GetComponent<Rigidbody>().position=pos;Physics.SyncTransforms();}
    static IEnumerator Checks(){
        Application.runInBackground=true;
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception)exceptions++;};
        var cfg=JsonUtility.FromJson<Config>(File.ReadAllText("PhotonTestConfig.json"));
        PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime=cfg.appId;PhotonNetwork.PhotonServerSettings.AppSettings.FixedRegion="us";
        PhotonNetwork.GameVersion="unoth-map24-20261121";PhotonNetwork.ConnectUsingSettings();
        while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
        PhotonNetwork.JoinOrCreateRoom(cfg.room+"-map24",new RoomOptions{MaxPlayers=2,IsVisible=false},TypedLobby.Default);
        while(!PhotonNetwork.InRoom)yield return .1f;
        bool master=PhotonNetwork.IsMasterClient;
        var actor=PhotonNetwork.Instantiate("Naika",new Vector3(master?-11:-14,.5f,6),Quaternion.Euler(60,0,0));
        actor.GetComponent<PlayerActionsBehaviour>().enabled=false;actor.GetComponent<Rigidbody>().isKinematic=true;
        actor.GetComponent<PlayerToolHolder>().enabled=false;actor.GetComponent<PlayerInteractor>().enabled=false;
        var holder=actor.GetComponent<PlayerToolHolder>();var display=actor.GetComponent<PlayerMapDisplay>();
        while(PhotonNetwork.CurrentRoom.PlayerCount<2||UnityEngine.Object.FindObjectsOfType<PlayerMapDisplay>().Count(p=>p.photonView.ViewID>1000)<2)yield return .1f;
        Check(actor.GetComponents<PlayerRadarAbility>().Length==1,"Actual network Naika includes input consumer");
        Check(!display.HasMapAccess,"No global map access");
        if(master){
            var pickup=PhotonNetwork.InstantiateRoomObject("NetworkTestMap",actor.transform.position+Vector3.right*.5f,Quaternion.identity).GetComponent<ToolPickup>();
            var thief=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Spider_Brown",new Vector3(-10,0,6),Quaternion.identity).GetComponent<EnemyLootCarrier>();
            var tracked=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Goblin_Sword",new Vector3(-10,0,8),Quaternion.identity).GetComponent<EnemyAIController>();
            foreach(var enemy in new[]{thief.GetComponent<EnemyAIController>(),tracked}){Set(enemy,"detectionRadius",.1f);Set(enemy,"patrolSpeed",0f);Set(enemy,"chaseSpeed",0f);}
            yield return .3f;
            Check(display.CarriedMapItem==pickup||pickup.MasterTryAssignToHolder(holder),"Master picks up unique physical Map");
            while(!display.IsRoomDiscovered("entry")||!pickup.TracksEnemy(tracked))yield return .1f;
            Check(display.ToggleExpandedMap(),"Physical owner opens local overlay");
            yield return .3f;
            Check(UnityMap23Tests.VisibleChests(display)==0,"Starting holder sees no out-of-range treasure markers");
            Check(!display.IsRoomDiscovered("northeast"),"Global treasures do not reveal upper rooms");
            Mark("owned");while(!Stage("peerObservedOwner"))yield return .1f;
            actor.GetComponent<PlayerHealth>().MasterTakeDamage(99,thief.GetComponent<EnemyAIController>());yield return .4f;
            Check(pickup.IsEnemyCarried&&pickup.Carrier==thief&&thief.IsEmpowered,"Authority commits Map theft once");
            Check(!display.HasMapAccess&&!display.IsExpanded,"Theft removes UI access immediately");
            Check(holder.FindSlotContainingTool(ToolType.Radar)<0,"Map removed from dead inventory");
            Mark("stolen");while(!Stage("peerRejoined"))yield return .1f;
            thief.GetComponent<NetworkHealth>().MasterTakeDamage(999);yield return .5f;
            Check(pickup.IsAvailable&&!pickup.IsEnemyCarried&&!thief.IsEmpowered,"Carrier death releases one original pickup");
            Check(!pickup.MasterReleaseFromCarrier(),"Authority rejects duplicate recovery");
            Check(pickup.HasMapDiscovery("Orgate","entry")&&pickup.TracksEnemy(tracked),"Recovery preserves discovery and other enemy tracking");
            Mark("released");while(!Stage("peerRecovered"))yield return .1f;
            Check(!display.HasMapAccess&&pickup.IsTaken,"Only peer now owns physical Map");
            Check(UnityEngine.Object.FindObjectsOfType<ToolPickup>().Count(p=>p.name.StartsWith("NetworkTestMap"))==1,"No duplicated Map spawned");
            var chest=UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Interactables.ChestInteractable>().Where(c=>!c.IsOpen&&c.transform.position.y>1).OrderBy(c=>c.transform.position.x).First();
            Move(actor,chest.transform.position+new Vector3(.5f,.5f,0));chest.Interact(holder);yield return .8f;
            Check(chest.IsOpen,"Master opens actual Orgate chest through authoritative interaction");Mark("chestOpened");
            while(!Stage("peerChestObserved"))yield return .1f;
            tracked.GetComponent<NetworkHealth>().MasterTakeDamage(999);Mark("trackedDied");
            while(!Stage("peerDone"))yield return .1f;Mark("done");
            while(PhotonNetwork.CurrentRoom.PlayerCount>1)yield return .1f;yield return .8f;
            Check(pickup.IsAvailable&&!pickup.IsEnemyCarried,"Map holder disconnect returns original item safely");
            Check(pickup.HasMapDiscovery("Orgate","entry"),"Disconnect recovery retains discovery state");
        }else{
            while(!Stage("owned"))yield return .1f;yield return .4f;
            var pickup=UnityEngine.Object.FindObjectsOfType<ToolPickup>().Single(p=>p.name.StartsWith("NetworkTestMap"));
            var thief=UnityEngine.Object.FindObjectsOfType<EnemyLootCarrier>().Single(e=>e.name.StartsWith("Spider_Brown")&&e.photonView.InstantiationId>0);
            var tracked=UnityEngine.Object.FindObjectsOfType<EnemyAIController>().Single(e=>e.name.StartsWith("Goblin_Sword")&&e.photonView.InstantiationId>0);
            Check(!display.HasMapAccess&&!display.IsExpanded,"Peer does not inherit owner's map UI");
            Check(pickup.HasMapDiscovery("Orgate","entry")&&pickup.TracksEnemy(tracked),"Peer receives item discovery and stable enemy life tracking");
            Mark("peerObservedOwner");while(!Stage("stolen"))yield return .1f;yield return .5f;
            Check(pickup.Carrier==thief&&pickup.IsTaken&&thief.IsEmpowered,"Peer agrees on authoritative loot carrier");
            Check(thief.LootCount==1&&Mathf.Abs(thief.SpeedMultiplier-1.2f)<.001f,"Peer sees one buff, not stacking");
            Check(thief.transform.Find("StolenEquipmentAura").GetComponent<LineRenderer>().enabled,"Persistent world aura visible on non-master client");
            Check(!display.HasMapAccess,"Theft grants no map to teammate");
            Check(Mathf.Abs(thief.GetComponent<NetworkHealth>().EffectiveMaxHealth-4.05f)<.001f&&Mathf.Abs(thief.GetComponent<NetworkHealth>().EffectiveHealth-4.05f)<.01f,"Peer has exact 35 percent HP cap and authoritative HP");
            Mark("peerObservedTheft");
            PhotonNetwork.Disconnect();while(PhotonNetwork.IsConnected)yield return .1f;yield return .3f;
            PhotonNetwork.ConnectUsingSettings();while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
            PhotonNetwork.JoinRoom(cfg.room+"-map24");while(!PhotonNetwork.InRoom)yield return .1f;yield return 1f;
            actor=PhotonNetwork.Instantiate("Naika",new Vector3(-14,.5f,6),Quaternion.Euler(60,0,0));
            actor.GetComponent<PlayerActionsBehaviour>().enabled=false;actor.GetComponent<Rigidbody>().isKinematic=true;
            actor.GetComponent<PlayerToolHolder>().enabled=false;actor.GetComponent<PlayerInteractor>().enabled=false;
            holder=actor.GetComponent<PlayerToolHolder>();display=actor.GetComponent<PlayerMapDisplay>();
            pickup=UnityEngine.Object.FindObjectsOfType<ToolPickup>().Single(p=>p.name.StartsWith("NetworkTestMap"));
            thief=UnityEngine.Object.FindObjectsOfType<EnemyLootCarrier>().Single(e=>e.name.StartsWith("Spider_Brown")&&e.photonView.InstantiationId>0);
            tracked=UnityEngine.Object.FindObjectsOfType<EnemyAIController>().Single(e=>e.name.StartsWith("Goblin_Sword")&&e.photonView.InstantiationId>0);
            yield return .5f;
            Check(pickup.Carrier==thief&&thief.IsEmpowered&&thief.transform.Find("StolenEquipmentAura").GetComponent<LineRenderer>().enabled,"Rejoined observer reconstructs carrier and aura from authoritative snapshots");
            Check(pickup.TracksEnemy(tracked)&&pickup.HasMapDiscovery("Orgate","entry"),"Rejoined observer restores Map knowledge without granting access");Mark("peerRejoined");
            while(!Stage("released"))yield return .1f;yield return .3f;
            Check(pickup.IsAvailable&&!pickup.IsEnemyCarried&&!thief.IsEmpowered,"Peer observes release and aura removal");
            Move(actor,new Vector3(pickup.transform.position.x-.4f,.5f,pickup.transform.position.z));yield return .3f;
            pickup.photonView.RPC("RPC_RequestPickup",RpcTarget.MasterClient,holder.photonView.ViewID);
            while(!holder.HasToolType(ToolType.Radar))yield return .1f;yield return .3f;
            Check(display.HasMapAccess&&display.CarriedMapItem==pickup&&pickup.MapDetectionRadius==24,"Peer recovers original Map and configured range via actual pickup RPC");
            Check(display.IsRoomDiscovered("entry")&&pickup.TracksEnemy(tracked),"Transferred Map preserves enemy tracking and discovery");
            Move(actor,new Vector3(54.7f,4.5f,-4.72f));yield return .3f;
            Check(display.ToggleExpandedMap(),"New legitimate holder opens map");yield return .3f;
            Check(UnityMap23Tests.VisibleChests(display)==2,"Transferred Map detects two nearby chests at new holder position");display.CloseExpandedMap();
            Check(!actor.GetComponent<PlayerActionsBehaviour>().IsMovementLocked,"Map close restores peer movement");Mark("peerRecovered");
            while(!Stage("chestOpened"))yield return .1f;
            Check(display.ToggleExpandedMap(),"Peer reopens unified Map after authoritative chest opening");yield return .4f;
            Check(UnityMap23Tests.VisibleChests(display)==1,"Opened nearby chest disappears on other client and distant treasures stay hidden");display.CloseExpandedMap();Mark("peerChestObserved");
            while(!Stage("trackedDied"))yield return .1f;yield return 1.2f;
            Check(!pickup.TracksEnemy(tracked),"Tracked death removed on peer without map position RPCs");
            Check(PhotonNetwork.CurrentRoom.PlayerCount==2,"Two independent clients remain connected");Mark("peerDone");
            while(!Stage("done"))yield return .1f;
            PhotonNetwork.Disconnect();while(PhotonNetwork.IsConnected)yield return .1f;
        }
        Check(exceptions==0,"No Photon Play Mode exceptions");
    }
}

