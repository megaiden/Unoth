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
using Behaviors;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Dungeon;

[InitializeOnLoad]
public static class UnityCombatExpansionTests
{
    const string Enemies="Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/";
    const string Naika="Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly string Output=Path.GetFullPath("../../Evidence");
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,Flags).SetValue(o,v);
    static object Get(object o,string n)=>o.GetType().GetField(n,Flags).GetValue(o);
    static void Call(object o,string n,params object[] v)=>o.GetType().GetMethod(n,Flags).Invoke(o,v);
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);Debug.Log("PASS: "+text);}
    static void Remap()
    {
        var scripts=new Dictionary<string,MonoScript>();
        foreach(var dll in Directory.GetFiles("Assets/Plugins","*.dll"))
        foreach(var s in AssetDatabase.LoadAllAssetsAtPath(dll).OfType<MonoScript>())if(!scripts.ContainsKey(s.name))scripts.Add(s.name,s);
        var mappings=new Dictionary<string,string>();
        foreach(var line in File.ReadAllLines("ScriptGuids.txt")){
            var p=line.Split('|');
            if(scripts.TryGetValue(p[1],out var s)&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s,out string guid,out long id))mappings[p[0]]="{fileID: "+id+", guid: "+guid+", type: 3}";
        }
        foreach(var file in Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Where(f=>f.EndsWith(".prefab")||f.EndsWith(".unity"))){
            var old=File.ReadAllText(file);var edited=Regex.Replace(old,@"\{fileID: 11500000, guid: (\w+), type: 3\}",m=>mappings.TryGetValue(m.Groups[1].Value,out var v)?v:m.Value);
            if(old!=edited)File.WriteAllText(file,edited);
        }
        AssetDatabase.Refresh();Directory.CreateDirectory(Output);
    }
    static void Capture(Camera cam,string name,int width=1920,int height=1080)
    {
        var rt=new RenderTexture(width,height,24);var previous=cam.targetTexture;cam.targetTexture=rt;cam.Render();
        var old=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(width,height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();File.WriteAllBytes(Path.Combine(Output,name+".png"),image.EncodeToPNG());
        RenderTexture.active=old;cam.targetTexture=previous;UnityEngine.Object.DestroyImmediate(image);rt.Release();UnityEngine.Object.DestroyImmediate(rt);
    }
    static GameObject Actor;static EnemyAIController Bow;static Camera Camera;
    static IEnumerator routine;static double resume,deadline;
    static UnityCombatExpansionTests(){EditorApplication.update+=Tick;}
    static void Tick()
    {
        if(!SessionState.GetBool("CombatArrowPlay",false)||!EditorApplication.isPlaying||EditorApplication.isPaused)return;
        try{
            if(routine==null){routine=SessionState.GetBool("CombatFeatures",false)?FeatureChecks():ArrowChecks();deadline=EditorApplication.timeSinceStartup+240;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Combat Play Mode timed out");
            if(Time.timeAsDouble<resume){EditorApplication.QueuePlayerLoopUpdate();return;}
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float s?s:0);return;}
            SessionState.SetBool("CombatArrowPlay",false);Debug.Log("COMBAT_"+(SessionState.GetBool("CombatFeatures",false)?"FEATURES":"ARROW")+"_PLAY_PASS actual prefabs / offline scripted scenarios, not two clients");EditorApplication.Exit(0);
        }catch(Exception e){SessionState.SetBool("CombatArrowPlay",false);Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Scene()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        foreach(var c in UnityEngine.Object.FindObjectsOfType<Camera>())Debug.Log("ARROW_SCENE_CAMERA "+c.name+" active="+c.isActiveAndEnabled+" tag="+c.tag+" pos="+c.transform.position+" rot="+c.transform.eulerAngles);
        Bow=UnityEngine.Object.FindObjectsOfType<EnemyAIController>().FirstOrDefault(e=>e.name.Contains("Goblin_Bow"));
        foreach(var e in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())Debug.Log("ARROW_ENEMY "+e.name+" "+e.transform.position);
        if(Bow==null)throw new Exception("No real Goblin_Bow instance in Orgate");
        Actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Naika));
        Actor.transform.SetPositionAndRotation(Bow.transform.position+new Vector3(-2,0,2),Quaternion.Euler(60,0,0));
        Camera=Actor.GetComponent<PlayerActionsBehaviour>().camera;
        Debug.Log("ARROW_PLAYER_CAMERA pos="+Camera.transform.position+" rot="+Camera.transform.eulerAngles+" fov="+Camera.fieldOfView+" bow="+Bow.transform.position);
    }
    public static void Baseline()
    {
        try{
            Remap();Scene();
            var arrow=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Enemies+"Projectiles/ArrowProjectile.prefab")).GetComponent<EnemyProjectile>();
            arrow.transform.position=(Bow.transform.position+Actor.transform.position)*.5f+Vector3.up*.5f;
            var travel=(Actor.transform.position-Bow.transform.position).normalized;arrow.transform.rotation=Quaternion.LookRotation(travel);
            Call(arrow,"Awake");Set(arrow,"direction",travel);Call(arrow,"LateUpdate");
            Debug.Log("ARROW_BASELINE camera="+(Get(arrow,"localCamera") as Camera)?.name+" normalDot="+Vector3.Dot(arrow.transform.Find("Visual").forward,Camera.transform.forward));
            Capture(Camera,"Arrow-Before-Orgate");
            Debug.Log("COMBAT_BASELINE_DONE actual Orgate / actual Naika camera, editor capture only");EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void ArrowPlay()
    {
        try{
            Remap();Scene();
            // Suppress room networking/bootstrap/puzzle automation only in this
            // disposable copy. Preserve all scene geometry, lights and colliders.
            foreach(var b in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())if(!b.transform.IsChildOf(Actor.transform))b.enabled=false;
            Actor.name="CombatTestNaika";Bow.name="CombatTestBow";
            Actor.transform.position+=Vector3.up;
            Directory.CreateDirectory("Assets/Resources");
            if(Resources.Load<ServerSettings>("PhotonServerSettings")==null)AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ServerSettings>(),"Assets/Resources/PhotonServerSettings.asset");
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),"Assets/CombatTest.unity");
            SessionState.SetBool("CombatArrowPlay",true);EditorApplication.EnterPlaymode();
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Features(){SessionState.SetBool("CombatFeatures",true);ArrowPlay();}
    static PhotonStream Packet(IPunObservable source)
    {
        var packet=new PhotonStream(true,null);
        typeof(PhotonStream).GetMethod("SetWriteStream",Flags).Invoke(packet,new object[]{new List<object>(),0});
        source.OnPhotonSerializeView(packet,default);return packet;
    }
    static IEnumerator FeatureChecks()
    {
        Application.runInBackground=true;QualitySettings.vSyncCount=0;Time.captureFramerate=60;
        Actor=GameObject.Find("CombatTestNaika");Bow=GameObject.Find("CombatTestBow").GetComponent<EnemyAIController>();
        Camera=Actor.GetComponent<PlayerActionsBehaviour>().camera;
        var movement=Actor.GetComponent<PlayerActionsBehaviour>();movement.enabled=false;Actor.GetComponent<Rigidbody>().isKinematic=true;
        Screen.SetResolution(1920,1080,false);Camera.targetTexture=new RenderTexture(1920,1080,24);Camera.aspect=16f/9f;
        var player=Actor.GetComponent<PlayerHealth>();var statuses=Actor.GetComponent<PlayerStatusController>();
        yield return .1f;
        var hud=Actor.GetComponent<EnemyHealthBarUI>();Check(hud!=null,"Naika has assigned shared health HUD");
        var spawned=new List<GameObject>();
        var names=new[]{"Goblin_Sword","Goblin_Bow","Goblin_Staff","Cyclops","BattleShip_SpikesDemon","Spider_Brown","Spider_Green","Spider_RedBlack"};
        for(int i=0;i<names.Length;i++){
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Enemies+names[i]+".prefab");Check(prefab!=null,"Roster prefab "+names[i]);
            var go=UnityEngine.Object.Instantiate(prefab,Bow.transform.position+new Vector3((i%4-1)*1.3f,0,(i/4)*2.3f),Quaternion.identity);spawned.Add(go);
            var ai=go.GetComponent<EnemyAIController>();Set(ai,"detectionRadius",.1f);Set(ai,"waitUntil",99999f);Set(ai,"patrolDestination",go.transform.position);go.GetComponent<Rigidbody>().isKinematic=true;
            var ranged=go.GetComponent<EnemyRangedAttack>();if(ranged!=null)Set(ranged,"nextShot",99999d);
            var staff=go.GetComponent<GoblinStaffHealer>();if(staff!=null)staff.enabled=false;
            var charge=go.GetComponent<SpikesDemonCharge>();if(charge!=null){Set(charge,"nextCharge",99999d);}
        }
        yield return .12f;
        Check(hud.VisibleCount>=5,"Shared HUD shows multiple real roster enemies, including spiders");
        Check(Actor.GetComponentsInChildren<Canvas>(true).Length==1,"Health bars add no per-enemy or duplicate Canvas");
        Check(spawned.All(g=>g.GetComponentInChildren<Canvas>()==null),"Enemy prefabs remain Canvas-free");
        var first=spawned[0].GetComponent<NetworkHealth>();first.MasterTakeDamage(1);yield return .12f;
        Check(Actor.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.name=="Current-Max"&&t.text==first.CurrentHealth+"/"+first.MaxHealth),"Health label follows real damage");
        Capture(Camera,"HealthBars-Damage");first.MasterHeal(1);yield return .25f;
        Capture(Camera,"HealthBars-Heal");
        Vector3 firstPosition=first.transform.position;int inView=hud.VisibleCount;
        first.transform.position=Actor.transform.position+Vector3.one*100;yield return .05f;Check(hud.VisibleCount<inView,"Outside-view enemy bar hidden");
        first.transform.position=firstPosition;yield return .05f;
        var hideWall=GameObject.CreatePrimitive(PrimitiveType.Cube);hideWall.transform.position=Vector3.Lerp(Camera.transform.position,first.GetComponentInChildren<SpriteRenderer>().bounds.center,.75f);hideWall.transform.localScale=Vector3.one*2;Physics.SyncTransforms();yield return .06f;
        Check(hud.VisibleCount<inView,"Opaque solid hides enemy bar");UnityEngine.Object.Destroy(hideWall);yield return .05f;
        var packet=Packet(first);Set(first,"currentHealth",1);first.OnPhotonSerializeView(new PhotonStream(false,packet.ToArray()),default);
        Check(first.CurrentHealth==first.MaxHealth,"Existing health packet restores replica value used by HUD");
        int visible=hud.VisibleCount;first.MasterTakeDamage(99);yield return .06f;Check(hud.VisibleCount<visible,"Dead enemy bar hidden immediately");
        foreach(var go in spawned)UnityEngine.Object.Destroy(go);yield return .05f;

        // Real staff prefab and cast clips, live moving player, heal first.
        var staffGo=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Enemies+"Goblin_Staff.prefab"),Bow.transform.position,Quaternion.identity);
        var staffAI=staffGo.GetComponent<EnemyAIController>();var healer=staffGo.GetComponent<GoblinStaffHealer>();healer.enabled=false;staffGo.GetComponent<Rigidbody>().isKinematic=true;
        var allyGo=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Enemies+"Goblin_Sword.prefab"),Bow.transform.position+Vector3.right,Quaternion.identity);
        var ally=allyGo.GetComponent<NetworkHealth>();allyGo.GetComponent<Rigidbody>().isKinematic=true;allyGo.GetComponent<EnemyAIController>().enabled=false;
        yield return .02f;ally.MasterTakeFractionalDamage(.1f);Set(healer,"nextHeal",0d);Physics.SyncTransforms();healer.enabled=true;
        double end=Time.timeAsDouble+2;
        while(ally.EffectiveHealth<ally.MaxHealth&&Time.timeAsDouble<end)yield return .01f;
        Check(ally.EffectiveHealth==ally.MaxHealth,"Staff heals fractional Bow wound before ice; heal completes before offensive ice: health="+ally.CurrentHealth+" spell="+Get(healer,"selectedSpell")+" ai="+staffAI.State);
        Check(UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Length==0,"Heal cast releases no ice projectile");
        yield return .25f;Set(healer,"nextHeal",0d);
        end=Time.timeAsDouble+2;
        while(Get(healer,"selectedSpell").ToString()!="Ice"&&Time.timeAsDouble<end)yield return .01f;
        Check(Get(healer,"selectedSpell").ToString()=="Ice","Full-health allies permit explicit Ice selection");
        Actor.transform.position+=Vector3.right*.2f;
        while(UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Length==0&&Time.timeAsDouble<end)yield return .001f;
        var shots=UnityEngine.Object.FindObjectsOfType<EnemyProjectile>();Check(shots.Length==1&&shots[0].name.StartsWith("IceProjectile"),"Exactly one configured ice projectile at cast release");
        var ice=shots[0];Vector3 flight=(Vector3)Get(ice,"direction");
        Capture(Camera,"Ice-CastRelease");
        Actor.transform.position+=Vector3.left*.05f;
        yield return .03f;Check(ice!=null&&((Vector3)Get(ice,"direction"))==flight,"Ice flight is fixed after release");Capture(Camera,"Ice-Flight");
        int hp=player.CurrentHealth;end=Time.timeAsDouble+2;
        while(!statuses.IsFrozen&&Time.timeAsDouble<end)yield return .01f;
        Check(statuses.IsFrozen&&player.CurrentHealth==hp-1,"Accepted ice hit damages once and freezes actual Naika");
        healer.enabled=false;staffAI.enabled=false;
        Check(Mathf.Abs(movement.StatusMovementMultiplier-.45f)<.001f&&!movement.IsMovementLocked,"Ice slows to 45 percent without immobilizing");
        double expires=(double)Get(statuses,"frozenUntil");Check(expires-Time.timeAsDouble>2.65&&expires-Time.timeAsDouble<=2.8,"Frozen duration is 2.8 seconds");
        var source=Actor.GetComponent<SpriteRenderer>();Color color=source.color;Material material=source.sharedMaterial;
        yield return 1.15f; // Capture after damage blink; freeze still has >1.5s left.
        Capture(Camera,"Ice-FrozenNaika");Check(source.color==color&&source.sharedMaterial==material,"Ice tint preserves source color and shared material");
        float baseSpeed=movement.moveSpeed;var body=Actor.GetComponent<Rigidbody>();Vector3 before=body.position;
        Set(movement,"moveVector",Vector3.left);Call(movement,"FixedUpdate");yield return .03f;
        Check(Mathf.Abs(Vector3.Distance(before,body.position)-baseSpeed*.45f*Time.fixedDeltaTime)<.015f,"Measured Rigidbody step uses temporary 0.45 multiplier");
        Set(movement,"moveVector",Vector3.zero);
        statuses.MasterApply(PlayerStatusType.Stun,.15f);Check(movement.IsMovementLocked,"Stun still locks movement during ice");
        yield return .2f;Check(!movement.IsMovementLocked&&statuses.IsFrozen&&movement.StatusMovementMultiplier==.45f,"Stun expires back to remaining ice slow");
        statuses.MasterApply(PlayerStatusType.Webbed,.15f);yield return .2f;Check(!movement.IsMovementLocked&&statuses.IsFrozen,"Web expiration retains ice timer");
        statuses.MasterApply(PlayerStatusType.Frozen,2.8f);Check((double)Get(statuses,"frozenUntil")>expires&&movement.StatusMovementMultiplier==.45f,"Ice refreshes duration without stacking multiplier");
        statuses.MasterClearAll();Check(movement.moveSpeed==baseSpeed&&movement.StatusMovementMultiplier==1&&!Actor.GetComponent<FrozenPresentation>().IsVisible,"Clear restores base movement and removes frost");
        statuses.MasterApply(PlayerStatusType.Frozen,.1f);yield return .15f;Check(!statuses.IsFrozen&&movement.StatusMovementMultiplier==1,"Natural ice expiry restores movement");
        // Invulnerable target: ice must not sneak a status through rejected damage.
        player.MasterRespawnFull(2);var blocked=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/IceProjectile"),Actor.transform.position+Vector3.up*.2f,Quaternion.identity).GetComponent<EnemyProjectile>();
        Call(blocked,"OnTriggerEnter",Actor.GetComponent<Collider>());Check(!statuses.IsFrozen&&player.CurrentHealth==player.MaxHealth,"Invulnerability rejects damage AND frozen status");
        statuses.MasterApply(PlayerStatusType.Frozen,2.8f);Set(player,"nextAllowedDamageTime",0d);player.MasterTakeDamage(99);yield return .03f;
        Check(!statuses.IsFrozen&&!Actor.GetComponent<FrozenPresentation>().IsVisible&&movement.StatusMovementMultiplier==1,"Death clears frozen movement and appearance");
        player.MasterRespawnFull(0);statuses.MasterClearAll();Check(!statuses.IsFrozen,"Respawn has no stale freeze");
        Call(statuses,"RPC_SetStatuses",0d,0d,0d,Time.timeAsDouble+2.8);Check(statuses.IsFrozen&&Actor.GetComponent<FrozenPresentation>().IsVisible,"Remote status RPC reconstructs frozen appearance");statuses.MasterClearAll();
        UnityEngine.Object.Destroy(staffGo);UnityEngine.Object.Destroy(allyGo);
        Vector3 playerCenter=Actor.GetComponent<Collider>().bounds.center;
        var iceWall=GameObject.CreatePrimitive(PrimitiveType.Cube);iceWall.transform.position=playerCenter+Vector3.left*1.3f;iceWall.transform.localScale=new Vector3(.025f,2,2);Physics.SyncTransforms();
        var wallIce=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/IceProjectile"),playerCenter+Vector3.left*2.5f,Quaternion.identity).GetComponent<EnemyProjectile>();
        wallIce.MasterLaunch(Vector3.right,1,PlayerStatusType.Frozen,2.8f);yield return .7f;
        Check(wallIce==null&&!statuses.IsFrozen&&player.CurrentHealth==player.MaxHealth,"Physical ice projectile stops at thin wall without applying slow");UnityEngine.Object.Destroy(iceWall);


        // Genuine rigidbody contact with the configured breakable-door prefab.
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(1000,-.2f,0);floor.transform.localScale=new Vector3(20,.4f,20);
        var doorPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems/ChargeBreakableDoor.prefab");
        var doorGo=UnityEngine.Object.Instantiate(doorPrefab,new Vector3(1000,0,0),Quaternion.identity);
        var door=doorGo.GetComponent<ChargeBreakableDoor>();var durability=doorGo.GetComponent<BreakableWall>();var collider=doorGo.GetComponent<Collider>();
        Check(door!=null&&door.CanReceiveCharge(collider),"Actual door prefab explicitly opts into charge with existing durability");
        Check(!door.CanReceiveCharge(floor.GetComponent<Collider>()),"Ordinary collider cannot be damaged by door adapter");
        var trigger=doorGo.AddComponent<BoxCollider>();trigger.isTrigger=true;
        Set(door,"blockingCollider",trigger);Check(!door.CanReceiveCharge(trigger),"Trigger rejected");
        Set(door,"blockingCollider",collider);UnityEngine.Object.Destroy(trigger);
        var nav=doorGo.AddComponent<UnityEngine.AI.NavMeshObstacle>();Set(door,"navigationBlocker",nav);
        Physics.SyncTransforms();Vector3 direction=collider.bounds.size.x<collider.bounds.size.z?Vector3.right:Vector3.forward;
        Vector3 start=collider.bounds.center-direction*2.4f;start.y=.05f;
        var demonGo=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Enemies+"BattleShip_SpikesDemon.prefab"),start,Quaternion.identity);
        var demon=demonGo.GetComponent<SpikesDemonCharge>();var demonBody=demonGo.GetComponent<Rigidbody>();
        yield return .03f;
        for(int impact=0;impact<2;impact++){
            demonBody.position=start;demonBody.velocity=Vector3.zero;Set(demon,"chargeDirection",direction);Call(demon,"SetPhase",DemonChargePhase.Charging,2f);Physics.SyncTransforms();
            int previous=durability.CurrentHealth;end=Time.timeAsDouble+1.5;
            while(demon.Phase==DemonChargePhase.Charging&&Time.timeAsDouble<end)yield return .01f;
            Check(demon.Phase==DemonChargePhase.Impact||demon.Phase==DemonChargePhase.Vulnerable,"Physical door contact stops charge and starts impact");
            Check(durability.CurrentHealth==Mathf.Max(0,previous-2),"Exactly one authoritative door damage event per charge");
            int after=durability.CurrentHealth;yield return .4f;Check(durability.CurrentHealth==after&&demon.IsVulnerable,"Persistent contact does not repeat damage; vulnerability follows impact");
            Check(Math.Abs((double)Get(demon,"phaseEnds")-(double)Get(demon,"phaseStarted")-2.75)<.001,"Door impact preserves configured 2.75s vulnerability");
        }
        Check(durability.IsDestroyed&&!collider.enabled&&!nav.enabled,"Zero durability removes solid passage and route blocker");
        var wallPacket=Packet(durability);var replica=UnityEngine.Object.Instantiate(doorPrefab,new Vector3(1000,0,8),Quaternion.identity);
        replica.GetComponent<BreakableWall>().OnPhotonSerializeView(new PhotonStream(false,wallPacket.ToArray()),default);yield return .02f;
        Check(!replica.GetComponent<Collider>().enabled&&replica.GetComponent<MeshFilter>().sharedMesh==doorGo.GetComponent<MeshFilter>().sharedMesh,"Replica durability produces same broken mesh and open passage");
        // Replay of the buffered state used by late joiners.
        Call(replica.GetComponent<BreakableWall>(),"RPC_SetCurrentHealth",0);Check(!replica.GetComponent<Collider>().enabled,"Late-join health-state replay retains broken door");
        demonBody.position=new Vector3(1007,0,5);Set(demon,"chargeDirection",Vector3.forward);Call(demon,"SetPhase",DemonChargePhase.Charging,.05f);yield return .1f;
        Check(demon.Phase==DemonChargePhase.Recovery&&!demon.IsVulnerable,"Charge timeout recovers without vulnerability");
        var client=PhotonNetwork.NetworkingClient;var oldRoom=client.CurrentRoom;var stateField=client.GetType().GetField("state",Flags);var oldState=stateField.GetValue(client);
        try{
            var room=new Photon.Realtime.Room("combat-guard",new Photon.Realtime.RoomOptions());room.masterClientId=PhotonNetwork.LocalPlayer.ActorNumber+100;client.CurrentRoom=room;stateField.SetValue(client,Photon.Realtime.ClientState.Joined);
            Check(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient,"Exercise actual non-master guards locally");
            Check(!door.MasterChargeImpact(collider,99),"Non-master door damage rejected");
            statuses.MasterApply(PlayerStatusType.Frozen,2.8f);Check(!statuses.IsFrozen,"Non-master cannot apply frozen status");
        }finally{client.CurrentRoom=oldRoom;stateField.SetValue(client,oldState);}
        UnityEngine.Object.Destroy(demonGo);UnityEngine.Object.Destroy(doorGo);UnityEngine.Object.Destroy(replica);UnityEngine.Object.Destroy(floor);
    }
    static IEnumerator ArrowChecks()
    {
        Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=60;Time.captureFramerate=60;
        Directory.CreateDirectory(Output);
        Actor=GameObject.Find("CombatTestNaika");Bow=GameObject.Find("CombatTestBow").GetComponent<EnemyAIController>();
        Camera=Actor.GetComponent<PlayerActionsBehaviour>().camera;
        Actor.GetComponent<PlayerActionsBehaviour>().enabled=false;
        Screen.SetResolution(1920,1080,false);Camera.targetTexture=new RenderTexture(1920,1080,24);Camera.aspect=16f/9f;
        Actor.GetComponent<Rigidbody>().isKinematic=true;
        // Keep the actual camera hierarchy and projection, as spawned at 60deg.
        yield return .15f;
        Check(PlayerTargetRegistry.LocalGameplayCamera==Camera,"Untagged local Naika gameplay camera resolved");
        var prefab=Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/ArrowProjectile");
        Check(prefab!=null,"Actual referenced arrow prefab available");
        Vector3 center=Bow.transform.position+new Vector3(-.5f,.7f,0);
        var camPosition=Camera.transform.position;var camRotation=Camera.transform.rotation;
        var names=new[]{"E","NE","N","NW","W","SW","S","SE"};
        var metrics=new List<string>();
        for(int i=0;i<8;i++){
            float angle=i*Mathf.PI/4;
            Vector3 direction=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)).normalized;
            var shot=UnityEngine.Object.Instantiate(prefab,center-direction*.5f,Quaternion.LookRotation(direction)).GetComponent<EnemyProjectile>();
            shot.MasterLaunch(direction,1,default(PlayerStatusType),0);
            for(int frame=0;frame<4;frame++){
                yield return .035f;Check(shot!=null,"Orgate flight survives frame "+names[i]+"/"+frame);
                var visual=shot.transform.Find("Visual");var sr=visual.GetComponent<SpriteRenderer>();
                Check(Vector3.Dot(visual.forward,Camera.transform.forward)>.9999f,"Camera-facing surface "+names[i]);
                var delta=Camera.WorldToScreenPoint(shot.transform.position+direction)-Camera.WorldToScreenPoint(shot.transform.position);
                var tip=Camera.WorldToScreenPoint(visual.position+visual.right*.1f)-Camera.WorldToScreenPoint(visual.position);
                Check(Vector2.Dot(((Vector2)delta).normalized,((Vector2)tip).normalized)>.999f,"Sprite tip follows physical flight "+names[i]);
                Check(Vector3.Distance((Vector3)Get(shot,"direction"),direction)<.0001f,"Flight direction remains fixed "+names[i]);
                Capture(Camera,"Arrow-"+names[i]+"-"+frame);
                if(frame==1){
                    var old=Camera.targetTexture;var rt=new RenderTexture(1920,1080,24);Camera.targetTexture=rt;
                    // Opaque source extent x=90..633 at 512 PPU, measured from alpha.
                    float length=(Camera.WorldToScreenPoint(visual.TransformPoint(new Vector3((633-333.5f)/512f,0,0)))-Camera.WorldToScreenPoint(visual.TransformPoint(new Vector3((90-333.5f)/512f,0,0)))).magnitude;
                    metrics.Add(names[i]+" length1080="+length.ToString("F2"));
                    Camera.targetTexture=old;UnityEngine.Object.Destroy(rt);
                    Check(length>=30&&length<=50,"Readable 30-50px arrow "+names[i]+" measured="+length);
                    Capture(Camera,"Arrow-"+names[i]+"-720",1280,720);
                }
            }
            UnityEngine.Object.Destroy(shot.gameObject);yield return .01f;
        }
        Check(Camera.transform.position==camPosition&&Camera.transform.rotation==camRotation,"Unmodified normal Naika gameplay camera");
        File.WriteAllLines(Path.Combine(Output,"ArrowMetrics.txt"),metrics);
        // Use the real archer's animated windup and socket. Target moves during
        // windup, then after release: release aim must update once, never home.
        Bow.enabled=true;Bow.GetComponent<Rigidbody>().isKinematic=true;
        var ranged=Bow.GetComponent<EnemyRangedAttack>();ranged.enabled=true;
        Set(Bow,"waitUntil",99999f);Set(Bow,"patrolDestination",Bow.transform.position);
        var health=Actor.GetComponent<PlayerHealth>();
        Actor.transform.position=Bow.transform.position+new Vector3(-2,1,2);
        yield return .08f;
        double limit=Time.timeAsDouble+2;
        while(!ranged.IsPreparingShot&&Time.timeAsDouble<limit){ranged.MasterTick(health);yield return .005f;}
        Check(ranged.IsPreparingShot,"Actual bow begins authored attack in Orgate");
        Actor.transform.position+=Vector3.right*.35f;
        while(UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Length==0&&Time.timeAsDouble<limit)yield return .001f;
        var arrows=UnityEngine.Object.FindObjectsOfType<EnemyProjectile>();Check(arrows.Length==1,"Exactly one actual release projectile");
        var arrow=arrows[0];var travel=(Vector3)Get(arrow,"direction");
        var facing=Bow.VisualFacing;var socket=facing==EnemyFacing.Down?(Vector3)Get(ranged,"downBowSocket"):facing==EnemyFacing.Up?(Vector3)Get(ranged,"upBowSocket"):(Vector3)Get(ranged,"leftBowSocket");
        if(facing==EnemyFacing.Right)socket.x=-socket.x;
        Vector3 origin=((Transform)Get(ranged,"bowVisual")).TransformPoint(socket);
        Check(Vector3.Dot(travel,(Actor.transform.position+Vector3.up*.45f-origin).normalized)>.999f,"Moving target aimed at RELEASE including Y");
        Capture(Camera,"Arrow-ActualBowRelease");
        Actor.transform.position+=Vector3.left*.4f;yield return .05f;
        Check(arrow!=null&&Vector3.Distance(travel,(Vector3)Get(arrow,"direction"))<.00001f,"Arrow does not home after release");
        Capture(Camera,"Arrow-MovingNaika");
        // Elevated actual platform archer: retain the actual platform location.
        var elevated=UnityEngine.Object.FindObjectsOfType<EnemyAIController>().First(e=>e.name.Contains("Goblin_Bow")&&e.transform.position.y>1.9f);
        Actor.transform.position=elevated.transform.position+new Vector3(-1.5f,1,1.2f);
        var elevatedDirection=(Actor.transform.position+Vector3.up*.45f-(elevated.transform.position+Vector3.up*.6f)).normalized;
        var high=UnityEngine.Object.Instantiate(prefab,elevated.transform.position+Vector3.up*.6f,Quaternion.LookRotation(elevatedDirection)).GetComponent<EnemyProjectile>();
        high.MasterLaunch(elevatedDirection,1,default(PlayerStatusType),0);yield return .02f;
        Check(high!=null&&Mathf.Abs(((Vector3)Get(high,"direction")).y)>.1f,"Elevated trajectory preserves vertical component");
        Capture(Camera,"Arrow-ElevatedPlatform");
    }
}
