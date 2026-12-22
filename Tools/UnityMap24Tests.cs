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
public static class UnityMap24Tests
{
    static IEnumerator routine;static double resume,deadline;static int passed,errors;
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,Flags).SetValue(o,v);
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;Debug.Log("PASS: "+message);}
    static UnityMap24Tests(){EditorApplication.update+=Tick;}
    public static void Run(){UnityOrgateMapTests.Run();SessionState.SetBool("OrgateMap",false);SessionState.SetBool("Map24",true);}
    static void Tick(){
        if(!SessionState.GetBool("Map24",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+240;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Map24 timeout");
            if(Time.timeAsDouble<resume)return;
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
            SessionState.SetBool("Map24",false);Debug.Log("COMBAT_MAP24_PASS "+passed);EditorApplication.Exit(0);
        }catch(Exception e){SessionState.SetBool("Map24",false);Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Capture(Camera camera,string name)=>typeof(UnityOrgateMapTests).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{camera,"Map24-"+name,1920,1080});
    static void Move(GameObject actor,Vector3 p){actor.transform.position=p;actor.GetComponent<Rigidbody>().position=p;Physics.SyncTransforms();}
    static bool Marker(PlayerMapDisplay map,Transform target,string kind)=> (bool)typeof(PlayerMapDisplay).GetMethod("CanShowMapMarker",Flags).Invoke(map,new object[]{target,Enum.Parse(typeof(PlayerMapDisplay).GetNestedType("MarkerKind",BindingFlags.NonPublic),kind)});
    static EnemyLootCarrier SpawnEnemy(string resource,Vector3 p){
        var obj=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/"+resource),p,Quaternion.identity);
        var ai=obj.GetComponent<EnemyAIController>();Set(ai,"detectionRadius",.1f);Set(ai,"patrolSpeed",0f);Set(ai,"chaseSpeed",0f);
        return obj.GetComponent<EnemyLootCarrier>();
    }

    static object Get(object o,string n)=>o.GetType().GetField(n,Flags).GetValue(o);
    static bool Visible(PlayerMapDisplay m,Transform t){var i=UnityMap23Tests.ImageFor(m,t);return i!=null&&i.isActiveAndEnabled;}
    static void Range(ToolPickup p,int level)=>Set(p,"mapLevel",level);
    static IEnumerator Checks(){
        Application.runInBackground=true;Time.captureFramerate=0;
        foreach(var pickup in UnityEngine.Object.FindObjectsOfType<ToolPickup>())Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception||t==LogType.Error)errors++;};
        var actor=GameObject.Find("MapAcceptanceNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;actor.GetComponent<PlayerInteractor>().enabled=false;
        var map=actor.GetComponent<PlayerMapDisplay>();var hp=actor.GetComponent<PlayerHealth>();
        var camera=move.camera;camera.targetTexture=new RenderTexture(1920,1080,24);camera.aspect=16f/9;
        Move(actor,new Vector3(-14,.5f,7));yield return .2f;
        Check(!map.HasMapAccess&&!map.ToggleExpandedMap(),"No Map means no map access");
        var item=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar&&!p.IsTaken);
        item.transform.position=actor.transform.position+Vector3.right*.5f;Physics.SyncTransforms();
        Check(item.MasterTryAssignToHolder(holder),"Physical Map pickup");yield return .3f;
        Check(item.MapLevel==1&&item.MapDetectionRadius==24,"Authored level 1 default radius 24 world units");
        Check(map.IsRoomDiscovered("entry"),"Discovery stays on physical Map");
        var chests=UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Interactables.ChestInteractable>();
        Check(chests.Length==4,"Actual Orgate has four chests");
        foreach(var c in chests)Debug.Log("MAP24_CHEST "+c.name+" "+c.transform.position.ToString("F3"));
        foreach(var room in map.DungeonDefinition.rooms)Debug.Log("MAP24_ROOM "+room.id+" "+room.outline[0]+" to "+room.outline[2]);
        Check(map.DungeonDefinition.rooms.Length==13&&map.DungeonDefinition.connections.Length==14,"Existing authored geometry preserved");
        Move(actor,new Vector3(10,.5f,7));yield return .3f;Move(actor,new Vector3(-14,.5f,7));yield return .3f;
        Check(map.ToggleExpandedMap(),"T action's existing toggle opens local map");yield return .3f;
        var panel=(RectTransform)Get(map,"expandedPanel");var graphic=(Unoth.DemoGameplay.Radar.DungeonMapGraphic)Get(map,"expandedGraphic");
        Check(Vector2.Distance(map.MapWorldBounds(true).center,new Vector2(-14,7))<.01f,"Expanded world viewport centered on actual player");
        Check(map.MapWorldBounds(true).height<60&&map.MapWorldBounds(true).width<115,"Level 1 viewport does not fit entire Orgate");
        Check(Vector2.Distance(graphic.Project(new Vector2(-14,7)),graphic.rectTransform.rect.center)<.01f,"Player projects to actual viewport center");
        Check(Mathf.Abs(Vector2.Distance(graphic.Project(Vector2.zero),graphic.Project(Vector2.right))-Vector2.Distance(graphic.Project(Vector2.zero),graphic.Project(Vector2.up)))<.01f,"XZ scale is uniform");
        foreach(var direction in new[]{Vector2.up,Vector2.down,Vector2.left,Vector2.right})Check(graphic.rectTransform.rect.Contains(graphic.Project(new Vector2(-14,7)+direction*24)),"Detection boundary fits rectangular viewport "+direction);
        Check(chests.All(c=>!Visible(map,c.transform)),"All real far chests hidden at starting room");
        Capture(camera,"Entry-Local");var originalSize=panel.sizeDelta;float originalHeight=map.MapWorldBounds(true).height;
        Check(!map.GetComponentsInChildren<UnityEngine.UI.Text>(true).Any(t=>t.text.Contains("SCAN")||t.text=="1F"||t.text=="2F"),"No scan or floor selection UI");
        map.CloseExpandedMap();Check(!move.IsMovementLocked,"Closing restores movement lock");
        Move(actor,new Vector3(10,.5f,-13));yield return .3f;map.ToggleExpandedMap();yield return .3f;
        var secret=chests.Single(c=>c.transform.position.z<-27);
        Check(Visible(map,secret.transform),"Southern secret chest appears automatically inside radius");
        Check(!map.CanShowRoom(map.DungeonDefinition.FindRoom("secret_south")),"Secret room stays hidden before discovery");
        Check(!map.CanShowConnection(map.DungeonDefinition.connections.Single(c=>c.to=="secret_south")),"Secret entrance stays hidden");
        Check(chests.Where(c=>c!=secret).All(c=>!Visible(map,c.transform)),"Three distant normal chests remain hidden");
        Capture(camera,"Secret-Nearby-Room-Hidden");var secretImage=UnityMap23Tests.ImageFor(map,secret.transform);Vector2 iconSize=secretImage.rectTransform.sizeDelta;
        Move(actor,new Vector3(secret.transform.position.x,.5f,secret.transform.position.z+24.2f));yield return .3f;
        Check(!Visible(map,secret.transform),"Chest outside exact XZ radius hidden");Capture(camera,"Secret-Outside-Range");
        Move(actor,new Vector3(secret.transform.position.x,.5f,secret.transform.position.z+23.8f));yield return .3f;
        Check(Visible(map,secret.transform),"Chest inside exact XZ radius visible without scan");
        Check(UnityMap23Tests.ImageFor(map,secret.transform)==secretImage,"Range crossing retains the same marker instance");
        Move(actor,new Vector3(10,6,-13));yield return .3f;Check(Visible(map,secret.transform),"Detection is horizontal XZ, independent of elevation");
        Move(actor,new Vector3(10,.5f,-13));yield return .3f;Range(item,3);yield return .3f;
        Check(item.MapDetectionRadius==44&&map.MapWorldBounds(true).height>originalHeight,"Configured higher level increases range and world viewport");
        Check(panel.sizeDelta==originalSize&&secretImage.rectTransform.sizeDelta==iconSize,"Increasing radius preserves panel and icon screen size");
        Check(map.IsRoomDiscovered("entry")&&!map.IsRoomDiscovered("secret_south"),"Range changes preserve knowledge without discovering secret");
        Capture(camera,"Configured-Level3");Range(item,1);yield return .3f;
        map.CloseExpandedMap();Move(actor,new Vector3(82,2.5f,27));yield return .3f;map.ToggleExpandedMap();yield return .3f;
        Check(Vector2.Distance(map.MapWorldBounds(true).center,new Vector2(82,27))<.01f,"Reopening in distant room recenters on new position");
        Check(map.IsRoomDiscovered("entry")&&map.IsRoomDiscovered("northeast"),"Distant known geometry is not forgotten");
        Check(chests.Any(c=>Visible(map,c.transform)),"Nearby normal treasure visible at distant location");Capture(camera,"Upper-Treasury-Recentered");
        var nearest=chests.OrderBy(c=>(c.transform.position-actor.transform.position).sqrMagnitude).First();
        Move(actor,nearest.transform.position+new Vector3(.4f,.5f,0));yield return .3f;nearest.Interact(holder);yield return .8f;
        Check(nearest.IsOpen&&!Visible(map,nearest.transform),"Opening actual nearby chest removes its marker");
        map.CloseExpandedMap();Move(actor,new Vector3(-14,.5f,7));yield return .3f;map.ToggleExpandedMap();yield return .3f;
        var enemy=SpawnEnemy("Goblin_Sword",new Vector3(12,0,7));yield return 1.3f;
        Check(item.TracksEnemy(enemy.GetComponent<EnemyAIController>()),"Out-of-range enemy persistent identity still registered");
        Check(!Visible(map,enemy.transform),"Enemy outside radius hidden");var enemyImage=UnityMap23Tests.ImageFor(map,enemy.transform);
        enemy.transform.position=new Vector3(-2,0,7);enemy.GetComponent<Rigidbody>().position=enemy.transform.position;yield return .3f;
        Check(Visible(map,enemy.transform),"Enemy enters radius automatically");var oldPosition=enemyImage.rectTransform.anchoredPosition;
        enemy.transform.position=new Vector3(0,0,8);enemy.GetComponent<Rigidbody>().position=enemy.transform.position;yield return .3f;
        Check(Vector2.Distance(oldPosition,enemyImage.rectTransform.anchoredPosition)>1,"Visible marker follows actual enemy motion");
        enemy.transform.position=new Vector3(12,0,7);enemy.GetComponent<Rigidbody>().position=enemy.transform.position;yield return .3f;
        Check(!Visible(map,enemy.transform)&&item.TracksEnemy(enemy.GetComponent<EnemyAIController>()),"Leaving range hides marker but preserves identity memory");
        enemy.transform.position=new Vector3(-2,0,7);enemy.GetComponent<Rigidbody>().position=enemy.transform.position;yield return .3f;
        Check(Visible(map,enemy.transform)&&enemyImage==UnityMap23Tests.ImageFor(map,enemy.transform),"Re-entry reuses marker without duplicates");
        var oldLife=enemy.LifeId;enemy.GetComponent<NetworkHealth>().MasterTakeDamage(999);yield return .3f;
        Check(!Visible(map,enemy.transform)&&!item.TracksEnemy(enemy.GetComponent<EnemyAIController>()),"Dead enemy leaves visible markers and tracking");
        enemy.gameObject.SetActive(false);enemy.GetComponent<NetworkHealth>().ConfigureRuntime(5);enemy.gameObject.SetActive(true);yield return 1.3f;
        Check(enemy.LifeId!=oldLife&&item.TracksEnemy(enemy.GetComponent<EnemyAIController>())&&Visible(map,enemy.transform),"Pooled enemy fresh life appears correctly");
        var count=map.GetComponentsInChildren<UnityEngine.UI.Image>(true).Count(i=>i==UnityMap23Tests.ImageFor(map,enemy.transform));Check(count==1,"One marker for pooled enemy");
        foreach(var c in new[]{"Goblin_Staff","Cyclops"}){var e=SpawnEnemy(c,new Vector3(-9,0,9));yield return .2f;Check(Visible(map,e.transform),"Nearby special/boss marker visible "+c);e.transform.position=new Vector3(60,0,7);yield return .2f;Check(!Visible(map,e.transform),"Far special/boss marker hidden "+c);}
        map.CloseExpandedMap();yield return .2f;Capture(camera,"Compact-Minimap");Check(!move.IsMovementLocked,"Minimap does not lock movement");
        // Preserve actual theft, physical item recovery and configured level on transfer.
        Range(item,2);var thief=SpawnEnemy("Spider_Brown",new Vector3(-13,0,7));yield return .3f;
        hp.MasterTakeDamage(99,thief.GetComponent<EnemyAIController>());yield return .3f;
        Check(item.IsEnemyCarried&&thief.IsEmpowered&&!map.HasMapAccess&&!map.IsExpanded,"Actual theft closes map and removes access");
        Check(item.MapLevel==2&&item.MapDetectionRadius==32&&item.HasMapDiscovery("Orgate","entry"),"Stolen physical Map retains configuration and discoveries");
        Check(thief.transform.Find("StolenEquipmentAura").GetComponent<LineRenderer>().enabled,"Carrier world aura preserved");
        Check(Mathf.Abs(thief.SpeedMultiplier-1.2f)<.001f&&Mathf.Abs(thief.GetComponent<NetworkHealth>().EffectiveMaxHealth-4.05f)<.01f,"Existing carrier HP/speed modifiers preserved");
        thief.GetComponent<NetworkHealth>().MasterTakeDamage(999);yield return .3f;Check(item.IsAvailable&&!item.IsEnemyCarried,"Original Map recovered once");
        yield return 2.7f;Move(actor,item.transform.position+Vector3.left*.4f);yield return .2f;Check(item.MasterTryAssignToHolder(holder),"Original Map reacquired");
        Check(map.IsRoomDiscovered("entry")&&item.MapLevel==2,"Recovery retains map level and discovered geometry");
        Check(map.ToggleExpandedMap(),"Recovered map opens");yield return .2f;holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Radar));Check(holder.TryDropSelectedItem(),"Drop physical Map");yield return .3f;
        Check(!map.HasMapAccess&&!map.IsExpanded&&!move.IsMovementLocked,"Dropping Map immediately restores input and removes access");
        Check(errors==0,"No new Unity errors or UI exceptions");
    }
}
