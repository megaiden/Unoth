using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Photon.Pun;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Player;
using Behaviors;

[InitializeOnLoad]
public static class UnityStoneIdentityTests
{
    public const string Prefab="Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems/DestructibleStoneColumn.prefab";
    public static string Output=>Path.GetFullPath("../../../Tools/StoneReview/IdentityFix");
    static IEnumerator routine;static double resume;static int passed,errors;
    public static void Check(bool ok,string text){if(!ok)throw new Exception(text);passed++;Debug.Log("STONE_ID_PASS "+text);}
    public static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);
    public static void Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(o,args);
    public static void AssignPUN(){typeof(Photon.Pun.PhotonViewHandler).GetMethod("OnHierarchyChanged",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);}
    public static void Prepare(){
        typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        Directory.CreateDirectory("Assets/Resources");Directory.CreateDirectory(Output);
        if(Resources.Load<ServerSettings>("PhotonServerSettings")==null)AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ServerSettings>(),"Assets/Resources/PhotonServerSettings.asset");
        EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        AssignPUN();
    }
    public static void Validate(DestructibleStoneStructure stone){
        var renderers=Get<Renderer[]>(stone,"stoneRenderers");var colliders=Get<Collider[]>(stone,"blockingColliders");
        Check(renderers.Length==2&&renderers.All(r=>r!=null&&r.transform.IsChildOf(stone.transform)),stone.name+" owns both LOD references");
        Check(colliders.Length==1&&colliders.All(c=>c!=null&&c.transform.IsChildOf(stone.transform)&&c.gameObject.layer==10),stone.name+" owns sword-detectable collider");
        Check(Get<Shader>(stone,"crackShader")!=null&&Get<AudioClip[]>(stone,"stoneHits").All(c=>c!=null)&&Get<AudioClip[]>(stone,"stoneFractures").All(c=>c!=null)&&Get<AudioClip>(stone,"stoneCollapse")!=null&&Get<AudioClip>(stone,"bossImpact")!=null,stone.name+" retains shader and all stone sounds");
        Check(stone.GetComponent<PhotonView>().Synchronization==ViewSynchronization.Off,stone.name+" has no per-frame network serialization");
    }
    public static void Run(){
        Prepare();var stones=UnityEngine.Object.FindObjectsOfType<DestructibleStoneStructure>();
        Check(stones.Length==6,"Six existing intended stones found, no new decorative targets");
        File.WriteAllLines(Path.Combine(Output,"ScenePhotonIds.txt"),stones.OrderBy(s=>s.name).Select(s=>s.name+"|"+s.GetComponent<PhotonView>().sceneViewId));
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        Check(prefab.GetComponent<PhotonView>().sceneViewId==0,"Reusable prefab has unassigned identity, PUN assigns scene copies");
        for(int i=0;i<20;i++){
            var copy=i%2==0?(GameObject)PrefabUtility.InstantiatePrefab(prefab):UnityEngine.Object.Instantiate(stones[0].gameObject);
            copy.name="Stone duplication test "+i;copy.transform.position=new Vector3(300+i*3,5,300);
        }
        AssignPUN();EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");AssignPUN();
        stones=UnityEngine.Object.FindObjectsOfType<DestructibleStoneStructure>();
        Check(stones.Length==26,"20 placed/duplicated stones retain component after full scene reload");
        Check(stones.All(s=>s.GetComponent<PhotonView>().sceneViewId>0)&&stones.Select(s=>s.GetComponent<PhotonView>().sceneViewId).Distinct().Count()==26,"All 26 have unique nonzero identities assigned by installed PUN editor workflow");
        foreach(var stone in stones)Validate(stone);
        foreach(var script in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!(script is DestructibleStoneStructure)&&!(script is PhotonView))script.enabled=false;
        foreach(var stone in stones.Where(s=>s.name.StartsWith("Stone duplication test")))stone.gameObject.SetActive(false);
        var actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab"));actor.name="StoneTestNaika";actor.transform.position=new Vector3(-14,1,7);
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());SessionState.SetBool("StoneIdentity",true);EditorApplication.EnterPlaymode();
    }
    static UnityStoneIdentityTests(){EditorApplication.update+=Tick;}
    static void Tick(){if(!SessionState.GetBool("StoneIdentity",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null)routine=Checks();if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Check(errors==0,"No new Play Mode errors");Debug.Log("STONE_ID_COMPLETE "+passed);EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    public static void Swing(GameObject actor,DestructibleStoneStructure stone){
        var collider=stone.GetComponentInChildren<Collider>();var rb=actor.GetComponent<Rigidbody>();rb.isKinematic=true;
        actor.transform.position=collider.bounds.center+Vector3.back;Physics.SyncTransforms();
        var sword=actor.GetComponent<PlayerSwordCombat>();sword.GetHitVolume(1,out var center,out _,out _);actor.transform.position+=collider.bounds.center-center;Physics.SyncTransforms();
        Call(sword,"BeginImpactWindow",1);Call(sword,"ProcessImpactOnAuthority",1);
    }
    static IEnumerator Checks(){
        Application.runInBackground=true;Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Error||t==LogType.Exception)errors++;};
        var stones=UnityEngine.Object.FindObjectsOfType<DestructibleStoneStructure>();
        var lower=stones.Single(s=>s.name=="Medieval_Chimney_Small");var upper=stones.Single(s=>s.name=="Medieval_Chimney_Small (1)");
        var actor=GameObject.Find("StoneTestNaika");actor.GetComponent<PlayerActionsBehaviour>().SetMovementLock(PlayerMovementLockReason.Map,true);actor.GetComponent<PlayerHealth>().MasterRespawnFull(1000);
        yield return 1f;float y=upper.transform.position.y;
        for(int i=1;i<=4;i++){
            Swing(actor,lower);Check(lower.CurrentHealth==4-i,"Actual sword swing "+i+" subtracts one despite repeated overlap");
            Check(stones.Where(s=>s!=lower).All(s=>s.CurrentHealth==4),"Other stones unaffected by swing "+i);
            yield return .12f;
        }
        actor.transform.position=lower.transform.position+Vector3.back*8;Physics.SyncTransforms();yield return 2f;
        Check(upper.transform.position.y<y-1,"Original upper Rigidbody falls after lower collider disappears: "+y+" -> "+upper.transform.position.y);
        float minLandingY=upper.transform.position.y,maxLandingY=minLandingY;
        for(int settle=0;settle<12;settle++){yield return .1f;minLandingY=Mathf.Min(minLandingY,upper.transform.position.y);maxLandingY=Mathf.Max(maxLandingY,upper.transform.position.y);}
        Check(maxLandingY-minLandingY<.2f&&minLandingY>y-2.7f,"Upper stone remains supported at landing height with unchanged physics; Y range="+minLandingY+".."+maxLandingY);
        for(int i=1;i<=4;i++){Swing(actor,upper);Check(upper.CurrentHealth==4-i,"Fallen stone accepts real sword swing "+i);yield return .1f;}
        Check(upper.IsDestroyed&&!upper.GetComponentInChildren<Collider>().enabled,"Fallen stone independently destroyed");
        var chargeStone=stones.Single(s=>s.name=="Medieval_Chimney_Small (3)");
        chargeStone.MasterChargeImpact(chargeStone.GetComponentInChildren<Collider>(),chargeStone.transform.position);Check(chargeStone.CurrentHealth==2,"Charge structural damage remains two");
        chargeStone.MasterChargeImpact(chargeStone.GetComponentInChildren<Collider>(),chargeStone.transform.position);Check(chargeStone.IsDestroyed,"Second charge destroys independently");
    }
}
