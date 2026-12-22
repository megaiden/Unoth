using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Behaviors;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;

[InitializeOnLoad]
public static class UnityStoneColumnTests
{
    static IEnumerator routine;static double resume;static int passed,errors;
    public static string Output=>Path.GetFullPath("../../../Tools/StoneReview");
    public static void Set(object o,string n,object v)=>o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(o,v);
    public static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);
    public static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,args);
    public static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;Debug.Log("STONE_PASS "+message);}
    static UnityStoneColumnTests(){EditorApplication.update+=Tick;}
    public static void Run(){
        UnityElevatorRegressionTests.Run();SessionState.SetBool("ElevatorRegression",false);
        var stone=UnityEngine.Object.FindObjectOfType<DestructibleStoneStructure>();
        if(stone==null)throw new Exception("Selected scene instance missing stone component");stone.enabled=true;
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());SessionState.SetBool("StoneColumn",true);
    }
    static void Tick(){if(!SessionState.GetBool("StoneColumn",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null)routine=Checks();if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Check(errors==0,"No Play Mode errors/exceptions");Debug.Log("STONE_COMPLETE "+passed);EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    public static void Capture(Camera camera,string name){
        Directory.CreateDirectory(Output);var prior=camera.targetTexture;var active=RenderTexture.active;
        var rt=new RenderTexture(1600,1000,24);camera.targetTexture=rt;camera.aspect=1.6f;camera.Render();RenderTexture.active=rt;
        var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(Output,name+".png"),image.EncodeToPNG());camera.targetTexture=prior;RenderTexture.active=active;UnityEngine.Object.Destroy(image);rt.Release();UnityEngine.Object.Destroy(rt);
    }
    public static void PositionSword(GameObject actor,DestructibleStoneStructure stone){
        var c=stone.GetComponentInChildren<Collider>();var body=actor.GetComponent<Rigidbody>();body.isKinematic=true;
        actor.transform.position=c.bounds.center+Vector3.back*.9f;Physics.SyncTransforms();
        var sword=actor.GetComponent<PlayerSwordCombat>();sword.GetHitVolume(1,out var center,out var extents,out var rotation);
        actor.transform.position+=c.bounds.center-center;Physics.SyncTransforms();
        Debug.Log("STONE_SWORD_POSITION "+actor.transform.position+" collider="+c.bounds);
    }
    public static void Swing(GameObject actor){Call(actor.GetComponent<PlayerSwordCombat>(),"BeginImpactWindow",1);}
    static IEnumerator Checks(){
        Application.runInBackground=true;yield return .4f;
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Error||t==LogType.Exception)errors++;};
        foreach(var enemy in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())enemy.gameObject.SetActive(false);
        var stone=UnityEngine.Object.FindObjectOfType<DestructibleStoneStructure>();
        Check(UnityEngine.Object.FindObjectsOfType<DestructibleStoneStructure>().Length==1,"Only selected Orgate instance is destructible");
        Check(Vector3.Distance(stone.transform.position,new Vector3(77.07f,-4.06f,1.17f))<.001f,"Exact original transform preserved");
        var lod=stone.GetComponent<LODGroup>();var renderers=Get<Renderer[]>(stone,"stoneRenderers");var colliders=Get<Collider[]>(stone,"blockingColliders");
        Check(renderers.Length==2&&renderers.All(r=>r!=null)&&colliders.Length==1&&colliders[0]!=null&&lod!=null,"Both actual LODs and convex child collider assigned");
        Check(colliders[0].gameObject.layer==10&&colliders[0].enabled&&!colliders[0].isTrigger,"Actual sword target layer and solid original collider");
        Check(Get<Shader>(stone,"crackShader")!=null&&!ShaderUtil.ShaderHasError(Get<Shader>(stone,"crackShader")),"Damage shader imports without errors");
        Check(Get<UnityEngine.Audio.AudioMixerGroup>(stone,"fxMixer").name=="FX"&&Get<AudioClip[]>(stone,"stoneHits").All(c=>c!=null)&&Get<AudioClip[]>(stone,"stoneFractures").All(c=>c!=null)&&Get<AudioClip>(stone,"stoneCollapse")!=null&&Get<AudioClip>(stone,"bossImpact")!=null,"All six stone clips and FX mixer assigned");
        var original=renderers.Select(r=>r.sharedMaterial).ToArray();var other=UnityEngine.Object.FindObjectsOfType<MeshRenderer>().First(r=>r!=renderers[0]&&r.sharedMaterial==original[0]);
        var template=UnityEngine.Object.Instantiate(stone.gameObject);template.name="Test intact template";template.SetActive(false);
        var actor=GameObject.Find("MapAcceptanceNaika");actor.GetComponent<PlayerActionsBehaviour>().SetMovementLock(PlayerMovementLockReason.Map,true);actor.GetComponent<PlayerHealth>().MasterRespawnFull(1000);
        var camera=actor.GetComponent<PlayerActionsBehaviour>().camera;
        // Actual Orgate renderer, a close inspection view of the selected column.
        var view=new GameObject("Stone inspection camera",typeof(Camera)).GetComponent<Camera>();view.CopyFrom(camera);view.enabled=false;
        view.transform.position=stone.transform.position+new Vector3(3.4f,3.7f,-4.7f);view.transform.LookAt(stone.transform.position+Vector3.up*1.1f);view.fieldOfView=35;
        var light=new GameObject("Inspection torch",typeof(Light)).GetComponent<Light>();light.transform.position=stone.transform.position+new Vector3(1,2,-2);light.type=LightType.Point;light.range=8;light.intensity=1.2f;
        lod.ForceLOD(0);Capture(view,"Stage0-intact");
        PositionSword(actor,stone);var sword=actor.GetComponent<PlayerSwordCombat>();
        var saved=actor.transform.position;actor.transform.position+=Vector3.back*5;Physics.SyncTransforms();Swing(actor);Check(stone.CurrentHealth==4,"Missed real sword overlap causes no damage");actor.transform.position=saved;Physics.SyncTransforms();
        for(int hit=1;hit<=4;hit++){
            Swing(actor);Check(stone.CurrentHealth==4-hit,"Real sword overlap hit "+hit+" health="+(4-hit));
            Call(sword,"ProcessImpactOnAuthority",1);Call(sword,"ProcessImpactOnAuthority",1);
            Check(stone.CurrentHealth==4-hit&&stone.PresentedImpactCount==hit,"Repeated overlap frames count once for swing "+hit);
            Check(colliders[0].enabled==(hit<4),"Blocking collider remains solid until fourth hit");
            if(hit<4){
                Check(renderers.All(r=>r.sharedMaterial.GetFloat("_DamageStage")==hit),"Both LODs carry same fracture stage "+hit);
                lod.ForceLOD(0);Capture(view,"Stage"+hit+"-LOD0");lod.ForceLOD(1);Capture(view,"Stage"+hit+"-LOD1");lod.ForceLOD(0);
            }else{Capture(view,"Stage4-collapse");yield return .3f;Capture(view,"Stage4-rubble");}
            Check(other.sharedMaterial==original[0]&&other.sharedMaterial.shader.name!="Unoth/Stone Structural Damage","Unrelated pillar material unchanged after hit "+hit);
            yield return .15f;
        }
        Check(renderers.All(r=>!r.enabled)&&!lod.enabled,"Destroyed LOD renderers hidden");
        Check(UnityEngine.Object.FindObjectsOfType<StoneImpactDebris>().All(d=>d.GetComponentsInChildren<Collider>().Length==0&&d.GetComponentsInChildren<Rigidbody>().Length==0),"Transient debris cannot block movement");
        Check(stone.GetComponent<AudioSource>().spatialBlend==1&&stone.GetComponent<AudioSource>().outputAudioMixerGroup.name=="FX","Actual playback is spatial and routed to FX");
        actor.transform.position+=Vector3.left*10;
        // Fresh fixture uses the exact scene meshes/collider; only test copies are created.
        var target=UnityEngine.Object.Instantiate(template);target.SetActive(true);stone=target.GetComponent<DestructibleStoneStructure>();
        var demon=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/BattleShip_SpikesDemon"));
        foreach(var ai in demon.GetComponents<EnemyAIController>())ai.enabled=false;
        var charge=demon.GetComponent<SpikesDemonCharge>();Set(charge,"ai",null);var rb=demon.GetComponent<Rigidbody>();rb.useGravity=false;rb.constraints=RigidbodyConstraints.FreezeRotation|RigidbodyConstraints.FreezePositionY;
        var targetCollider=stone.GetComponentInChildren<Collider>();
        for(int hit=0;hit<2;hit++){
            rb.position=targetCollider.bounds.center+Vector3.back*2.4f;demon.transform.position=rb.position;rb.velocity=Vector3.zero;Physics.SyncTransforms();
            Set(charge,"chargeDirection",Vector3.forward);Call(charge,"SetPhase",DemonChargePhase.Charging,2f);
            yield return .6f;
            Check(stone.CurrentHealth==2-hit*2,"Real boss physics charge "+(hit+1)+" applies exactly 2 structural damage");
            Check(Get<DemonChargePhase>(charge,"phase")!=DemonChargePhase.Charging,"Boss consumes charge on column collision");
            yield return .3f;Check(stone.CurrentHealth==2-hit*2,"Continued contact cannot damage twice");
        }
        UnityEngine.Object.Destroy(demon);UnityEngine.Object.Destroy(target);yield return .1f;
        target=UnityEngine.Object.Instantiate(template);target.SetActive(true);stone=target.GetComponent<DestructibleStoneStructure>();
        stone.MasterTakeDamage(20);stone.MasterTakeDamage(20);Check(stone.CurrentHealth==2,"Variable weapon damage maps to configured structural damage");
        stone.MasterChargeImpact(stone.GetComponentInChildren<Collider>(),stone.transform.position);Check(stone.IsDestroyed,"Two sword hits plus one charge collapse");
        yield return 3.2f;Check(UnityEngine.Object.FindObjectsOfType<StoneImpactDebris>().Length==0,"All chips and dust cleaned up");
    }
}
