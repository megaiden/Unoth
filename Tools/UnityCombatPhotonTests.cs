using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using Behaviors;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Dungeon;

// Two independent editors, real PUN transport and actual copied game prefabs.
[InitializeOnLoad]
public static partial class UnityCombatPhotonTests
{
    [Serializable] public class Config { public string appId, room; }
    const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;
    static IEnumerator routine; static double deadline,resume; static int passed;
    static readonly System.Collections.Generic.HashSet<string> arrows=new System.Collections.Generic.HashSet<string>();
    static readonly System.Collections.Generic.HashSet<int> preparedAI=new System.Collections.Generic.HashSet<int>();
    static bool sawHurt, sawRemoteLamp;
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);passed++;Debug.Log("PHOTON_PASS "+text);}
    static UnityCombatPhotonTests(){EditorApplication.update+=Tick;}
    public static void Run()
    {
        var flags=BindingFlags.NonPublic|BindingFlags.Static;
        typeof(UnityCombatExpansionTests).GetMethod("Remap",flags).Invoke(null,null);
        typeof(UnityCombatExpansionTests).GetMethod("Scene",flags).Invoke(null,null);
        var lamp=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Lamp);
        PrefabUtility.SaveAsPrefabAsset(lamp.gameObject,"Assets/Resources/NetworkTestLamp.prefab");
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="NetworkTestFloor";floor.transform.position=new Vector3(0,-.5f,0);floor.transform.localScale=new Vector3(100,1,100);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),"Assets/NetworkTest.unity");
        SessionState.SetBool("CombatPhoton",true);EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if(!SessionState.GetBool("CombatPhoton",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){deadline=EditorApplication.timeSinceStartup+150;routine=SessionState.GetBool("EnemyPhoton",false)?EnemyChecks():Checks();}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Network acceptance timed out: "+PhotonNetwork.NetworkClientState);
            foreach(var arrow in UnityEngine.Object.FindObjectsOfType<PlayerArrowProjectile>()){
                var view=arrow.GetComponent<PhotonView>();arrows.Add(view.ViewID+":"+view.InstantiationData[5]);
            }
            foreach(var shot in UnityEngine.Object.FindObjectsOfType<EnemyProjectile>()){
                if(shot.name.StartsWith("Ice"))enemyIceIds.Add(shot.GetComponent<PhotonView>().ViewID);
                else enemyArrowIds.Add(shot.GetComponent<PhotonView>().ViewID);
            }
            foreach(var pose in UnityEngine.Object.FindObjectsOfType<PlayerActionPresentation>())
                if(!pose.GetComponent<PhotonView>().IsMine && pose.IsUsingLamp)sawRemoteLamp=true;
            foreach(var ai in UnityEngine.Object.FindObjectsOfType<EnemyAIController>()){
                sawHurt |= ai.IsBowHitstunned;
                if(PhotonNetwork.IsMasterClient && preparedAI.Add(ai.GetInstanceID())){
                    // Stationary range fixture; keep real AI timers, reactions and network updates running.
                    Set(ai,"detectionRadius",.01f);Set(ai,"patrolSpeed",0f);Set(ai,"chaseSpeed",0f);Set(ai,"waitUntil",float.PositiveInfinity);
                }
            }
            if(Time.timeAsDouble<resume)return;
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float s?s:0);return;}
            Debug.Log("PHOTON_TWO_CLIENT_PASS "+passed+" local role="+(PhotonNetwork.IsMasterClient?"master":"peer"));Finish(0);
        }catch(Exception e){Debug.LogError("PHOTON_TEST_FAILED "+e.Message);Finish(1);}
    }
    static void Finish(int code){SessionState.SetBool("CombatPhoton",false);PhotonNetwork.Disconnect();EditorApplication.Exit(code);}
    static bool Stage(string key)=>PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(key);
    static void Mark(string key)=>PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable{{key,true}});
    static IEnumerator Checks()
    {
        Application.runInBackground=true;Time.captureFramerate=0;
        var config=JsonUtility.FromJson<Config>(File.ReadAllText("PhotonTestConfig.json"));
        PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime=config.appId;
        PhotonNetwork.PhotonServerSettings.AppSettings.FixedRegion="us";
        PhotonNetwork.GameVersion="unoth-combat-acceptance-20261112";
        PhotonNetwork.ConnectUsingSettings();
        double connectDeadline=EditorApplication.timeSinceStartup+55;
        while(!PhotonNetwork.IsConnectedAndReady){if(EditorApplication.timeSinceStartup>connectDeadline)throw new Exception("BLOCKED: connection to Photon did not become ready; state="+PhotonNetwork.NetworkClientState);yield return .1f;}
        PhotonNetwork.JoinOrCreateRoom(config.room,new RoomOptions{MaxPlayers=2,IsVisible=false,EmptyRoomTtl=0},TypedLobby.Default);
        while(!PhotonNetwork.InRoom)yield return .1f;
        while(PhotonNetwork.CurrentRoom.PlayerCount!=2)yield return .1f;
        Check(PhotonNetwork.PlayerList.Length==2,"Two distinct clients joined private test room");
        Debug.Log("PHOTON_ROOM room="+PhotonNetwork.CurrentRoom.Name+" actor="+PhotonNetwork.LocalPlayer.ActorNumber+" master="+PhotonNetwork.MasterClient.ActorNumber);
        bool master=PhotonNetwork.IsMasterClient;
        var local=PhotonNetwork.Instantiate("Naika",master?Vector3.right*10:Vector3.zero,Quaternion.Euler(60,0,0));
        local.GetComponent<PlayerActionsBehaviour>().enabled=false;local.GetComponent<PlayerToolHolder>().enabled=false;local.GetComponent<PlayerInteractor>().enabled=false;
        var localBow=local.GetComponent<PlayerBowCombat>();Set(localBow,"input",null);Set(localBow,"focused",true);
        while(UnityEngine.Object.FindObjectsOfType<PlayerBowCombat>().Length<2)yield return .1f;
        Check(UnityEngine.Object.FindObjectsOfType<PlayerBowCombat>().Count(b=>b.photonView.IsMine)==1,"Exactly one local Naika with correct owner");
        Check(UnityEngine.Object.FindObjectsOfType<PlayerBowCombat>().Count(b=>!b.photonView.IsMine)==1,"Exactly one remote Naika visible on independent client");
        Debug.Log("PHOTON_OWNERS local="+local.GetComponent<PhotonView>().ViewID+" remote="+UnityEngine.Object.FindObjectsOfType<PlayerBowCombat>().Single(b=>!b.photonView.IsMine).photonView.ViewID);
        var owner=UnityEngine.Object.FindObjectsOfType<PlayerBowCombat>().Single(b=>b.photonView.OwnerActorNr!=PhotonNetwork.MasterClient.ActorNumber);
        var holder=owner.GetComponent<PlayerToolHolder>();
        if(master){
            var enemy=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Goblin_Sword",new Vector3(0,0,-4),Quaternion.identity).GetComponent<NetworkHealth>();
            var item=PhotonNetwork.InstantiateRoomObject("Prefabs/DynamicItems/BowPickup",Vector3.right*.7f+Vector3.up*.55f,Quaternion.identity).GetComponent<ToolPickup>();
            yield return .2f;Check(holder.FindSlotContainingPickup(item.PickupId)>=0 || item.MasterTryAssignToHolder(holder),"Master assigns actual Bow to remote owner");yield return .3f;
            var lamp=PhotonNetwork.InstantiateRoomObject("NetworkTestLamp",Vector3.right*.7f+Vector3.up*.55f,Quaternion.identity).GetComponent<ToolPickup>();yield return .2f;
            Check(holder.FindSlotContainingPickup(lamp.PickupId)>=0 || lamp.MasterTryAssignToHolder(holder),"Master assigns actual Lamp after Bow");Mark("equipped");
            while(!Stage("drawing"))yield return .05f;yield return .3f;
            Check(owner.IsCharging&&Vector3.Dot(owner.Aim,Vector3.back)>.99f,"Remote charging and precise aim arrive through PUN stream");
            var actionSprite=owner.GetComponent<PlayerActionPresentation>().CharacterSprites[1];
            Check(actionSprite.enabled&&actionSprite.sprite!=null,"Remote player renders authored Bow action sprite");
            var markerFacing=(Vector3)typeof(PlayerMapDisplay).GetMethod("MarkerFacing",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{owner.transform});
            Check(Vector3.Dot(markerFacing,Vector3.back)>.99f,"Remote minimap direction uses replicated Bow aim");
            while(!Stage("released"))yield return .05f;yield return 1f;
            Check(Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.25f))<.001f,"One full remote arrow applies exactly0.25 authoritative damage");
            Check(arrows.Count==1,"Master observes exactly one network arrow for one release");
            Check(sawHurt&&!enemy.GetComponent<EnemyAIController>().IsBowHitstunned&&enemy.GetComponent<EnemyAIController>().State!=EnemyAIState.Hurt,"Master sees single micro-stun followed by AI resume");
            enemy.GetComponent<EnemyAIController>().enabled=false; // Keep the later transfer range target stationary after verifying real recovery.
            owner.GetComponent<PlayerStatusController>().MasterApply(PlayerStatusType.Frozen,2.8f);Mark("ice");
            var door=PhotonNetwork.InstantiateRoomObject("Prefabs/DynamicItems/ChargeBreakableDoor",Vector3.right*6,Quaternion.identity).GetComponent<ChargeBreakableDoor>();yield return .2f;
            var collider=door.GetComponent<Collider>();Check(door.MasterChargeImpact(collider,100),"Master charge breaks actual door");Mark("door");
            while(!Stage("peerVerified"))yield return .1f;
            Check(PhotonNetwork.CurrentRoom.PlayerCount==2,"Both clients remained connected through damage ice and door replication");
            Mark("transferReady");
            while(!Stage("dropped"))yield return .05f;
            var myHolder=local.GetComponent<PlayerToolHolder>();
            Check(!item.MasterTryAssignToHolder(myHolder),"Master rejects pickup from10 metres away");
            local.GetComponent<Rigidbody>().position=new Vector3(item.transform.position.x+.6f,0,item.transform.position.z);Physics.SyncTransforms();
            Check(item.MasterTryAssignToHolder(myHolder),"Other client collects transferred Bow inside1.5 metres");yield return .3f;
            local.transform.position=Vector3.zero;local.GetComponent<Rigidbody>().position=Vector3.zero;Physics.SyncTransforms();yield return .05f;
            localBow.ProcessBowButton(false);localBow.ProcessBowButton(true);Check(localBow.IsCharging,"Transferred Bow immediately accepts new owner input");localBow.SetAim(enemy.GetComponent<Collider>().bounds.center-localBow.Socket);
            Debug.Log("PHOTON_TRANSFER_TRAJECTORY body="+local.GetComponent<Collider>().bounds+" socket="+localBow.Socket+" aim="+localBow.Aim+" enemy="+enemy.GetComponent<Collider>().bounds+" overlap="+string.Join(",",Physics.OverlapSphere(localBow.Socket,.06f).Select(c=>c.name+":"+c.isTrigger)));
            localBow.ProcessBowButton(false);
            foreach(var arrow in UnityEngine.Object.FindObjectsOfType<PlayerArrowProjectile>())Debug.Log("PHOTON_TRANSFER_ARROW pos="+arrow.transform.position+" aim="+arrow.Direction+" firstHits="+string.Join(",",Physics.SphereCastAll(arrow.transform.position,.055f,arrow.Direction,5).Select(h=>h.collider.name+":"+h.distance)));
            yield return 1f;
            Check(arrows.Count==2&&Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.35f))<.001f,"Transferred owner's single quick arrow applies exactly0.10 damage: arrows="+arrows.Count+" hp="+enemy.EffectiveHealth+" shots="+localBow.ShotsSpawned+" target="+enemy.transform.position);
            var sword=PhotonNetwork.InstantiateRoomObject("Prefabs/DynamicItems/SwordPickup",Vector3.up*.55f+Vector3.right*.7f,Quaternion.identity).GetComponent<ToolPickup>();
            Check(sword.MasterTryAssignToHolder(myHolder),"Transferred owner collects Sword");
            var myLamp=PhotonNetwork.InstantiateRoomObject("NetworkTestLamp",Vector3.up*.55f+Vector3.right*.7f,Quaternion.identity).GetComponent<ToolPickup>();
            Check(myLamp.MasterTryAssignToHolder(myHolder),"Transferred owner collects Lamp");yield return .1f;
            Check(local.GetComponent<PlayerSwordCombat>().TryAttack(),"Transferred owner can use carried Sword F");yield return .6f;
            Check(local.GetComponent<PlayerInteractor>().TryInteract(GameplayAction.Lamp),"Transferred owner can use carried Lamp R");Mark("transferred");
            while(!Stage("transferVerified"))yield return .1f;
            Mark("disconnectNow");while(PhotonNetwork.CurrentRoom.PlayerCount!=1)yield return .1f;
            Check(localBow.IsCarried&&myHolder.HasToolType(ToolType.Lamp),"Remaining client retains transferred inventory after peer disconnect");
            enemy.MasterTakeFractionalDamage(.1f);Check(Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.45f))<.001f,"Remaining master continues applying authoritative damage");
            while(!Stage("rejoined"))yield return .1f;
            Check(PhotonNetwork.CurrentRoom.PlayerCount==2,"Peer reconnected to same room");
            PhotonNetwork.SetMasterClient(PhotonNetwork.PlayerList.Single(p=>p.ActorNumber!=PhotonNetwork.LocalPlayer.ActorNumber));
            while(PhotonNetwork.IsMasterClient)yield return .1f;
            Check(!PhotonNetwork.IsMasterClient,"Former master acknowledges live master migration");
            while(!Stage("newMasterVerified"))yield return .1f;
            yield return .3f;Check(Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.55f))<.001f,"Former master receives new master's authoritative health snapshot");
            Mark("complete");yield return 1f;
        }else{
            while(!Stage("equipped")||!holder.HasToolType(ToolType.Bow)||!holder.HasToolType(ToolType.Lamp))yield return .05f;
            Check(holder.SelectedTool==ToolType.Lamp,"Remote inventory preserves actual Bow then Lamp pickup order");
            owner.ProcessBowButton(false);owner.ProcessBowButton(true);owner.SetAim(Vector3.back);
            Check(owner.IsCharging&&owner.MovementMultiplier==.5f,"Owner draws carried Bow while Lamp remains selected");Mark("drawing");yield return 1.6f;
            owner.ProcessBowButton(false);Check(owner.MovementMultiplier==1,"Owner immediately regains full movement on release");Mark("released");
            while(!Stage("ice"))yield return .05f;yield return .2f;
            Check(owner.GetComponent<PlayerStatusController>().IsFrozen&&owner.GetComponent<PlayerStatusController>().MovementMultiplier==.45f,"Remote player receives authoritative ice and45 percent movement");
            Check(arrows.Count==1&&sawHurt,"Peer observes same single arrow and replicated micro-stun");
            while(!Stage("door"))yield return .05f;yield return .4f;
            var door=UnityEngine.Object.FindObjectOfType<ChargeBreakableDoor>();Check(door!=null&&door.GetComponent<BreakableWall>().IsDestroyed&&!door.GetComponent<Collider>().enabled,"Peer receives broken door and passable collision");
            var enemy=UnityEngine.Object.FindObjectOfType<EnemyAIController>().GetComponent<NetworkHealth>();Check(Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.25f))<.001f,"Peer receives exactly same fractional health damage");
            yield return 2.8f;Check(!owner.GetComponent<PlayerStatusController>().IsFrozen,"Ice expires on remote owner without stale movement penalty");
            Check(local.GetComponent<PlayerInteractor>().TryInteract(GameplayAction.Lamp),"Original shooter can still use Lamp R after carried Bow shot");yield return .4f;
            Mark("peerVerified");while(!Stage("transferReady"))yield return .1f;
            holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Bow));Check(holder.TryDropSelectedItem(),"Original owner requests actual Bow drop");
            while(holder.HasToolType(ToolType.Bow))yield return .05f;
            owner.ProcessBowButton(false);owner.ProcessBowButton(true);Check(!owner.IsCharging&&!owner.IsCarried,"Original owner immediately loses Bow action eligibility after drop");Mark("dropped");
            while(!Stage("transferred"))yield return .05f;yield return .3f;
            Check(arrows.Count==2&&Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.35f))<.001f,"Original client observes transferred owner's single shot and matching damage");
            var recipient=UnityEngine.Object.FindObjectsOfType<PlayerToolHolder>().Single(h=>!h.photonView.IsMine);
            Check(recipient.HasToolType(ToolType.Bow)&&!holder.HasToolType(ToolType.Bow),"Both inventories agree on transferred Bow ownership");
            Check(sawRemoteLamp,"Remote Lamp action after transfer is visibly replicated");Mark("transferVerified");
            while(!Stage("disconnectNow"))yield return .1f;
            PhotonNetwork.Disconnect();while(PhotonNetwork.IsConnected)yield return .1f;yield return .5f;
            PhotonNetwork.ConnectUsingSettings();while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
            PhotonNetwork.JoinRoom(config.room);while(!PhotonNetwork.InRoom)yield return .1f;yield return .8f;
            var lateDoor=UnityEngine.Object.FindObjectOfType<ChargeBreakableDoor>();
            Check(lateDoor!=null&&lateDoor.GetComponent<BreakableWall>().IsDestroyed&&!lateDoor.GetComponent<Collider>().enabled,"Rejoined client reconstructs destroyed traversable door");
            var remaining=UnityEngine.Object.FindObjectsOfType<PlayerToolHolder>().Single();
            Check(remaining.HasToolType(ToolType.Bow)&&remaining.HasToolType(ToolType.Lamp),"Rejoined client reconstructs current transferred item state");
            enemy=UnityEngine.Object.FindObjectOfType<EnemyAIController>().GetComponent<NetworkHealth>();
            Check(Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.45f))<.001f,"Rejoined client receives current fractional health");Mark("rejoined");
            while(!PhotonNetwork.IsMasterClient)yield return .1f;
            Check(PhotonNetwork.IsMasterClient,"Rejoined client becomes actual elected master");
            enemy.MasterTakeFractionalDamage(.1f);Check(Mathf.Abs(enemy.EffectiveHealth-(enemy.MaxHealth-.55f))<.001f,"New master applies authoritative fractional damage after migration");Mark("newMasterVerified");
            while(!Stage("complete"))yield return .1f;
        }
    }
}
