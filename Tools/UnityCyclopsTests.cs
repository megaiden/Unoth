using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Photon.Pun;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Player;

[InitializeOnLoad]
public static class UnityCyclopsTests
{
    const string PrefabPath="Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/Cyclops.prefab";
    const string Pending="UnothCyclopsPlayChecks";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;
    static double resumeAt, deadline;
    static int passed;
    static readonly List<string> results=new List<string>();
    static EnemyAIController enemy;
    static EnemySpriteAnimator visual;
    static Camera camera;
    static void Set(object o,string name,object value)=>o.GetType().GetField(name,Flags).SetValue(o,value);
    static object Get(object o,string name)=>o.GetType().GetField(name,Flags).GetValue(o);
    static void Check(bool ok,string description){if(!ok)throw new Exception("FAILED: "+description);passed++;results.Add(description);Debug.Log("PASS: "+description);}
    static UnityCyclopsTests(){EditorApplication.update+=Update;}
    static void Update()
    {
        if(!SessionState.GetBool(Pending,false)||!EditorApplication.isPlaying||EditorApplication.isPaused)return;
        try
        {
            if(routine==null){deadline=EditorApplication.timeSinceStartup+60;routine=PlayChecks();}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Play test timeout");
            if(Time.timeAsDouble<resumeAt){EditorApplication.QueuePlayerLoopUpdate();return;}
            if(routine.MoveNext()){resumeAt=Time.timeAsDouble+(routine.Current is float seconds?seconds:0);return;}
            SessionState.SetBool(Pending,false);
            File.WriteAllText("PlayChecks.txt",string.Join("\n",results));
            Debug.Log("UNOTH_CYCLOPS_PLAY_PASS "+passed+" checks; actual prefab in Play Mode; no two-client Photon session");
            EditorApplication.Exit(0);
        }
        catch(Exception e){SessionState.SetBool(Pending,false);Debug.LogException(e);EditorApplication.Exit(1);}
    }

