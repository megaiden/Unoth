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
public static class UnitySpikesDemonTests
{
    const string PrefabPath="Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/BattleShip_SpikesDemon.prefab";
    const string Pending="UnothDemonPlayChecks";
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
    static UnitySpikesDemonTests(){EditorApplication.update+=Update;}
    static void Update()
    {
        if(!SessionState.GetBool(Pending,false)||!EditorApplication.isPlaying||EditorApplication.isPaused)return;
        try
        {
            if(routine==null){deadline=EditorApplication.timeSinceStartup+180;routine=PlayChecks();}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Play test timeout");
            if(Time.timeAsDouble<resumeAt){EditorApplication.QueuePlayerLoopUpdate();return;}
            if(routine.MoveNext()){resumeAt=Time.timeAsDouble+(routine.Current is float seconds?seconds:0);return;}
            SessionState.SetBool(Pending,false);
            File.WriteAllText("PlayChecks.txt",string.Join("\n",results));
            Debug.Log("UNOTH_DEMON_PLAY_PASS "+passed+" checks; actual prefab in Play Mode; no two-client Photon session");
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
            Check(driver!=null&&driver.IsConfigured,"Actual prefab has 21 assigned directional clips and renderer");
            Check(prefab.GetComponentInChildren<EnemyProceduralAnimator>(true)==null,"Legacy procedural component removed only from Cyclops");
            foreach(var action in new[]{EnemySpriteAction.Idle,EnemySpriteAction.Anticipation,EnemySpriteAction.Charge,EnemySpriteAction.WallImpact,EnemySpriteAction.Vulnerable,EnemySpriteAction.Recovery,EnemySpriteAction.Death})
            foreach(var facing in new[]{EnemyFacing.Down,EnemyFacing.Left,EnemyFacing.Up})
            {
                var clip=driver.FindClip(action,facing);
                Check(clip!=null,action+" "+facing+" clip assigned");
                var bindings=AnimationUtility.GetObjectReferenceCurveBindings(clip);
                Check(bindings.Length==1&&bindings[0].propertyName=="m_Sprite"&&AnimationUtility.GetCurveBindings(clip).Length==0,clip.name+" changes sprites only");
                var keys=AnimationUtility.GetObjectReferenceCurve(clip,bindings[0]);
                int required=action==EnemySpriteAction.Death?5:action==EnemySpriteAction.Charge?6:3;
                Check(keys.Select(k=>k.value).Distinct().Count()==required,clip.name+" has distinct authored sprite references");
                Check(AnimationUtility.GetAnimationClipSettings(clip).loopTime==(action==EnemySpriteAction.Idle||action==EnemySpriteAction.Charge||action==EnemySpriteAction.Vulnerable),clip.name+" loop setting");
            }
            Check(driver.FindClip(EnemySpriteAction.Run,EnemyFacing.Up)==driver.FindClip(EnemySpriteAction.Walk,EnemyFacing.Up),"Run reuses Walk");
            Check(driver.FindClip(EnemySpriteAction.Charge,EnemyFacing.Right)==driver.FindClip(EnemySpriteAction.Charge,EnemyFacing.Left),"Right reuses Left");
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
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Real floor";floor.transform.position=new Vector3(0,-.15f,0);floor.transform.localScale=new Vector3(100,.3f,100);
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var go=UnityEngine.Object.Instantiate(prefab);enemy=go.GetComponent<EnemyAIController>();visual=go.GetComponentInChildren<EnemySpriteAnimator>();
        var charge=go.GetComponent<SpikesDemonCharge>();var health=go.GetComponent<NetworkHealth>();var body=go.GetComponent<Rigidbody>();var pose=visual.Renderer.transform;
        var baseRotation=pose.localRotation;var baseScale=pose.localScale;var basePosition=pose.localPosition;
        Set(enemy,"waitUntil",9999f);Set(enemy,"patrolDestination",go.transform.position);
        camera=new GameObject("Evidence Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.orthographic=true;camera.orthographicSize=1.4f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.15f,.18f,.2f);
        yield return .1f;
        Check(go.GetComponentInChildren<EnemyProceduralAnimator>()==null,"Initialization does not recreate legacy procedural animator");
        Check(visual.Action==EnemySpriteAction.Idle&&charge.Phase==DemonChargePhase.Protected,"Stationary protected state plays Idle");
        var idle=visual.Renderer.sprite;yield return .23f;Check(visual.Renderer.sprite!=idle,"Protected Idle changes actual frames");
        int hp=health.CurrentHealth;health.MasterTakeDamage(1);Check(health.CurrentHealth==hp,"Protected body rejects ordinary damage");
        Check(Get(charge,"impactSound")!=null&&Get(charge,"impactMixerGroup")!=null,"Impact sound and FX mixer references resolve");
        Check(go.GetComponent<PhotonView>().ObservedComponents.Contains(charge),"Actual PhotonView observes charge state");
        foreach(var direction in new[]{Vector3.left,Vector3.right,Vector3.forward,Vector3.back})
        {
            Set(enemy,"patrolDestination",go.transform.position+direction*3);yield return .18f;
            Check(visual.Action==EnemySpriteAction.Walk&&visual.Facing==EnemySpriteAnimator.ResolveFacing(new Vector2(direction.x,direction.z)),"Protected patrol uses authored direction "+direction);
            Check(visual.Renderer.flipX==(direction==Vector3.right),"Only RIGHT mirrors LEFT "+direction);
            var first=visual.Renderer.sprite;yield return .17f;Check(first!=visual.Renderer.sprite,"Locomotion advances genuine stride frames "+direction);
        }
        Set(enemy,"patrolDestination",go.transform.position);yield return .05f;
        var targetGo=new GameObject("Charge target");targetGo.transform.position=go.transform.position+Vector3.back*4;var target=targetGo.AddComponent<PlayerHealth>();
        double timeout=Time.timeAsDouble+2;
        while(charge.Phase!=DemonChargePhase.Anticipation&&Time.timeAsDouble<timeout)yield return .005f;
        Check(charge.Phase==DemonChargePhase.Anticipation&&visual.Action==EnemySpriteAction.Anticipation,"Real target starts anticipation once");
        double start=(double)Get(charge,"phaseStarted");Vector3 directionLocked=(Vector3)Get(charge,"chargeDirection");
        targetGo.transform.position+=Vector3.right*4;
        yield return .25f;
        Check((double)Get(charge,"phaseStarted")==start,"Repeated Update does not restart or queue preparation");
        Check((Vector3)Get(charge,"chargeDirection")==directionLocked,"Moving target does not change committed direction");
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Approved thin wall";wall.layer=11;wall.transform.position=go.transform.position+Vector3.back*3+Vector3.up;wall.transform.localScale=new Vector3(4,2,.04f);Physics.SyncTransforms();
        timeout=Time.timeAsDouble+2;
        while(charge.Phase!=DemonChargePhase.Charging&&Time.timeAsDouble<timeout)yield return .005f;
        Check(visual.Action==EnemySpriteAction.Charge,"Charge uses authored running clip");
        var chargeFrame=visual.Renderer.sprite;var chargePosition=body.position;yield return .12f;
        Check(visual.Renderer.sprite!=chargeFrame,"Fast charge advances actual drawings");
        Check(Vector3.Dot(body.position-chargePosition,directionLocked)>.4f&&Mathf.Abs(body.position.x-chargePosition.x)<.05f,"Physical charge follows locked straight direction");
        health.MasterTakeDamage(1);Check(health.CurrentHealth==hp,"Charging remains protected");Capture("Charge");
        timeout=Time.timeAsDouble+2;
        while(charge.Phase!=DemonChargePhase.Impact&&Time.timeAsDouble<timeout)yield return .005f;
        Check(charge.Phase==DemonChargePhase.Impact&&visual.Action==EnemySpriteAction.WallImpact,"Genuine forward wall contact selects impact clip");
        Check(body.velocity.sqrMagnitude<.001f,"Wall contact stops charge immediately");
        health.MasterTakeDamage(1);Check(health.CurrentHealth==hp,"Impact remains protected until exposed state");Capture("Wall_Impact");
        while(charge.Phase==DemonChargePhase.Impact)yield return .005f;
        Check(charge.IsVulnerable&&visual.Action==EnemySpriteAction.Vulnerable,"Impact enters exposed-core animation");
        double exposedAt=(double)Get(charge,"phaseStarted"),exposedUntil=(double)Get(charge,"phaseEnds");
        Check(Math.Abs(exposedUntil-exposedAt-2.75)<.00001,"Vulnerable interval configured to exactly2.75seconds");
        Check(go.GetComponent<DizzyStarsPresentation>().IsVisible&&go.transform.Find("WeakPoint").gameObject.activeSelf,"Dizzy stars and weak-point receiver active only while exposed");
        var exposed=visual.Renderer.sprite;yield return .22f;Check(visual.Renderer.sprite!=exposed,"Dizzy loop changes distinct drawings");
        health.MasterTakeDamage(1);Check(health.CurrentHealth==hp-1,"Only exposed state accepts ordinary sword damage");Capture("Vulnerable");
        var packet=new PhotonStream(true,null);typeof(PhotonStream).GetMethod("SetWriteStream",Flags).Invoke(packet,new object[]{new List<object>(),0});charge.OnPhotonSerializeView(packet,default(PhotonMessageInfo));
        Check(packet.ToArray().Length==6,"Charge packet includes phase,direction,clocks,cooldown,hit recipients");
        var replica=UnityEngine.Object.Instantiate(prefab,new Vector3(40,0,40),Quaternion.identity);var remote=replica.GetComponent<SpikesDemonCharge>();replica.GetComponent<EnemyAIController>().enabled=false;
        remote.OnPhotonSerializeView(new PhotonStream(false,packet.ToArray()),default(PhotonMessageInfo));var remoteVisual=replica.GetComponentInChildren<EnemySpriteAnimator>();
        Check(remote.Phase==charge.Phase&&remoteVisual.Facing==visual.Facing&&remoteVisual.Renderer.sprite==visual.Renderer.sprite,"Local Photon stream reconstructs exposed state direction and frame phase");
        // Exercise the real non-master guard against Photon client room state, without network transport.
        var client=PhotonNetwork.NetworkingClient;var oldRoom=client.CurrentRoom;var stateField=client.GetType().GetField("state",Flags);var oldState=stateField.GetValue(client);
        try
        {
            var room=new Photon.Realtime.Room("guard-test",new Photon.Realtime.RoomOptions());room.masterClientId=PhotonNetwork.LocalPlayer.ActorNumber+100;
            client.CurrentRoom=room;stateField.SetValue(client,Photon.Realtime.ClientState.Joined);
            Check(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient,"Test enters genuine Photon non-master branch locally");
            Set(remote,"phaseEnds",0d);var beforePhase=remote.Phase;int remoteHp=replica.GetComponent<NetworkHealth>().CurrentHealth;
            remote.GetType().GetMethod("Update",Flags).Invoke(remote,null);remote.GetType().GetMethod("FixedUpdate",Flags).Invoke(remote,null);
            Check(remote.Phase==beforePhase&&replica.GetComponent<Rigidbody>().velocity==Vector3.zero,"Non-master cannot advance phase or authoritative movement");
            replica.GetComponent<NetworkHealth>().MasterTakeWeakPointDamage(1);Check(replica.GetComponent<NetworkHealth>().CurrentHealth==remoteHp,"Non-master cannot apply health damage");
        }
        finally{client.CurrentRoom=oldRoom;stateField.SetValue(client,oldState);}
        Set(remote,"phaseEnds",EnemySpriteAnimator.Clock+1d);Set(replica.GetComponent<NetworkHealth>(),"damageable",false);
        remote.GetType().GetMethod("Update",Flags).Invoke(remote,null);
        Check(remote.IsVulnerable&&(bool)Get(replica.GetComponent<NetworkHealth>(),"damageable"),"Local authority handover reconstructs vulnerable damage gate without restarting phase");
        UnityEngine.Object.Destroy(replica);
        while(Time.timeAsDouble<exposedUntil-.06)yield return .01f;
        Check(charge.IsVulnerable&&(double)Get(charge,"phaseStarted")==exposedAt,"Persistent wall contact does not restart vulnerability");
        while(charge.Phase==DemonChargePhase.Vulnerable)yield return .005f;
        Check(charge.Phase==DemonChargePhase.Recovery&&visual.Action==EnemySpriteAction.Recovery,"Expiry selects recovery animation");
        Check(!go.GetComponent<DizzyStarsPresentation>().IsVisible&&!go.transform.Find("WeakPoint").gameObject.activeSelf,"Recovery immediately clears stars and weak-point receiver");
        health.MasterTakeDamage(1);Check(health.CurrentHealth==hp-1,"Recovery restores ordinary damage immunity");
        yield return .5f;Check(charge.Phase==DemonChargePhase.Protected,"Recovery returns to protected AI");
        UnityEngine.Object.Destroy(wall);UnityEngine.Object.Destroy(targetGo);UnityEngine.Object.Destroy(go);yield return .05f;
        foreach(string kind in new[]{"Timeout","Player","Enemy","Trigger","InvalidLayer","SideContact","Interrupted","HurtPreparation","Edge"})
        {var test=NegativeCase(prefab,kind);while(test.MoveNext())yield return test.Current;}
        foreach(var phase in new[]{DemonChargePhase.Charging,DemonChargePhase.Recovery,DemonChargePhase.Vulnerable})
        {var test=DeathCase(prefab,phase);while(test.MoveNext())yield return test.Current;}
    }

    static IEnumerator NegativeCase(GameObject prefab,string kind)
    {
        Vector3 origin=new Vector3(kind=="Edge"?120:25,0,0);GameObject platform=null;
        if(kind=="Edge"){platform=GameObject.CreatePrimitive(PrimitiveType.Cube);platform.transform.position=origin+Vector3.down*.15f;platform.transform.localScale=new Vector3(4,.3f,4);Physics.SyncTransforms();}
        var go=UnityEngine.Object.Instantiate(prefab,origin,Quaternion.identity);var charge=go.GetComponent<SpikesDemonCharge>();
        Set(charge,"windup",.12f);Set(charge,"maximumChargeTime",.6f);Set(charge,"recoveryDuration",.12f);
        var target=new GameObject("Negative target "+kind);target.transform.position=origin+Vector3.back*4;target.AddComponent<PlayerHealth>();
        GameObject blocker=null;PlayerHealth collisionPlayer=null;
        double timeout=Time.timeAsDouble+2;
        while(charge.Phase==DemonChargePhase.Protected&&Time.timeAsDouble<timeout)yield return .005f;
        Check(charge.Phase==DemonChargePhase.Anticipation,kind+": actual AI starts preparation");
        target.transform.position=origin+Vector3.right*5;
        if(kind=="Interrupted"){charge.enabled=false;yield return .2f;charge.enabled=true;}
        else if(kind=="HurtPreparation")go.GetComponent<NetworkHealth>().MasterTakeWeakPointDamage(1);
        else if(kind!="Timeout"&&kind!="Edge")
        {
            blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.layer=11;blocker.transform.position=origin+Vector3.back*2+Vector3.up*.5f;blocker.transform.localScale=new Vector3(2,1,.1f);
            if(kind=="Player"){collisionPlayer=blocker.AddComponent<PlayerHealth>();Set(collisionPlayer,"maxHealth",100);Set(collisionPlayer,"currentHealth",100);Set(collisionPlayer,"damageInvulnerability",0f);}
            if(kind=="Enemy")blocker.AddComponent<NetworkHealth>();
            if(kind=="Trigger")blocker.GetComponent<Collider>().isTrigger=true;
            if(kind=="InvalidLayer")blocker.layer=8;
            if(kind=="SideContact"){blocker.transform.position=origin+new Vector3(.4f,.5f,-2);blocker.transform.localScale=new Vector3(.04f,1,6);}
            Physics.SyncTransforms();
        }
        bool exposed=false,launched=false;timeout=Time.timeAsDouble+1.5;
        do{exposed|=charge.Phase==DemonChargePhase.Impact||charge.IsVulnerable;launched|=charge.Phase==DemonChargePhase.Charging;yield return .01f;}while(charge.Phase!=DemonChargePhase.Protected&&Time.timeAsDouble<timeout);
        Check(!exposed&&charge.Phase==DemonChargePhase.Protected,kind+": never opens armor and safely returns protected");
        if(kind=="HurtPreparation"||kind=="Interrupted")Check(!launched,kind+": interrupted preparation cannot launch later");
        if(collisionPlayer!=null)Check(collisionPlayer.CurrentHealth==98,"Player contact deals intended damage exactly once despite repeated contacts");
        if(kind=="Edge")Check(go.transform.position.z> -2.1f,"Ground-support check prevents charge crossing platform edge");
        UnityEngine.Object.Destroy(go);UnityEngine.Object.Destroy(target);if(blocker!=null)UnityEngine.Object.Destroy(blocker);if(platform!=null)UnityEngine.Object.Destroy(platform);yield return .03f;
    }

    static IEnumerator DeathCase(GameObject prefab,DemonChargePhase requested)
    {
        var go=UnityEngine.Object.Instantiate(prefab,new Vector3(-25,0,0),Quaternion.identity);enemy=go.GetComponent<EnemyAIController>();visual=go.GetComponentInChildren<EnemySpriteAnimator>();var charge=go.GetComponent<SpikesDemonCharge>();var health=go.GetComponent<NetworkHealth>();
        Set(charge,"windup",.12f);Set(charge,"maximumChargeTime",.6f);
        var target=new GameObject("Death interruption target");target.transform.position=go.transform.position+Vector3.back*4;target.AddComponent<PlayerHealth>();
        double timeout=Time.timeAsDouble+2;while(charge.Phase==DemonChargePhase.Protected&&Time.timeAsDouble<timeout)yield return .005f;
        target.transform.position=go.transform.position+Vector3.right*5;GameObject wall=null;
        if(requested==DemonChargePhase.Vulnerable){wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.layer=11;wall.transform.position=go.transform.position+Vector3.back*2+Vector3.up;wall.transform.localScale=new Vector3(4,2,.05f);Physics.SyncTransforms();}
        timeout=Time.timeAsDouble+3;while(charge.Phase!=requested&&Time.timeAsDouble<timeout)yield return .005f;
        Check(charge.Phase==requested,"Death scenario reaches real "+requested);
        bool gateBefore=(bool)Get(health,"damageable");health.MasterTakeWeakPointDamage(999);yield return .02f;
        Check(charge.Phase==DemonChargePhase.Dead&&visual.Action==EnemySpriteAction.Death,"Death overrides "+requested+" immediately");
        var position=go.transform.position;var frames=new HashSet<Sprite>();
        for(int i=0;i<7;i++){frames.Add(visual.Renderer.sprite);yield return .1f;}
        Check(frames.Count>=4&&visual.Renderer.sprite.name.EndsWith("_04"),"Non-looping death plays distinct drawings and holds final frame from "+requested);
        yield return .6f;
        Check(charge.Phase==DemonChargePhase.Dead&&(go.transform.position-position).sqrMagnitude<.0001f&&!go.GetComponent<DizzyStarsPresentation>().IsVisible,"No charge/recovery callbacks or stars survive death from "+requested);
        Check((bool)Get(health,"damageable")==gateBefore,"Death does not restore or change damage immunity from "+requested);
        Capture("Death_"+requested);
        UnityEngine.Object.Destroy(go);UnityEngine.Object.Destroy(target);if(wall!=null)UnityEngine.Object.Destroy(wall);yield return .03f;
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
