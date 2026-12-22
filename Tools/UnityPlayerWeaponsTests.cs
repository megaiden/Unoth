using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Photon.Pun;
using Behaviors;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;

[InitializeOnLoad]
public static partial class UnityPlayerWeaponsTests
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;static double resume,deadline;static int passed;
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,Flags).SetValue(o,v);
    static object Get(object o,string n)=>o.GetType().GetField(n,Flags).GetValue(o);
    static object Call(object o,string n,params object[] p)=>o.GetType().GetMethod(n,Flags).Invoke(o,p);
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;Debug.Log("PASS: "+message);}
    static UnityPlayerWeaponsTests(){EditorApplication.update+=Tick;}
    static void Tick()
    {
        if(!SessionState.GetBool("PlayerWeapons",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){routine=SessionState.GetBool("BowMap",false)?BowMapChecks():SessionState.GetBool("BowUserVisual",false)?BowUserVisualChecks():SessionState.GetBool("BowUser",false)?BowUserChecks():SessionState.GetBool("BowMicro",false)?BowMicroChecks():SessionState.GetBool("BowBalance",false)?BowBalanceChecks():SessionState.GetBool("BowP0",false)?BowP0Checks():SessionState.GetBool("BowEdges",false)?BowEdgeChecks():SessionState.GetBool("BowVisual",false)?BowVisualChecks():SessionState.GetBool("BowOnly",false)?BowChecks():SessionState.GetBool("SwordOnly",false)?SwordChecks():Lifecycle();deadline=EditorApplication.timeSinceStartup+360;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Player weapons tests timed out");
            if(Time.timeAsDouble<resume){EditorApplication.QueuePlayerLoopUpdate();return;}
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float s?s:0);return;}
            SessionState.SetBool("PlayerWeapons",false);Debug.Log("COMBAT_PLAYER_LIFECYCLE_PASS "+passed);EditorApplication.Exit(0);
        }catch(Exception e){SessionState.SetBool("PlayerWeapons",false);Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Diagnose(){SessionState.SetBool("LifecycleDiagnosis",true);Run();}
    public static void SwordRun(){SessionState.SetBool("SwordOnly",true);Run();}
    public static void BowRun(){SessionState.SetBool("BowOnly",true);Run();}
    public static void BowEdges(){SessionState.SetBool("BowEdges",true);Run();}
    public static void BowP0(){SessionState.SetBool("BowP0",true);Run();}
    public static void BowRepro(){SessionState.SetBool("BowRepro",true);BowP0();}
    public static void BowRangeRepro(){SessionState.SetBool("BowRangeRepro",true);BowP0();}
    public static void BowMap(){SessionState.SetBool("BowMap",true);BowOrgate();}
    public static void BowUserRepro(){SessionState.SetBool("BowUserRepro",true);BowUser();}
    public static void BowUserVisual(){SessionState.SetBool("BowUserVisual",true);BowOrgate();}
    public static void BowUser(){SessionState.SetBool("BowUser",true);Run();}
    public static void BowMicro(){SessionState.SetBool("BowMicro",true);BowOrgate();}
    public static void BowBalance(){SessionState.SetBool("BowBalance",true);Run();}
    public static void Run()
    {
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var sourceScene=EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        var lamp=UnityEngine.Object.FindObjectsOfType<ToolPickup>(true).First(p=>p.ToolType==ToolType.Lamp);
        var sourceTorch=UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Interactables.TorchInteractable>(true).First();
        var torchFixture=UnityEngine.Object.Instantiate(sourceTorch.gameObject);torchFixture.name="LifecycleTorchFixture";
        Set(torchFixture.GetComponent<Unoth.DemoGameplay.Interactables.TorchInteractable>(),"puzzleController",null);
        var fixture=UnityEngine.Object.Instantiate(lamp.gameObject);fixture.name="LifecycleLampFixture";fixture.transform.position=new Vector3(15,1,15);
        var testScene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.MoveGameObjectToScene(fixture,testScene);SceneManager.MoveGameObjectToScene(torchFixture,testScene);torchFixture.transform.position=new Vector3(15,0,10);EditorSceneManager.CloseScene(sourceScene,true);SceneManager.SetActiveScene(testScene);
        var actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab"));
        actor.name="LifecycleNaika";actor.transform.SetPositionAndRotation(Vector3.up,Quaternion.Euler(60,0,0));
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=Vector3.down*.15f;floor.transform.localScale=new Vector3(40,.3f,40);
        if(Resources.Load<ServerSettings>("PhotonServerSettings")==null)AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ServerSettings>(),"Assets/Resources/PhotonServerSettings.asset");
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),"Assets/PlayerWeaponsTest.unity");
        SessionState.SetBool("PlayerWeapons",true);EditorApplication.EnterPlaymode();
    }
    static ToolPickup Pickup(string path)
    {
        Vector3 position=GameObject.Find("LifecycleNaika")!=null?GameObject.Find("LifecycleNaika").transform.position+Vector3.right*.7f:new Vector3(15,1,15);
        if(path=="Lamp"){var lamp=GameObject.Find("LifecycleLampFixture").GetComponent<ToolPickup>();if(!lamp.IsTaken)lamp.transform.position=position;return lamp;}
        var prefab=Resources.Load<GameObject>(path);Check(prefab!=null,"Pickup prefab exists: "+path);
        return UnityEngine.Object.Instantiate(prefab,position,Quaternion.identity).GetComponent<ToolPickup>();
    }
    static IEnumerator Lifecycle()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var movement=actor.GetComponent<PlayerActionsBehaviour>();movement.enabled=false;
        var interactor=actor.GetComponent<PlayerInteractor>();interactor.enabled=false;
        var pose=actor.GetComponent<PlayerActionPresentation>();
        yield return .1f;
        var sword=actor.GetComponent<PlayerSwordCombat>();
        foreach(string direction in new[]{"Down","Up","Left","Right"}){
            var box=(BoxCollider)Get(sword,"hitbox"+direction);Vector3 center=box.transform.TransformPoint(box.center)-actor.transform.position;
            var half=Vector3.Scale(box.size*.5f,box.transform.lossyScale);var rotation=box.transform.rotation;
            Vector3 axis=direction=="Down"?Vector3.back:direction=="Up"?Vector3.forward:direction=="Left"?Vector3.left:Vector3.right;
            float reach=Vector3.Dot(center,axis)+Mathf.Abs(Vector3.Dot(rotation*Vector3.right,axis))*half.x+Mathf.Abs(Vector3.Dot(rotation*Vector3.up,axis))*half.y+Mathf.Abs(Vector3.Dot(rotation*Vector3.forward,axis))*half.z;
            Debug.Log("COMBAT_SWORD_PROFILE "+direction+" center="+center.ToString("F4")+" half="+half+" rot="+rotation.eulerAngles+" forwardReach="+reach);
        }
        var glove=Pickup("Prefabs/DynamicItems/GlovePickup");var lamp=Pickup("Lamp");
        Check(glove.MasterTryAssignToHolder(holder),"First Glove pickup");Check(lamp.MasterTryAssignToHolder(holder),"First Lamp pickup");
        holder.TrySelectSlot(holder.FindSlotContainingPickup(lamp.PickupId));
        Check(interactor.TryInteract(GameplayAction.Lamp),"Selected Lamp gesture works initially");
        Set(lamp,"nextLocalRequestTime",float.PositiveInfinity);Check(holder.TryDropSelectedItem(),"Drop Lamp during its gesture");
        Check(!pose.IsUsingLamp,"Dropping selected Lamp clears its action lock");
        yield return 1.05f;Check(lamp.MasterTryAssignToHolder(holder),"Recollect Lamp using real assignment flow");
        bool usable=interactor.TryInteract(GameplayAction.Lamp);
        Debug.Log("COMBAT_LAMP_REPICK selected="+holder.SelectedTool+" carriedLamp="+holder.HasToolType(ToolType.Lamp)+" immediateUse="+usable);
        if(SessionState.GetBool("LifecycleDiagnosis",false))yield break;
        Check(usable,"Recollected Lamp immediately works with no selection operation");
        for(int cycle=0;cycle<20;cycle++){
            Check(holder.TryDropSelectedItem(),"Lamp drop "+cycle);yield return 1.05f;
            Check(lamp.MasterTryAssignToHolder(holder)&&holder.SelectedTool==ToolType.Lamp,"Lamp recollect selects its valid slot "+cycle);
            Check(interactor.TryInteract(GameplayAction.Lamp),"Lamp immediate gesture "+cycle);
        }
        
    }

    static IEnumerator SwordChecks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var movement=actor.GetComponent<PlayerActionsBehaviour>();movement.enabled=false;actor.GetComponent<Rigidbody>().isKinematic=true;
        actor.GetComponent<PlayerInteractor>().enabled=false;
        yield return .05f;
        var pickup=Pickup("Prefabs/DynamicItems/SwordPickup");Check(pickup.MasterTryAssignToHolder(holder),"Real sword pickup equips");
        var sword=actor.GetComponent<PlayerSwordCombat>();
        var prefab=Resources.Load<GameObject>("Prefabs/Enemies/Goblin_Bow");Check(prefab!=null,"Real enemy prefab for accepted-damage tests");
        var names=new[]{"Down","Up","Left","Right"};var directions=new[]{Vector3.back,Vector3.forward,Vector3.left,Vector3.right};
        for(int d=0;d<4;d++){
            var direction=directions[d];
            sword.GetHitVolume(d,out Vector3 center,out Vector3 half,out Quaternion rotation);
            Vector3 pivot=movement.BodyCollider.bounds.center;
            float reach=Vector3.Dot(center-pivot,direction)+(d<2?half.z:half.x);
            Check(Mathf.Abs(reach-2.5f)<.001f&&Mathf.Abs(center.y-pivot.y)<.001f,"Level measured sword reach "+names[d]+" = "+reach);
            foreach(var scenario in new[]{"within","outside","approaching","moving-away","chasing","moving-input","late-entry","two-targets","behind","wall","elevation","repeated-input"}){
                actor.transform.position=Vector3.up;actor.GetComponent<Rigidbody>().position=Vector3.up;
                var go=UnityEngine.Object.Instantiate(prefab,new Vector3(12,0,12),Quaternion.identity);
                go.GetComponent<Unoth.DemoGameplay.Enemies.EnemyAIController>().enabled=false;go.GetComponent<Unoth.DemoGameplay.Enemies.EnemyRangedAttack>().enabled=false;
                go.GetComponent<Rigidbody>().isKinematic=true;var health=go.GetComponent<NetworkHealth>();
                yield return .01f;
                Vector3 planar=movement.BodyCollider.bounds.center;planar.y=0;
                Physics.SyncTransforms();float radius=d<2?go.GetComponent<Collider>().bounds.extents.z:go.GetComponent<Collider>().bounds.extents.x;
                float distance=scenario=="outside"?2.5f+radius+.08f:scenario=="behind"?-.8f:scenario=="late-entry"?3.4f:scenario=="approaching"?3.1f:scenario=="moving-away"?1.9f:2.3f;
                go.transform.position=planar+direction*distance+(scenario=="elevation"?Vector3.up*2:Vector3.zero);
                GameObject wall=null,second=null;NetworkHealth secondHealth=null;
                if(scenario=="wall"){
                    wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=planar+direction*1.1f+Vector3.up*.8f;
                    wall.transform.localScale=d<2?new Vector3(2,1.6f,.1f):new Vector3(.1f,1.6f,2);
                }
                if(scenario=="two-targets"){
                    second=UnityEngine.Object.Instantiate(prefab,planar+direction*1.8f+Vector3.Cross(direction,Vector3.up)*.35f,Quaternion.identity);
                    second.GetComponent<Unoth.DemoGameplay.Enemies.EnemyAIController>().enabled=false;second.GetComponent<Unoth.DemoGameplay.Enemies.EnemyRangedAttack>().enabled=false;second.GetComponent<Rigidbody>().isKinematic=true;secondHealth=second.GetComponent<NetworkHealth>();
                }
                Set(movement,"moveVector",direction);Set(sword,"nextLocalAttackTime",0f);Physics.SyncTransforms();
                int before=health.CurrentHealth;int secondBefore=secondHealth!=null?secondHealth.CurrentHealth:0;
                Check(sword.TryAttack(),names[d]+" begins real animation "+scenario);
                if(scenario=="repeated-input")Check(!sword.TryAttack()&&!sword.TryAttack(),"Repeated attack input rejected during same swing");
                double started=Time.timeAsDouble;
                while(Time.timeAsDouble-started<.62){
                    float elapsed=(float)(Time.timeAsDouble-started);
                    if(scenario=="approaching")go.transform.position=planar+direction*(3.1f-elapsed*2.5f);
                    if(scenario=="moving-away")go.transform.position=planar+direction*(1.9f+elapsed);
                    if(scenario=="late-entry"&&elapsed>.36f)go.transform.position=planar+direction*2.3f;
                    if(scenario=="chasing"){
                        go.transform.position=planar+direction*(2.3f+elapsed*.5f);
                        actor.GetComponent<Rigidbody>().position=Vector3.up+direction*elapsed*.5f;
                    }
                    Physics.SyncTransforms();yield return .01f;
                }
                bool shouldHit=scenario!="outside"&&scenario!="behind"&&scenario!="wall"&&scenario!="elevation";
                Debug.Log("COMBAT_SWORD_STATE "+scenario+" animator="+string.Join(",",actor.GetComponent<Animator>().GetCurrentAnimatorClipInfo(0).Select(c=>c.clip.name))+" time="+actor.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).normalizedTime+" attacking="+sword.IsAttacking+" body="+movement.BodyCollider.bounds+" target="+go.GetComponent<Collider>().bounds);
                Check(health.CurrentHealth==before-(shouldHit?1:0),names[d]+" "+scenario+" actual accepted damage="+(before-health.CurrentHealth));
                if(secondHealth!=null)Check(secondHealth.CurrentHealth==secondBefore-1,"Second enemy receives one hit "+names[d]);
                Check(!sword.IsAttacking&&!movement.IsMovementLocked,"Swing finishes without stale lock "+names[d]);
                UnityEngine.Object.Destroy(go);if(wall!=null)UnityEngine.Object.Destroy(wall);if(second!=null)UnityEngine.Object.Destroy(second);
                yield return .02f;
            }
        }
    }
}
