using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using UnityEditor;
using UnityEngine;
using Behaviors;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.World;

[InitializeOnLoad]
public static class UnityMap23Tests
{
    static IEnumerator routine;static double resume,deadline;static int passed,errors;
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,Flags).SetValue(o,v);
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;Debug.Log("PASS: "+message);}
    static UnityMap23Tests(){EditorApplication.update+=Tick;}
    public static void Run(){UnityOrgateMapTests.Run();SessionState.SetBool("OrgateMap",false);SessionState.SetBool("Map23",true);}
    static void Tick(){
        if(!SessionState.GetBool("Map23",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+240;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Map23 timeout");
            if(Time.timeAsDouble<resume)return;
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
            SessionState.SetBool("Map23",false);Debug.Log("COMBAT_MAP23_PASS "+passed);EditorApplication.Exit(0);
        }catch(Exception e){SessionState.SetBool("Map23",false);Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Capture(Camera camera,string name)=>typeof(UnityOrgateMapTests).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{camera,"Map23-"+name,1920,1080});
    static void Move(GameObject actor,Vector3 p){actor.transform.position=p;actor.GetComponent<Rigidbody>().position=p;Physics.SyncTransforms();}
    static bool Marker(PlayerMapDisplay map,Transform target,string kind)=> (bool)typeof(PlayerMapDisplay).GetMethod("CanShowMapMarker",Flags).Invoke(map,new object[]{target,Enum.Parse(typeof(PlayerMapDisplay).GetNestedType("MarkerKind",BindingFlags.NonPublic),kind)});
    static EnemyLootCarrier SpawnEnemy(string resource,Vector3 p){
        var obj=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/"+resource),p,Quaternion.identity);
        var ai=obj.GetComponent<EnemyAIController>();Set(ai,"detectionRadius",.1f);Set(ai,"patrolSpeed",0f);Set(ai,"chaseSpeed",0f);
        return obj.GetComponent<EnemyLootCarrier>();
    }
    static IEnumerator Checks(){
        Application.runInBackground=true;Time.captureFramerate=0;
        foreach(var pickup in UnityEngine.Object.FindObjectsOfType<ToolPickup>())Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception||t==LogType.Error)errors++;};
        var actor=GameObject.Find("MapAcceptanceNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        actor.GetComponent<PlayerInteractor>().enabled=false;
        var map=actor.GetComponent<PlayerMapDisplay>();var hp=actor.GetComponent<PlayerHealth>();
        var camera=move.camera;camera.targetTexture=new RenderTexture(1920,1080,24);camera.aspect=16f/9;
        Move(actor,new Vector3(-11,.5f,6));yield return .2f;
        Check(actor.GetComponents<PlayerRadarAbility>().Length==1,"Real Naika has exactly one active Radar input consumer");
        Check(!map.HasMapAccess&&!map.ToggleExpandedMap(),"No Map means no access");
        var item=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar&&!p.IsTaken);
        item.transform.position=actor.transform.position+Vector3.right*.4f;Physics.SyncTransforms();
        Check(item.MasterTryAssignToHolder(holder),"Physical Map pickup");yield return .2f;
        Check(map.IsRoomDiscovered("entry"),"Entry discovery stored on Map");
        Check(!map.CanShowRoom(map.DungeonDefinition.FindRoom("torches")),"Unvisited normal room hidden");
        Check(!map.CanShowRoom(map.DungeonDefinition.FindRoom("secret_south")),"Undiscovered secret hidden");
        Check(map.DungeonDefinition.rooms.Length==13&&map.DungeonDefinition.connections.Length==14,"13 authored zones and 14 connections preserved");
        Check(map.DungeonDefinition.logicalFloors.SequenceEqual(new[]{1,2}),"Only real logical 1F / 2F, no invented basement");
        Capture(camera,"Small-Visited");Check(map.ToggleExpandedMap(),"Owned Map opens");yield return .2f;Capture(camera,"Expanded-Visited");
        Check(!map.GetComponentsInChildren<UnityEngine.UI.Text>(true).Any(t=>t.name=="FloorSelector"||t.text.Contains("SCAN")),"No floor tabs or scan prompts");yield return .2f;
        var chests=UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Interactables.ChestInteractable>();
        Check(chests.Count(c=>Marker(map,c.transform,"Chest"))==4,"All four actual chests visible together before visiting, including secret");
        Check(!map.CanShowRoom(map.DungeonDefinition.FindRoom("northeast")),"Visible distant treasure reveals no room geometry");Capture(camera,"Unexplored-Treasures");
        Check(VisibleChests(map)==4,"Four real chest Images render in unified unexplored map");
        var inactiveChest=chests.First(c=>c.transform.position.y>1);
        inactiveChest.gameObject.SetActive(false);yield return 1.2f;
        Check(VisibleChests(map)==4,"Inactive real chest remains globally mapped without interaction registration");
        inactiveChest.gameObject.SetActive(true);yield return .2f;
        Check(VisibleChests(map)==4,"Reactivation does not duplicate chest icons");
        Check(actor.GetComponent<PlayerRadarAbility>().IsCooldownReady,"Global chest knowledge performed no Radar scan");
        yield return .1f;
        Check(Marker(map,chests.First(c=>c.transform.position.z<-27).transform,"Chest"),"Southern secret chest visible without discovering its room");
        Check(!map.CanShowConnection(map.DungeonDefinition.connections.First(c=>c.to=="secret_south"||c.from=="secret_south")),"Secret entrance geometry remains hidden");
        Rect initialBounds=map.MapWorldBounds(true);
        Check(initialBounds.Contains(new Vector2(10,-33))&&initialBounds.Contains(new Vector2(88,32)),"Full dungeon extent includes both southern secret and raised north-east chest");
        var index=Unoth.DemoGameplay.Radar.DungeonMapSceneIndex.For(actor.scene);
        Check(index.Mechanisms.Count>0&&index.Mechanisms.All(t=>t==null||!t.gameObject.activeInHierarchy||Marker(map,t,"Mechanism")),"Actual authored puzzle mechanisms eligible without room discovery");
        Check(map.GetComponentsInChildren<UnityEngine.UI.Image>().Any(i=>i.name=="RadarMarker_Mechanism"&&i.enabled),"Mechanism icons actually rendered");
        Check(!actor.GetComponent<PlayerRadarAbility>().TryScan(),"Legacy scan is isolated from authored dungeon Map");
        Move(actor,new Vector3(10,.5f,-15));yield return .3f;Capture(camera,"Southern-Treasure-Unexplored");
        Check(!map.IsRoomDiscovered("secret_south")&&VisibleChests(map)==4,"Naika north of hidden secret room sees its treasure");
        Move(actor,new Vector3(-11,.5f,6));yield return .2f;

        Check(map.DungeonDefinition.FloorAt(new Vector3(87.99f,2,31.54f))==2,"North-east chest on 2F");
        Check(map.DungeonDefinition.FloorAt(new Vector3(55.1f,4,-4.72f))==2,"Raised terrace chest on 2F");
        Check(map.DungeonDefinition.FloorAt(new Vector3(65.4f,2,12.78f))==2,"Eastern chest on 2F");
        Check(map.DungeonDefinition.FloorAt(new Vector3(10,-.4f,-15))==1,"Sunken 40cm floor remains 1F");
        map.CloseExpandedMap();
        var tracked=SpawnEnemy("Goblin_Sword",new Vector3(-10,0,6));yield return .3f;
        Check(Marker(map,tracked.transform,"Enemy"),"Enemy automatically visible without tracking request or scan");
        yield return 1.1f;Check(item.TracksEnemy(tracked.GetComponent<EnemyAIController>()),"Master automatically persists enemy identity without a scan request");
        tracked.transform.position=new Vector3(10,0,7);tracked.GetComponent<Rigidbody>().position=tracked.transform.position;Physics.SyncTransforms();yield return .3f;
        Check(item.TracksEnemy(tracked.GetComponent<EnemyAIController>())&&Marker(map,tracked.transform,"Enemy"),"Tracked enemy remains visible beyond initial range in unvisited room");
        Check(!map.CanShowRoom(map.DungeonDefinition.FindRoom("torches")),"Tracked enemy does not reveal room geometry");
        Move(actor,new Vector3(-2,.5f,7));
        Check(map.DungeonDefinition.FloorAt(actor.transform.position)==1,"Ground corridor is not classified as overhead walkway");
        // Discovery is throttled in real time, independent of captureFramerate.
        float corridorDeadline=Time.unscaledTime+1.2f;
        while(Time.unscaledTime<corridorDeadline)yield return .1f;
        var passage=map.DungeonDefinition.connections.First(c=>c.from=="entry"&&c.to=="torches");
        Check(map.CanShowConnection(passage)&&item.HasMapDiscovery("Orgate",Unoth.DemoGameplay.Radar.DungeonMapDefinition.ConnectionId(passage)),"Visited corridor persists on physical Map before next room is explored");
        Move(actor,new Vector3(-11,.5f,6));yield return .1f;
        tracked.transform.position=new Vector3(10,0,-33);tracked.GetComponent<Rigidbody>().position=tracked.transform.position;Physics.SyncTransforms();yield return .2f;
        Check(Marker(map,tracked.transform,"Enemy"),"Alive enemy remains visible inside unexplored secret, geometry stays hidden");
        tracked.transform.position=new Vector3(88,2,29);tracked.GetComponent<Rigidbody>().position=tracked.transform.position;Physics.SyncTransforms();yield return .2f;
        Check(map.ToggleExpandedMap(),"Unified enemy view opens");yield return .2f;
        Check(Marker(map,tracked.transform,"Enemy"),"Upper enemy visible without floor switching");map.CloseExpandedMap();
        string oldLife=tracked.LifeId;tracked.GetComponent<NetworkHealth>().MasterTakeDamage(999);yield return .2f;
        Check(!item.TracksEnemy(tracked.GetComponent<EnemyAIController>()),"Dead enemy immediately leaves tracking");
        tracked.gameObject.SetActive(false);tracked.GetComponent<NetworkHealth>().ConfigureRuntime(5);tracked.gameObject.SetActive(true);yield return .1f;
        Check(tracked.LifeId!=oldLife,"Pooled spawn receives a fresh life identity");yield return 1.1f;Check(item.TracksEnemy(tracked.GetComponent<EnemyAIController>()),"New active life automatically replaces old tracking without duplicate markers");
        UnityEngine.Object.Destroy(tracked.gameObject);
        Move(actor,new Vector3(10,.5f,-33));yield return .3f;
        Check(map.IsRoomDiscovered("secret_south"),"Entering secret reveals it on physical Map");
        Check(map.ToggleExpandedMap(),"Secret Map opens");yield return .1f;Capture(camera,"Secret-Discovered");map.CloseExpandedMap();
        Move(actor,new Vector3(88,2.5f,29));yield return .3f;
        Check(map.ToggleExpandedMap(),"Upper Map opens");
        Check(map.MapWorldBounds(true)==initialBounds,"Map framing remains fixed after upper/secret discovery");yield return .1f;Capture(camera,"Upper-Treasury");map.CloseExpandedMap();
        Move(actor,new Vector3(-11,.5f,6));yield return .2f;
        var spider=SpawnEnemy("Spider_Brown",new Vector3(-10,0,6));yield return .3f;
        var enemyHealth=spider.GetComponent<NetworkHealth>();int baseMax=enemyHealth.MaxHealth;
        enemyHealth.MasterTakeFractionalDamage(.5f);float ratio=enemyHealth.EffectiveHealth/baseMax;
        Check(ItemGroundPlacement.TryGround(actor.transform.position,out var ground),"Actual Orgate ground supports fallback");
        Check(ItemGroundPlacement.WalkableConnection(ground,spider.transform.position),"Carrier has walkable recovery path");
        Capture(camera,"Before-Theft");Check(map.ToggleExpandedMap(),"Map open at lethal hit");
        hp.MasterTakeDamage(99,spider.GetComponent<EnemyAIController>());yield return .1f;Capture(camera,"Activation-Pulse");yield return .1f;
        Check(item.IsEnemyCarried&&item.Carrier==spider,"Spider lethal hit steals actual physical Map");
        Check(holder.FindSlotContainingTool(ToolType.Radar)<0&&!map.HasMapAccess&&!map.IsExpanded,"Theft removes inventory access and closes overlay");
        Check(spider.IsEmpowered&&spider.LootCount==1,"Spider becomes item carrier");
        Check(Mathf.Abs(enemyHealth.EffectiveMaxHealth-baseMax*1.35f)<.001f&&Mathf.Abs(enemyHealth.EffectiveHealth/enemyHealth.EffectiveMaxHealth-ratio)<.001f,"Exact 35% maximum preserves fractional damage percentage");
        Check(Mathf.Abs(spider.SpeedMultiplier-1.2f)<.001f,"Speed bonus is 20%");yield return 1.1f;Capture(camera,"Empowered-Spider");
        Check(spider.transform.Find("StolenEquipmentAura").GetComponent<LineRenderer>().enabled&&!spider.transform.Find("TheftActivationPulse").GetComponent<LineRenderer>().enabled,"Persistent aura outlasts separate activation pulse");
        enemyHealth.MasterTakeDamage(999);yield return .2f;
        Check(!item.IsEnemyCarried&&item.IsAvailable&&!spider.IsEmpowered,"Carrier death releases physical item exactly once");
        Check(!item.MasterReleaseFromCarrier(),"Duplicate release rejected");
        Check(item.HasMapDiscovery("Orgate","secret_south"),"Stolen Map retains secret discovery");
        Check(ItemGroundPlacement.TryGround(item.transform.position,out var floor)&&item.transform.position.y-floor.y<1.1f,"Recovery is grounded within pickup reach");Capture(camera,"Recovered-Map");
        yield return 2.7f;Move(actor,item.transform.position+Vector3.left*.4f);yield return .2f;
        Check(holder.HasToolType(ToolType.Radar)||item.MasterTryAssignToHolder(holder),"Recovered Map can be collected (including normal trigger pickup)");yield return .2f;
        Check(map.IsRoomDiscovered("secret_south"),"New pickup retains discoveries");
        // A second theft on the same living enemy must accumulate identities without stacking buffs.
        Move(actor,new Vector3(-11,.5f,6));yield return .2f;
        var goblin=SpawnEnemy("Goblin_Bow",new Vector3(-10,0,6));yield return .2f;
        var arrow=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/ArrowProjectile"),new Vector3(-9,1,6),Quaternion.identity).GetComponent<EnemyProjectile>();
        arrow.MasterLaunch(Vector3.left,99,PlayerStatusType.Webbed,0,0,goblin.GetComponent<EnemyAIController>());
        Check(arrow.DamageSource==goblin.GetComponent<EnemyAIController>(),"Projectile retains shooter attribution");
        Set(hp,"nextAllowedDamageTime",0d);typeof(EnemyProjectile).GetMethod("Apply",Flags).Invoke(arrow,new object[]{hp});yield return .2f;
        Check(item.Carrier==goblin,"Goblin shooter is carrier, not projectile");
        int empoweredMax=goblin.GetComponent<NetworkHealth>().MaxHealth;
        yield return 2.7f;Move(actor,new Vector3(-11,.5f,6));yield return .2f;
        var lamp=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Lamp&&!p.IsTaken);
        lamp.transform.position=actor.transform.position+Vector3.right*.4f;Physics.SyncTransforms();Check(lamp.MasterTryAssignToHolder(holder),"Second eligible tool pickup");
        Set(hp,"nextAllowedDamageTime",0d);hp.MasterTakeDamage(99,goblin.GetComponent<EnemyAIController>());yield return .2f;
        Check(goblin.LootCount==2&&goblin.GetComponent<NetworkHealth>().MaxHealth==empoweredMax,"Multiple stolen items do not stack buff");
        goblin.GetComponent<NetworkHealth>().MasterTakeDamage(999);yield return .2f;
        Check(item.IsAvailable&&lamp.IsAvailable&&!item.IsEnemyCarried&&!lamp.IsEnemyCarried,"All stolen identities recover once");
        yield return 2.7f;Move(actor,new Vector3(-11,.5f,6));yield return .2f;
        item.MasterPlaceInWorld(actor.transform.position+Vector3.right*.5f);Check(item.MasterTryAssignToHolder(holder),"Map ready for environmental fallback");
        Set(hp,"nextAllowedDamageTime",0d);hp.MasterTakeDamage(99);yield return .2f;
        Check(item.IsAvailable&&!item.IsEnemyCarried,"Environmental death produces grounded world item, no fake carrier");
        Check(ItemGroundPlacement.TryGround(item.transform.position,out floor)&&Mathf.Abs(floor.y)<.1f,"Environmental fallback uses actual main-floor support");
        yield return 2.7f;Move(actor,new Vector3(88,2.5f,29));yield return .3f;
        item.MasterPlaceInWorld(actor.transform.position+Vector3.right*.4f);Check(item.MasterTryAssignToHolder(holder),"Map carried on upper terrace");
        Set(hp,"nextAllowedDamageTime",0d);hp.MasterTakeDamage(99);yield return .2f;
        Check(item.IsAvailable&&ItemGroundPlacement.TryGround(item.transform.position,out floor)&&Mathf.Abs(floor.y-2)<.1f,"Elevated death recovery stays on actual 2m supporting floor");Capture(camera,"Upper-Recovery");
        yield return 2.7f;Move(actor,new Vector3(-11,.5f,6));yield return .3f;
        item.MasterPlaceInWorld(actor.transform.position+Vector3.right*.4f);Check(item.MasterTryAssignToHolder(holder),"Map reacquired for lifecycle test");
        var invalid=SpawnEnemy("Spider_Brown",new Vector3(-10,0,6));yield return .2f;
        Check(item.MasterSteal(holder,holder.FindSlotContainingTool(ToolType.Radar),invalid),"Lifecycle carrier receives Map");
        invalid.transform.position=new Vector3(88,2,29);invalid.GetComponent<Rigidbody>().position=invalid.transform.position;Physics.SyncTransforms();yield return .7f;
        Check(item.IsAvailable&&!item.IsEnemyCarried&&item.transform.position.x<0,"Unreachable carrier releases loot at original safe anchor");
        item.MasterPlaceInWorld(actor.transform.position+Vector3.right*.4f);Check(item.MasterTryAssignToHolder(holder),"Recovered after unreachable carrier");
        invalid.transform.position=new Vector3(-10,0,6);invalid.GetComponent<Rigidbody>().position=invalid.transform.position;Physics.SyncTransforms();yield return .2f;
        Check(item.MasterSteal(holder,holder.FindSlotContainingTool(ToolType.Radar),invalid),"Carrier receives Map before unexpected destruction");
        UnityEngine.Object.Destroy(invalid.gameObject);yield return .7f;
        Check(item.IsAvailable&&!item.IsEnemyCarried,"Unexpected carrier destruction preserves original physical item");
        item.MasterPlaceInWorld(actor.transform.position+Vector3.right*.4f);Check(item.MasterTryAssignToHolder(holder),"Map restored for visual marker review");
        var normal=SpawnEnemy("Spider_Brown",new Vector3(-13,0,8));
        var boss=SpawnEnemy("Cyclops",new Vector3(-8,0,8));
        var special=SpawnEnemy("Goblin_Staff",new Vector3(-11,0,9));
        var carrier=SpawnEnemy("Spider_Brown",new Vector3(-10,0,6));
        var victim=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Naika"),new Vector3(-12,.5f,6),Quaternion.Euler(60,0,0));
        foreach(var c in victim.GetComponentsInChildren<Camera>(true))c.enabled=false;
        foreach(var c in victim.GetComponentsInChildren<Canvas>(true))c.enabled=false;
        victim.GetComponent<PlayerActionsBehaviour>().enabled=false;victim.GetComponent<Rigidbody>().isKinematic=true;
        var victimInventory=victim.GetComponent<PlayerToolHolder>();victimInventory.enabled=false;
        yield return .3f;
        lamp.MasterPlaceInWorld(victim.transform.position+Vector3.right*.4f);
        Check(lamp.MasterTryAssignToHolder(victimInventory),"Visual victim carries real Lamp");
        Check(lamp.MasterSteal(victimInventory,victimInventory.FindSlotContainingTool(ToolType.Lamp),carrier),"Visible carrier steals Lamp while observer retains Map");yield return .3f;
        Check(Marker(map,carrier.transform,"Carrier")&&Marker(map,boss.transform,"Boss")&&Marker(map,normal.transform,"Enemy"),"Live skull, demon and carrier markers all eligible");
        Capture(camera,"Small-Icon-Review");Check(map.ToggleExpandedMap(),"Expanded icon review");yield return .2f;Capture(camera,"Expanded-Icon-Review");map.CloseExpandedMap();
        carrier.transform.position+=Vector3.right;carrier.GetComponent<Rigidbody>().position=carrier.transform.position;Physics.SyncTransforms();yield return .3f;
        Check(Vector3.Distance(carrier.transform.Find("StolenEquipmentAura").GetComponent<LineRenderer>().GetPosition(0),carrier.transform.position)<1,"Persistent aura follows moving carrier");Capture(camera,"Moving-Carrier");
        Check(map.ToggleExpandedMap(),"Chest opening review");yield return .2f;
        var opened=chests.First(c=>c.transform.position.y>1);opened.Interact(holder);yield return 1f;
        Check(opened.IsOpen&&VisibleChests(map)==3,"Opening actual normal chest removes only its gold marker");map.CloseExpandedMap();
        map.ToggleExpandedMap();yield return .2f;
        var overlap=chests.First(c=>!c.IsOpen&&c.transform.position.y>1);
        lamp.MasterPlaceInWorld(overlap.transform.position+Vector3.up*2);yield return .3f;
        var chestImage=ImageFor(map,overlap.transform);var itemImage=ImageFor(map,lamp.transform);
        Check(chestImage!=null&&itemImage!=null&&chestImage.enabled&&itemImage.enabled,"Treasure and item at same XZ both visible");
        Check(Vector2.Distance(chestImage.rectTransform.anchoredPosition,itemImage.rectTransform.anchoredPosition)>=16,"Overlapping elevations receive separate small offsets");
        Capture(camera,"Overlap-Elevations");map.CloseExpandedMap();
        Check(errors==0,"No Unity errors / UI exceptions");
    }
    public static UnityEngine.UI.Image ImageFor(PlayerMapDisplay map,Transform target){
        var dictionary=(System.Collections.IDictionary)typeof(PlayerMapDisplay).GetField("markers",Flags).GetValue(map);
        var marker=dictionary[target.gameObject.GetInstanceID()];return marker==null?null:(UnityEngine.UI.Image)marker.GetType().GetField("Image").GetValue(marker);
    }
    public static int VisibleChests(PlayerMapDisplay map)=>map.GetComponentsInChildren<UnityEngine.UI.Image>()
        .Count(i=>i.name=="RadarMarker_Chest"&&i.isActiveAndEnabled&&!i.canvasRenderer.cull);
}
