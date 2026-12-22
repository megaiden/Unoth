using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using Behaviors;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Radar;

[InitializeOnLoad]
public static class UnityRadarBridgePhotonTests
{
    [Serializable] class Config { public string appId,room; }
    static IEnumerator routine; static double resume,deadline; static int passed,errors;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);passed++;Debug.Log("BRIDGE_PHOTON_PASS "+text);}
    static void Mark(string key)=>PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable{{"bridgeTest_"+key,true}});
    static bool Has(string key)=>PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey("bridgeTest_"+key);
    static UnityRadarBridgePhotonTests(){EditorApplication.update+=Tick;}
    public static void Run(){
        UnityElevatorRegressionTests.Run();SessionState.SetBool("ElevatorRegression",false);
        UnityEngine.Object.FindObjectOfType<RadarOnlyBridge>().enabled=true;
        UnityEngine.Object.DestroyImmediate(GameObject.Find("MapAcceptanceNaika"));
        var pickup=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar);
        pickup.enabled=true;PrefabUtility.SaveAsPrefabAsset(pickup.gameObject,"Assets/Resources/BridgeTestMap.prefab");pickup.enabled=false;
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());SessionState.SetBool("RadarBridgePhoton",true);
    }
    static void Tick(){if(!SessionState.GetBool("RadarBridgePhoton",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+300;}
        if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Photon timeout "+PhotonNetwork.NetworkClientState);
        foreach(var pickup in UnityEngine.Object.FindObjectsOfType<ToolPickup>())UnityRadarBridgeTests.Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);
        if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Check(errors==0,"No new Photon runtime exceptions");Debug.Log("BRIDGE_PHOTON_COMPLETE "+passed);PhotonNetwork.Disconnect();EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);PhotonNetwork.Disconnect();EditorApplication.Exit(1);}}
    static GameObject Spawn(bool master,RadarOnlyBridge bridge){
        var actor=PhotonNetwork.Instantiate("Naika",new Vector3(-14,1,7),Quaternion.Euler(59.44f,0,0));
        actor.GetComponent<PlayerActionsBehaviour>().SetMovementLock(PlayerMovementLockReason.Map,true);
        UnityRadarBridgeTests.Stand(actor,bridge.MapFootprints[master?7:9].source);return actor;
    }
    static bool Hidden(RadarOnlyBridge bridge)=>bridge.GetComponentsInChildren<MeshRenderer>().All(r=>!r.enabled)&&bridge.MapFootprints.All(b=>b.source.enabled&&!b.source.isTrigger);
    static IEnumerator Checks(){
        Application.runInBackground=true;yield return .2f;
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception)errors++;};
        foreach(var enemy in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())enemy.gameObject.SetActive(false);
        var bridge=UnityEngine.Object.FindObjectOfType<RadarOnlyBridge>();Check(Hidden(bridge),"Bridge initially hidden with all colliders solid");
        var cfg=JsonUtility.FromJson<Config>(File.ReadAllText("PhotonTestConfig.json"));
        PhotonNetwork.GameVersion="unoth-mapbridge-ownership-20261205";
        PhotonNetwork.ConnectUsingSettings(new AppSettings{AppIdRealtime=cfg.appId,FixedRegion="us",UseNameServer=true});
        while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
        PhotonNetwork.JoinOrCreateRoom(cfg.room+"-bridge",new RoomOptions{MaxPlayers=2,IsVisible=false},TypedLobby.Default);
        while(!PhotonNetwork.InRoom)yield return .1f;bool master=PhotonNetwork.IsMasterClient;
        var actor=Spawn(master,bridge);var holder=actor.GetComponent<PlayerToolHolder>();var map=actor.GetComponent<PlayerMapDisplay>();
        yield return .5f;float standingY=actor.transform.position.y;
        if(master){
            var item=PhotonNetwork.InstantiateRoomObject("BridgeTestMap",actor.transform.position,Quaternion.identity).GetComponent<ToolPickup>();
            yield return .2f;Check(item.MasterTryAssignToHolder(holder),"Master acquires physical Radar");
            var sword=PhotonNetwork.InstantiateRoomObject("Prefabs/DynamicItems/SwordPickup",actor.transform.position,Quaternion.identity).GetComponent<ToolPickup>();
            yield return .1f;Check(holder.HasToolType(ToolType.Sword)||sword.MasterTryAssignToHolder(holder),"Master obtains actual Sword alongside Radar");holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Sword));yield return .3f;
            Check(holder.SelectedTool==ToolType.Sword&&map.CanShowRadarBridges&&UnityRadarBridgeTests.BridgeVertices(map,false)>0&&Hidden(bridge),"Master with Sword selected sees cyan map bridge but never 3D blocks");Mark("masterOwns");
            while(!Has("peerObserved"))yield return .1f;
            Check(PhotonNetwork.CurrentRoom.PlayerCount==2,"Two real Photon clients connected");
            Check(Mathf.Abs(actor.transform.position.y-standingY)<.05f,"Master stands on invisible solid bridge during peer join");
            UnityRadarBridgeTests.Capture(actor.GetComponent<PlayerActionsBehaviour>().camera,"Photon-master-radar");
            var receiver=UnityEngine.Object.FindObjectsOfType<PlayerToolHolder>().Single(p=>p.photonView.Owner!=null&&p.photonView.Owner!=PhotonNetwork.LocalPlayer);
            var peerSword=PhotonNetwork.InstantiateRoomObject("Prefabs/DynamicItems/SwordPickup",receiver.transform.position,Quaternion.identity).GetComponent<ToolPickup>();
            yield return .2f;Check(receiver.HasToolType(ToolType.Sword)||peerSword.MasterTryAssignToHolder(receiver),"Peer receives Sword before Radar transfer");
            holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Radar));
            Check(holder.TryDropSelectedItem(),"Master requests normal network Radar drop");
            while(holder.HasToolType(ToolType.Radar))yield return .1f;yield return .2f;
            Check(!map.CanShowRadarBridges&&Hidden(bridge),"Former owner immediately loses map bridge, physics intact");Mark("dropped");
            while(!Has("peerOwns"))yield return .1f;
            Check(!map.HasMapAccess&&Hidden(bridge),"Peer ownership never reveals master map or 3D geometry");
            var remote=UnityEngine.Object.FindObjectsOfType<PlayerToolHolder>().Single(p=>p.photonView.Owner!=null&&p.photonView.Owner!=PhotonNetwork.LocalPlayer);
            Check(remote.HasToolType(ToolType.Radar),"Master agrees peer owns same physical Radar");
            var remoteBody=remote.GetComponent<Rigidbody>();Check(Mathf.Abs(remote.transform.position.y-standingY)<.08f,"Peer's real bridge standing height synchronizes to master");
            remote.GetComponent<PlayerHealth>().MasterRespawnFull(0);Check(remote.GetComponent<PlayerHealth>().MasterTakeDamage(999),"Master applies actual death to peer");Mark("killed");
            while(!Has("respawnChecked"))yield return .1f;Mark("finish");while(!Has("peerDone"))yield return .1f;
        }else{
            while(!Has("masterOwns"))yield return .1f;yield return .4f;
            Check(!map.CanShowRadarBridges&&!map.HasMapAccess&&Hidden(bridge),"Joining peer never inherits master's map or bridge visibility");
            Check(Mathf.Abs(actor.transform.position.y-standingY)<.05f,"Peer simultaneously stands on same invisible bridge");
            UnityRadarBridgeTests.Capture(actor.GetComponent<PlayerActionsBehaviour>().camera,"Photon-peer-no-radar");Mark("peerObserved");
            while(!Has("dropped"))yield return .1f;
            var item=UnityEngine.Object.FindObjectsOfType<ToolPickup>().Single(p=>p.name.StartsWith("BridgeTestMap"));
            while(!item.IsAvailable)yield return .1f;
            // Walk up to the dropped physical item; Master still validates normal pickup distance/authority.
            UnityRadarBridgeTests.Position(actor,item.transform.position+new Vector3(.4f,.9f,0));yield return .5f;
            item.photonView.RPC("RPC_RequestPickup",RpcTarget.MasterClient,holder.photonView.ViewID);
            while(!holder.HasToolType(ToolType.Radar))yield return .1f;
            holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Sword));UnityRadarBridgeTests.Stand(actor,bridge.MapFootprints[9].source);yield return .4f;
            Check(holder.SelectedTool==ToolType.Sword&&map.CanShowRadarBridges&&UnityRadarBridgeTests.BridgeVertices(map,false)>0&&Hidden(bridge),"Actual pickup RPC transfers cyan map bridge to peer with Sword selected");
            Check(map.ToggleExpandedMap(),"Non-master holder opens existing expanded map");yield return .2f;
            Check(UnityRadarBridgeTests.BridgeVertices(map,true)>0,"Non-master expanded map includes actual bridge footprint");
            UnityRadarBridgeTests.Capture(actor.GetComponent<PlayerActionsBehaviour>().camera,"Photon-peer-transferred-map");map.CloseExpandedMap();
            Check(UnityEngine.Object.FindObjectsOfType<ToolPickup>().Count(p=>p.name.StartsWith("BridgeTestMap"))==1,"Transfer preserves one physical Radar identity");Mark("peerOwns");
            while(!Has("killed"))yield return .05f;yield return .15f;
            Check(!map.CanShowRadarBridges&&Hidden(bridge),"Death clears local map bridge without revealing world");
            yield return 3f;
            Check(!actor.GetComponent<PlayerHealth>().IsDead&&map.CanShowRadarBridges==holder.HasToolType(ToolType.Radar)&&Hidden(bridge),"Actual respawn matches retained physical Radar after existing random-one-item death drop");Mark("respawnChecked");
            while(!Has("finish"))yield return .1f;Mark("peerDone");yield return .5f;
        }
    }
}
