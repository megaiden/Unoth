using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Photon.Pun;
using Behaviors;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;

public static partial class UnityPlayerWeaponsTests
{
    static IEnumerator BowEdgeChecks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var movement=actor.GetComponent<PlayerActionsBehaviour>();movement.enabled=false;movement.Body.isKinematic=true;
        actor.GetComponent<PlayerInteractor>().enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);
        var pickup=Pickup("Prefabs/DynamicItems/BowPickup");Check(pickup.MasterTryAssignToHolder(holder),"Explicit-child Bow pickup assigned");yield return .1f;Set(bow,"focused",true);
        for(int i=0;i<8;i++){
            float angle=i*Mathf.PI/4;Vector2 stick=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            bow.AimFromStick(stick);Set(movement,"moveVector",new Vector3(-stick.y,0,stick.x));
            Vector3 aim=bow.Aim;bow.AimFromStick(Vector2.one*.05f);
            Check(Vector3.Dot(aim,new Vector3(stick.x,0,stick.y))>.999f&&bow.Aim==aim,"Simulated right stick independent of left stick; deadzone retains angle "+i);
        }
        bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(bow.IsCharging,"Simulated RT press starts charge");
        int before=bow.ShotsSpawned;bow.ProcessBowButton(false);Check(bow.ShotsSpawned==before+1,"Simulated RT same-frame tap shoots exactly once");
        bow.ProcessBowButton(false);Check(bow.ShotsSpawned==before+1,"Repeated released input does not duplicate");
        bow.ProcessBowButton(true);bow.ProcessBowButton(false);Check(!bow.IsCharging&&bow.ShotsSpawned==before+1,"Release during cooldown is not buffered");yield return .95f;
        Check(bow.ShotsSpawned==before+1,"Cooldown expiry does not fire without fresh input");
        bow.ProcessBowButton(true,true);Check(!bow.IsCharging,"Mouse UI press does not start a shot");bow.ProcessBowButton(false);
        bow.ProcessBowButton(true);yield return .1f;Check(bow.IsCharging,"Draw remains held until explicit release");bow.ProcessBowButton(false);yield return .95f;
        int safeShots=bow.ShotsSpawned;
        Check(bow.BeginDraw(),"Begin before stun");actor.GetComponent<PlayerStatusController>().MasterApply(PlayerStatusType.Stun,.15f);yield return .03f;
        Check(!bow.IsCharging&&!bow.ReleaseShot()&&bow.ShotsSpawned==safeShots,"Stun cancels charge without phantom shot");yield return .2f;
        Check(bow.BeginDraw(),"Begin before focus loss");Call(bow,"OnApplicationFocus",false);Check(!bow.ReleaseShot(),"Focus loss cancels charge");Call(bow,"OnApplicationFocus",true);
        Check(bow.BeginDraw(),"Begin before death");int deadShots=bow.ShotsSpawned;
        actor.GetComponent<PlayerDeathRespawn>().enabled=false;
        actor.GetComponent<PlayerHealth>().MasterTakeDamage(999);yield return .03f;
        Check(!bow.IsCharging&&!bow.ReleaseShot()&&bow.ShotsSpawned==deadShots,"Death cancels shot and restores no stale release");
        actor.GetComponent<PlayerHealth>().MasterRespawnFull(0);actor.GetComponent<PlayerStatusController>().MasterClearAll();yield return .03f;
        Check(bow.CanStart,"Respawn restores Bow readiness");Check(bow.BeginDraw(),"Begin before owner callback");
        bow.OnOwnerChange(null,null);Check(!bow.IsCharging&&!bow.ReleaseShot(),"Owner change cancels pending shot");
        Check(bow.BeginDraw(),"Begin before Master switch");bow.OnMasterClientSwitched(null);Check(!bow.ReleaseShot(),"Master migration cancels unresolved charge");
        // Deliberately exercise PUN's real room/ownership guards, without connecting.
        var client=PhotonNetwork.NetworkingClient;var oldRoom=client.CurrentRoom;var stateField=client.GetType().GetField("state",Flags);var oldState=stateField.GetValue(client);var view=actor.GetComponent<PhotonView>();int controller=view.ControllerActorNr;
        try{
            var room=new Photon.Realtime.Room("bow-authority-test",new Photon.Realtime.RoomOptions());room.masterClientId=PhotonNetwork.LocalPlayer.ActorNumber+100;
            client.CurrentRoom=room;stateField.SetValue(client,Photon.Realtime.ClientState.Joined);view.ControllerActorNr=PhotonNetwork.LocalPlayer.ActorNumber+101;
            Check(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient&&!view.IsMine,"Local harness enters non-owner/non-master PUN state");
            Check(!bow.BeginDraw(),"Non-owner cannot charge");
            Vector3 aim=bow.Aim;bow.SetAim(Vector3.up);Check(bow.Aim==aim,"Non-owner cannot drive owner aim");
            Set(bow,"masterDrawing",true);Set(bow,"masterSequence",99);int count=bow.ShotsSpawned;
            Call(bow,"AcceptRelease",99,Vector3.forward,1.35f);Check(count==bow.ShotsSpawned,"Non-master cannot create damage projectile");
        }finally{client.CurrentRoom=oldRoom;stateField.SetValue(client,oldState);view.ControllerActorNr=controller;}
        // Enemy gate is used by actual player arrows (no weak-point bypass).
        foreach(var a in UnityEngine.Object.FindObjectsOfType<PlayerArrowProjectile>())UnityEngine.Object.Destroy(a.gameObject);
        var enemy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/BattleShip_SpikesDemon"),new Vector3(8,0,8),Quaternion.identity);
        enemy.GetComponent<Unoth.DemoGameplay.Enemies.EnemyAIController>().enabled=false;enemy.GetComponent<Unoth.DemoGameplay.Enemies.SpikesDemonCharge>().enabled=false;
        var hp=enemy.GetComponent<NetworkHealth>();Set(hp,"damageable",false);int original=hp.CurrentHealth;
        var arrow=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/PlayerArrow"),enemy.transform.position+Vector3.up,Quaternion.identity).GetComponent<PlayerArrowProjectile>();
        arrow.Initialize(new object[]{arrow.transform.position,Vector3.forward,18f,.25f,0,Time.timeAsDouble});Call(arrow,"Impact",enemy.GetComponent<Collider>());
        Check(hp.CurrentHealth==original,"Player arrow respects protected BattleShip health gate");
        UnityEngine.Object.Destroy(enemy);yield return .02f;
        // Actual four-way asset assignment and consistent feet origin in imported sprites.
        foreach(string key in new[]{"idle","walk","draw","hold","release","recover"}){
            var clips=(AnimationClip[])Get(bow,key);Check(clips.Length==4&&clips.All(c=>c!=null),"Four assigned "+key+" clips");
            foreach(var clip in clips){
                var binding=AnimationUtility.GetObjectReferenceCurveBindings(clip).Single();var sprites=AnimationUtility.GetObjectReferenceCurve(clip,binding).Select(k=>(Sprite)k.value).ToArray();
                Check(sprites.All(s=>s!=null&&s.name!="NaikaBow_145"),"No missing or stray frame in "+clip.name);
                float[] feet=sprites.Select(s=>-s.pivot.y/s.pixelsPerUnit).ToArray();
                Check(feet.Max()-feet.Min()<.065f,"Authored stride stays within6.5px ground baseline "+clip.name);
            }
        }
        Debug.Log("COMBAT_BOW_EDGES_SCOPE simulated normalized stick/trigger + local PUN guards; no physical hardware or live room");
    }
    public static void BowOrgate()
    {
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
        typeof(UnityCombatExpansionTests).GetMethod("Remap",flags).Invoke(null,null);
        typeof(UnityCombatExpansionTests).GetMethod("Scene",flags).Invoke(null,null);
        Physics.SyncTransforms();
        foreach(var candidate in new[]{new Vector3(-20.6f,4,8.25f),new Vector3(-23.4f,4,8.25f),new Vector3(-20.6f,4,7.05f)})
            if(Physics.Raycast(candidate,Vector3.down,out RaycastHit floor,10,~0,QueryTriggerInteraction.Ignore))
                Debug.Log("COMBAT_BOW_PLACEMENT "+floor.point.ToString("F3")+" ground="+floor.collider.name);
        var actor=UnityEngine.Object.FindObjectOfType<PlayerBowCombat>().gameObject;actor.name="LifecycleNaika";actor.transform.position+=Vector3.up;
        foreach(var b in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!b.transform.IsChildOf(actor.transform))b.enabled=false;
        Directory.CreateDirectory("Assets/Resources");
        if(Resources.Load<ServerSettings>("PhotonServerSettings")==null)AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ServerSettings>(),"Assets/Resources/PhotonServerSettings.asset");
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),"Assets/BowOrgateTest.unity");
        SessionState.SetBool("BowVisual",true);SessionState.SetBool("PlayerWeapons",true);EditorApplication.EnterPlaymode();
    }
    static IEnumerator BowVisualChecks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var movement=actor.GetComponent<PlayerActionsBehaviour>();movement.enabled=false;movement.Body.isKinematic=true;actor.GetComponent<PlayerInteractor>().enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);
        var cam=movement.camera;Screen.SetResolution(1920,1080,false);cam.targetTexture=new RenderTexture(1920,1080,24);cam.aspect=16f/9f;
        yield return .1f;Set(bow,"focused",true);
        var pickup=Pickup("Prefabs/DynamicItems/BowPickup");Check(pickup.MasterTryAssignToHolder(holder),"Orgate real Bow pickup");yield return .05f;
        var dirs=new[]{Vector3.back,Vector3.forward,Vector3.left,Vector3.right};var names=new[]{"Down","Up","Left","Right"};
        for(int d=0;d<4;d++){
            Set(movement,"moveVector",dirs[d]);yield return .03f;bow.SetAim(dirs[d]);Set(movement,"moveVector",Vector3.zero);yield return .03f;BowCapture(cam,"Orgate-"+names[d]+"-Idle");
            Set(movement,"moveVector",dirs[d]);actor.transform.position+=dirs[d]*.15f;yield return .05f;BowCapture(cam,"Orgate-"+names[d]+"-Walk");
            Check(bow.BeginDraw(),"Orgate draw "+names[d]);yield return .2f;BowCapture(cam,"Orgate-"+names[d]+"-Draw");yield return 1.25f;BowCapture(cam,"Orgate-"+names[d]+"-Hold");
            Check(bow.ReleaseShot(),"Orgate release "+names[d]);yield return .03f;BowCapture(cam,"Orgate-"+names[d]+"-Release");yield return .12f;BowCapture(cam,"Orgate-"+names[d]+"-Recovery");yield return .8f;
        }
        Time.captureFramerate=0; // Damage blinking uses realtime; keep visual-test and status clocks aligned.
        // Actual shared action sprites retain camera-scoped ice through the damage blink.
        var status=actor.GetComponent<PlayerStatusController>();var frost=actor.GetComponent<FrozenPresentation>();var health=actor.GetComponent<PlayerHealth>();
        var swordItem=Pickup("Prefabs/DynamicItems/SwordPickup");Check(swordItem.MasterTryAssignToHolder(holder),"Orgate Sword collected alongside Bow");
        var lamp=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Lamp&&!p.IsTaken);
        lamp.transform.position=actor.transform.position+Vector3.right*.5f;Check(lamp.MasterTryAssignToHolder(holder),"Orgate Lamp collected alongside Bow");
        holder.TrySelectSlot(holder.FindSlotContainingPickup(pickup.PickupId));
        status.MasterApply(PlayerStatusType.Frozen,2.8f);Check(health.MasterTakeDamage(1),"Damage blink during freeze accepted");
        yield return .12f;BowCapture(cam,"Orgate-FrozenBlink");yield return 1.1f;
        Check(bow.BeginDraw(),"Frozen Bow draws after damage blink");yield return .15f;BowCapture(cam,"Orgate-FrozenBow");
        Check(actor.GetComponent<PlayerSwordCombat>().TryAttack(),"Frozen Sword interrupts Bow");yield return .2f;BowCapture(cam,"Orgate-FrozenSword");yield return .4f;
        Check(actor.GetComponent<PlayerInteractor>().TryInteract(GameplayAction.Lamp),"Frozen Lamp works with selected Bow");yield return .1f;BowCapture(cam,"Orgate-FrozenLamp");yield return .4f;
        Check(status.IsFrozen&&frost.IsVisible,"Frozen visual survives all equipment poses");
        status.MasterClearAll();status.MasterApply(PlayerStatusType.Frozen,.15f);Set(health,"nextAllowedDamageTime",0d);health.MasterTakeDamage(1);yield return .2f;
        Check(!status.IsFrozen&&!frost.IsVisible,"Ice expiry during damage blink clears tint");yield return 1.1f;
        BowCapture(cam,"Orgate-IceExpired");Check(!actor.GetComponent<SpriteRenderer>().forceRenderingOff,"Damage blink restores source visibility after ice expiry");
        // Real camera ray projection and independent movement; these use the same
        // screen-aim method as mouse input, with an explicit deterministic pointer.
        Vector3 target=bow.Socket+new Vector3(4,0,3);bow.AimAtScreen(cam,cam.WorldToScreenPoint(target));
        Check(Vector3.Dot(bow.Aim,(target-bow.Socket).normalized)>.995f,"Actual local camera maps mouse screen point to arbitrary planar aim");
        Vector3 committed=bow.Aim;Set(movement,"moveVector",Vector3.left);yield return .03f;
        Check(Vector3.Dot(committed,bow.Aim)>.999f,"WASD movement direction does not overwrite Bow aim");
        BowCapture(cam,"Orgate-MouseAim");
        Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);Check(holder.TryDropSelectedItem(),"Orgate Bow drop");yield return .02f;BowCapture(cam,"Orgate-Dropped");yield return 1.05f;
        Check(pickup.MasterTryAssignToHolder(holder),"Orgate Bow reacquire");yield return .02f;Check(bow.CanStart,"Orgate Bow immediately usable");BowCapture(cam,"Orgate-Reacquired");
    }
    static void BowCapture(Camera cam,string name)
    {
        string path=Path.GetFullPath("../../Evidence");Directory.CreateDirectory(path);
        Canvas.ForceUpdateCanvases();cam.Render();var old=RenderTexture.active;RenderTexture.active=cam.targetTexture;
        var tex=new Texture2D(1920,1080,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1920,1080),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(path,"NaikaBow-"+name+".png"),tex.EncodeToPNG());UnityEngine.Object.Destroy(tex);RenderTexture.active=old;
    }
    // The original pre-balance Bow assertions are superseded by physical balance,
    // ownership/edge, combined equipment and Orgate suites. Keep the old entry point useful.
    static IEnumerator BowChecks() => BowBalanceChecks();
}