    public static void Run()
    {
        try
        {
            var scripts=new Dictionary<string,MonoScript>();
            foreach(var dll in Directory.GetFiles("Assets/Plugins","*.dll"))
                foreach(var script in AssetDatabase.LoadAllAssetsAtPath(dll).OfType<MonoScript>())
                    if(!scripts.ContainsKey(script.name))scripts.Add(script.name,script);
            var mapping=new Dictionary<string,string>();
            foreach(var line in File.ReadAllLines("ScriptGuids.txt"))
            {
                var pair=line.Split('|');
                if(scripts.TryGetValue(pair[1],out var script)&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script,out string guid,out long id))
                    mapping[pair[0]]="{fileID: "+id+", guid: "+guid+", type: 3}";
            }
            foreach(var asset in new[]{PrefabPath})
            { var original=File.ReadAllText(asset);
            File.WriteAllText(asset,Regex.Replace(original,@"\{fileID: 11500000, guid: (\w+), type: 3\}",m=>mapping.TryGetValue(m.Groups[1].Value,out string value)?value:m.Value)); }
            AssetDatabase.Refresh();
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var driver=prefab.GetComponentInChildren<EnemySpriteAnimator>(true);
            Check(driver!=null&&driver.IsConfigured,"Actual prefab has 15 assigned directional clips and renderer");
            Check(prefab.GetComponentInChildren<EnemyProceduralAnimator>(true)==null,"Legacy procedural component removed only from Cyclops");
            foreach(var action in new[]{EnemySpriteAction.Idle,EnemySpriteAction.Walk,EnemySpriteAction.Attack,EnemySpriteAction.Hurt,EnemySpriteAction.Death})
            foreach(var facing in new[]{EnemyFacing.Down,EnemyFacing.Left,EnemyFacing.Up})
            {
                var clip=driver.FindClip(action,facing);
                Check(clip!=null,action+" "+facing+" clip assigned");
                var bindings=AnimationUtility.GetObjectReferenceCurveBindings(clip);
                Check(bindings.Length==1&&bindings[0].propertyName=="m_Sprite"&&AnimationUtility.GetCurveBindings(clip).Length==0,clip.name+" changes sprites only");
                var keys=AnimationUtility.GetObjectReferenceCurve(clip,bindings[0]);
                int required=action==EnemySpriteAction.Idle||action==EnemySpriteAction.Hurt?3:action==EnemySpriteAction.Death?5:6;
                Check(keys.Select(k=>k.value).Distinct().Count()==required,clip.name+" has distinct authored sprite references");
                Check(AnimationUtility.GetAnimationClipSettings(clip).loopTime==(action==EnemySpriteAction.Idle||action==EnemySpriteAction.Walk),clip.name+" loop setting");
            }
            Check(driver.FindClip(EnemySpriteAction.Run,EnemyFacing.Up)==driver.FindClip(EnemySpriteAction.Walk,EnemyFacing.Up),"Run reuses Walk");
            Check(driver.FindClip(EnemySpriteAction.Attack,EnemyFacing.Right)==driver.FindClip(EnemySpriteAction.Attack,EnemyFacing.Left),"Right reuses Left");
            File.WriteAllText("AssetChecks.txt",string.Join("\n",results));
            Directory.CreateDirectory("Assets/Resources");
            if(AssetDatabase.LoadAssetAtPath<ServerSettings>("Assets/Resources/PhotonServerSettings.asset")==null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ServerSettings>(),"Assets/Resources/PhotonServerSettings.asset");
            AssetDatabase.SaveAssets();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),"Assets/GoblinTest.unity");
            passed=0;results.Clear();
            SessionState.SetBool(Pending,true);
            EditorApplication.EnterPlaymode();
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }

    static IEnumerator PlayChecks()
    {
        Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=60;
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Test floor";floor.transform.position=new Vector3(0,-.15f,0);floor.transform.localScale=new Vector3(30,.3f,30);
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var go=UnityEngine.Object.Instantiate(prefab);go.name="Cyclops";
        enemy=go.GetComponent<EnemyAIController>();visual=go.GetComponentInChildren<EnemySpriteAnimator>();
        var body=go.GetComponent<Rigidbody>();var pose=visual.Renderer.transform;
        var baseRotation=pose.localRotation;var baseScale=pose.localScale;var basePosition=pose.localPosition;
        Set(enemy,"waitUntil",9999f);
        camera=new GameObject("Evidence Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.orthographic=true;camera.orthographicSize=1.1f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.15f,.18f,.2f);
        yield return .1f;
        Check(go.GetComponentInChildren<EnemyProceduralAnimator>()==null,"Awake/Start do not recreate procedural animator");
        foreach(var direction in new[]{Vector3.left,Vector3.right,Vector3.forward,Vector3.back})
        {
            Set(enemy,"patrolDestination",go.transform.position+direction*3);
            yield return .18f;
            Check(visual.Action==EnemySpriteAction.Walk,"Actual patrol uses walk "+direction);
            Check(visual.Facing==EnemySpriteAnimator.ResolveFacing(new Vector2(direction.x,direction.z)),"Actual velocity selects direction "+direction);
            Check(visual.Renderer.flipX==(direction==Vector3.right),"Only RIGHT mirrors "+direction);
            var first=visual.Renderer.sprite;
            yield return .17f;
            Check(visual.Renderer.sprite!=first,"Actual patrol changes sprite frames "+direction);
            Capture("Walk_"+visual.Facing);
        }
        Set(enemy,"patrolDestination",go.transform.position);
        yield return .12f;
        Check(visual.Action==EnemySpriteAction.Idle,"Stopped patrol uses Idle");
        var idle=visual.Renderer.sprite;yield return .23f;
        Check(visual.Renderer.sprite!=idle,"Idle advances distinct breathing frames");
        var playerGo=new GameObject("Slam target");playerGo.transform.position=go.transform.position+Vector3.back*3;
        var player=playerGo.AddComponent<PlayerHealth>();Set(player,"maxHealth",100);Set(player,"currentHealth",100);Set(player,"damageInvulnerability",0f);
        var statuses=playerGo.AddComponent<PlayerStatusController>();
        yield return .18f;
        Check(enemy.State==EnemyAIState.Chase&&visual.Action==EnemySpriteAction.Walk,"Real target detection uses heavy Walk during slow Cyclops chase");Capture("Chase");
        playerGo.transform.position=go.transform.position+Vector3.back*1.6f;
        playerGo.AddComponent<SphereCollider>();playerGo.AddComponent<BoxCollider>();
        var outsideGo=new GameObject("Outside area");outsideGo.transform.position=go.transform.position+Vector3.right*4;
        var outside=outsideGo.AddComponent<PlayerHealth>();var outsideStatus=outsideGo.AddComponent<PlayerStatusController>();
        var immuneGo=new GameObject("Invulnerable player");immuneGo.transform.position=go.transform.position+Vector3.left*1.8f;
        var immune=immuneGo.AddComponent<PlayerHealth>();immune.MasterRespawnFull(10f);var immuneStatus=immuneGo.AddComponent<PlayerStatusController>();
        var smash=go.GetComponent<CyclopsSmash>();double until=Time.timeAsDouble+2;
        while(enemy.State!=EnemyAIState.Attack&&Time.timeAsDouble<until)yield return .005f;
        Check(enemy.State==EnemyAIState.Attack&&visual.Action==EnemySpriteAction.Attack,"Real slam range starts authored windup");
        double started=(double)Get(enemy,"presentationStateStartedAt");var initial=visual.Renderer.sprite;
        while(Time.timeAsDouble<started+.3)yield return .005f;
        Check(player.CurrentHealth==100&&!statuses.IsStunned,"Windup has no damage or stun");
        Check(visual.Renderer.sprite!=initial,"Mace windup changes actual sprite");
        while(Time.timeAsDouble<started+.655)yield return .001f;
        Check(player.CurrentHealth==98&&statuses.IsStunned,"Impact applies configured damage and stun");
        Check(visual.Renderer.sprite.name.EndsWith("_04"),"Slam impact lands on fifth drawing");
        double stunEnd=(double)Get(statuses,"stunnedUntil");
        Check(Math.Abs(stunEnd-Time.timeAsDouble-1.4)<.04,"Stun deadline is exactly impact clock plus1.4seconds (frame sampling tolerance)");
        Check(statuses.BlocksActions&&playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Stun blocks actions and displays three local stars");
        Check(outside.CurrentHealth==5&&!outsideStatus.IsStunned,"Outside radius unaffected");
        Check(immune.CurrentHealth==5&&!immuneStatus.IsStunned,"Existing player invulnerability blocks whole slam hit");
        Capture("Slam_Impact");yield return .12f;
        Check(player.CurrentHealth==98,"Two player colliders still take one damage event per slam");
        var stream=new PhotonStream(true,null);
        typeof(PhotonStream).GetMethod("SetWriteStream",Flags).Invoke(stream,new object[]{new List<object>(),0});
        enemy.OnPhotonSerializeView(stream,default(PhotonMessageInfo));
        Check(stream.ToArray().Length==13 && stream.ToArray()[7] is bool && stream.ToArray()[11] is Vector2 && stream.ToArray()[12] is double,"Network packet contains movement, micro-stun clocks, resume state and animation facing/phase without per-frame sprite RPC");
        var replica=UnityEngine.Object.Instantiate(prefab,new Vector3(20,0,20),Quaternion.identity);
        var remote=replica.GetComponent<EnemyAIController>();remote.enabled=false;
        remote.OnPhotonSerializeView(new PhotonStream(false,stream.ToArray()),default(PhotonMessageInfo));
        var remoteVisual=replica.GetComponentInChildren<EnemySpriteAnimator>();
        Check(remoteVisual.Action==visual.Action&&remoteVisual.Facing==visual.Facing&&remoteVisual.Renderer.sprite==visual.Renderer.sprite,"Photon stream roundtrip preserves attack direction and phase (local simulation)");
        UnityEngine.Object.Destroy(replica);
        while(Time.timeAsDouble<stunEnd-.05)yield return .005f;
        Check(statuses.IsStunned,"Stun remains until scheduled expiry");
        while(Time.timeAsDouble<stunEnd+.03)yield return .005f;
        Check(!statuses.IsStunned&&!statuses.BlocksActions&&!playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"At1.4s action block and dizzy stars clear together");
        Check(player.CurrentHealth==98,"Cooldown does not repeat slam");
        Set(smash,"nextAttack",0d);yield return .05f;
        Check((bool)Get(smash,"attacking"),"New slam pending before interruption");
        playerGo.transform.position=new Vector3(100,0,100);outsideGo.transform.position=new Vector3(110,0,100);immuneGo.transform.position=new Vector3(120,0,100);
        go.GetComponent<NetworkHealth>().MasterTakeDamage(1);
        Check(enemy.State==EnemyAIState.Hurt&&visual.Action==EnemySpriteAction.Hurt,"Accepted authoritative damage selects Hurt over Attack");
        var hurt=visual.Renderer.sprite;yield return .12f;
        Check(!(bool)Get(smash,"attacking"),"Hurt cancels pending slam impact");
        Check(visual.Renderer.sprite!=hurt,"Hurt changes actual sprites");Capture("Hurt");
        go.GetComponent<NetworkHealth>().MasterTakeDamage(99);
        Check(enemy.State==EnemyAIState.Dead&&visual.Action==EnemySpriteAction.Death,"Lethal damage gives Death priority");
        var deadStart=go.transform.position;var deadFrames=new HashSet<Sprite>();
        for(int i=0;i<7;i++){deadFrames.Add(visual.Renderer.sprite);yield return .13f;}
        Check(deadFrames.Count>=4,"Death plays at least four distinct frames in actual Play Mode");
        var corpse=visual.Renderer.sprite;yield return .4f;
        Check(visual.Renderer.sprite==corpse&&corpse.name.EndsWith("_04"),"Death holds final corpse without looping");
        Check((go.transform.position-deadStart).sqrMagnitude<.0001f&&!go.GetComponent<Collider>().enabled,"Dead physics root remains still and damage collider disabled");
        Check(pose.localPosition==basePosition&&pose.localScale==baseScale&&pose.localRotation==baseRotation,"All presentation leaves visual transforms and physics hierarchy unchanged");
        Capture("Death_Final");
        Check(player.CurrentHealth==98,"Death and interrupted windup never apply a delayed slam");
        statuses.MasterApply(PlayerStatusType.Stun,1.4f);Check(playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Manual status setup shows stars for death cleanup test");
        player.MasterTakeDamage(999);Check(!statuses.IsStunned&&!playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Death immediately removes stun and stars");
        player.MasterRespawnFull(0);Check(!statuses.BlocksActions&&!playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Respawn has no stale stun or stars");
    }
    static void Capture(string name)
    {
        if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
        Vector3 focus=enemy.transform.position+new Vector3(0,.2f,.45f);
        camera.transform.position=focus+new Vector3(0,4,-2.31f);camera.transform.LookAt(focus);
        var target=new RenderTexture(512,512,24);camera.targetTexture=target;camera.Render();
        var old=RenderTexture.active;RenderTexture.active=target;
        var image=new Texture2D(512,512,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,512,512),0,0);image.Apply();
        Directory.CreateDirectory("Evidence");File.WriteAllBytes("Evidence/"+name+".png",image.EncodeToPNG());
        RenderTexture.active=old;camera.targetTexture=null;UnityEngine.Object.Destroy(image);UnityEngine.Object.Destroy(target);
    }
}
