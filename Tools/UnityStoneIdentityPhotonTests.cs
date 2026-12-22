using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Photon.Pun;
using Photon.Realtime;
using Unoth.DemoGameplay.Combat;

[InitializeOnLoad]
public static class UnityStoneIdentityPhotonTests
{
    [Serializable] class Config { public string appId,room;public bool host; }
    static IEnumerator routine;static double resume,deadline;static int passed,errors;
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;Debug.Log("STONE_NET_PASS "+message);}
    static void Mark(string key)=>PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable{{"stone_test_"+key,true}});
    static bool Has(string key)=>PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey("stone_test_"+key);
    static DestructibleStoneStructure Stone(string name)=>UnityEngine.Object.FindObjectsOfType<DestructibleStoneStructure>().Single(s=>s.name==name);
    static UnityStoneIdentityPhotonTests(){EditorApplication.update+=Tick;}
    public static void Run(){
        UnityStoneIdentityTests.Prepare();
        foreach(var script in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!(script is DestructibleStoneStructure)&&!(script is PhotonView))script.enabled=false;
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());SessionState.SetBool("StoneIdentityPhoton",true);EditorApplication.EnterPlaymode();
    }
    static void Tick(){if(!SessionState.GetBool("StoneIdentityPhoton",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+360;}
        if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Photon test timeout "+PhotonNetwork.NetworkClientState);
        if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Check(errors==0,"No new Photon exceptions/errors");Debug.Log("STONE_NET_COMPLETE "+passed);PhotonNetwork.Disconnect();EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);PhotonNetwork.Disconnect();EditorApplication.Exit(1);}}
    static IEnumerator Checks(){
        Application.runInBackground=true;yield return .2f;
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception||t==LogType.Error)errors++;};
        var cfg=JsonUtility.FromJson<Config>(File.ReadAllText("StonePhotonTestConfig.json"));
        PhotonNetwork.GameVersion="stone-view-20261206-v1";
        PhotonNetwork.ConnectUsingSettings(new AppSettings{AppIdRealtime=cfg.appId,FixedRegion="us",UseNameServer=true});
        while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
        PhotonNetwork.JoinOrCreateRoom(cfg.room,new RoomOptions{MaxPlayers=2,IsVisible=false},TypedLobby.Default);
        while(!PhotonNetwork.InRoom)yield return .1f;
        var a=Stone("Medieval_Chimney_Small");var b=Stone("Medieval_Chimney_Small (3)");
        var ids=UnityEngine.Object.FindObjectsOfType<DestructibleStoneStructure>().Select(s=>s.photonView.ViewID).ToArray();
        Check(ids.All(i=>i>0)&&ids.Distinct().Count()==6,"Six valid independent live PhotonView identities");
        if(cfg.host){
            Check(PhotonNetwork.IsMasterClient,"Initial client owns master authority");
            a.MasterTakeDamage(1);Check(a.CurrentHealth==3,"Master damages one scene stone before peer joins");
            File.WriteAllText(Path.Combine(UnityStoneIdentityTests.Output,"Photon-host-ready.txt"),"ready");
            while(!Has("peerReady"))yield return .1f;
            Check(PhotonNetwork.CurrentRoom.PlayerCount==2,"Two real Photon clients in same room");
            b.MasterTakeDamage(1);yield return .25f;
            // Replayed reliable event must not repeat damage, dust or sound.
            b.photonView.RPC("RPC_StoneState",RpcTarget.Others,3,1,0,b.transform.position);
            b.photonView.RPC("RPC_StoneState",RpcTarget.Others,3,1,0,b.transform.position);
            Mark("duplicateSent");while(!Has("dedupChecked"))yield return .1f;
            b.MasterChargeImpact(b.GetComponentInChildren<Collider>(),b.transform.position);yield return .2f;b.MasterTakeDamage(1);
            Check(a.CurrentHealth==3&&b.IsDestroyed,"Independent mixed damage destroys only B");Mark("bDestroyed");
            while(!Has("destructionChecked"))yield return .1f;
            PhotonNetwork.SetMasterClient(PhotonNetwork.PlayerListOthers.Single());
            while(!Has("newMasterFinished"))yield return .1f;
            Check(a.IsDestroyed&&b.IsDestroyed,"Old master receives new master's destruction");
            Check(a.PresentedImpactCount==4&&b.PresentedImpactCount==3,"Each live event presents exactly once on old master");
            PhotonNetwork.LeaveRoom(false);while(PhotonNetwork.InRoom||!PhotonNetwork.IsConnectedAndReady)yield return .1f;
            EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Multiplayer/Orgate.unity",new LoadSceneParameters(LoadSceneMode.Single));yield return .4f;
            a=Stone("Medieval_Chimney_Small");b=Stone("Medieval_Chimney_Small (3)");
            Check(a.CurrentHealth==4&&b.CurrentHealth==4,"Fresh scene components start intact before reconnect snapshot");
            PhotonNetwork.JoinRoom(cfg.room);while(!PhotonNetwork.InRoom)yield return .1f;yield return .7f;
            Check(a.IsDestroyed&&b.IsDestroyed,"Reconnect with fresh components reconstructs destroyed state from promoted master");
            Check(a.PresentedImpactCount==0&&b.PresentedImpactCount==0,"Late snapshots do not replay old audio or debris");
            Check(!a.GetComponentInChildren<Collider>().enabled&&!b.GetComponentInChildren<Collider>().enabled,"Reconnect restores removed blocking collision");Mark("reconnectDone");
            while(!Has("peerFinished"))yield return .1f;
        }else{
            Check(!PhotonNetwork.IsMasterClient,"Second real client starts as peer");yield return .8f;
            Check(a.CurrentHealth==3&&b.CurrentHealth==4,"Late join silently receives damaged A and intact B");
            Check(a.PresentedImpactCount==0,"Late join does not replay historical impact");
            b.MasterTakeDamage(99);Check(b.CurrentHealth==4,"Non-master cannot author structural damage");Mark("peerReady");
            while(!Has("duplicateSent"))yield return .1f;yield return .3f;
            Check(b.CurrentHealth==3&&b.PresentedImpactCount==1,"Duplicate RPC revision produces one damage presentation");Mark("dedupChecked");
            while(!Has("bDestroyed"))yield return .1f;yield return .3f;
            Check(a.CurrentHealth==3&&b.IsDestroyed&&b.PresentedImpactCount==3,"Mixed damage health, crack stages and collapse synchronized once");
            Check(!b.GetComponentInChildren<Collider>().enabled,"Remote destruction removes same collider");Mark("destructionChecked");
            while(!PhotonNetwork.IsMasterClient)yield return .1f;yield return .3f;
            Check(a.CurrentHealth==3&&b.IsDestroyed,"Master switch preserves damaged and destroyed states");
            for(int i=0;i<3;i++){a.MasterTakeDamage(1);yield return .15f;}
            Check(a.IsDestroyed&&a.PresentedImpactCount==3,"Promoted master continues remaining three sword hits");Mark("newMasterFinished");
            while(!Has("reconnectDone"))yield return .1f;
            Check(PhotonNetwork.CurrentRoom.PlayerCount==2&&a.IsDestroyed&&b.IsDestroyed,"Promoted master serves fresh reconnect without resurrection");Mark("peerFinished");yield return .3f;
        }
        Check(UnityEngine.Object.FindObjectsOfType<DestructibleStoneStructure>().Where(s=>s!=a&&s!=b).All(s=>s.CurrentHealth==4),"Other four stones remain independently intact");
        Check(!PhotonNetwork.CurrentRoom.CustomProperties.Keys.Cast<object>().Any(k=>k.ToString().StartsWith("stone:")),"No custom stone identity room properties created");
    }
}
