using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Behaviors;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.World;
[InitializeOnLoad]
public static class UnityWebGravityTests
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;static double resume;static int passed;
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,F).GetValue(o);
    static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);passed++;Debug.Log("WEB_GRAVITY_PASS "+message);}
    static UnityWebGravityTests(){EditorApplication.update+=Tick;}
    public static void Run(){UnityElevatorRegressionTests.Run();UnityEditor.SessionState.SetBool("ElevatorRegression",false);UnityEditor.SessionState.SetBool("WebGravity",true);}
    static void Tick(){if(!SessionState.GetBool("WebGravity",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null)routine=Checks();if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Debug.Log("WEB_GRAVITY_COMPLETE "+passed);EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    static GameObject Floor(Vector3 top,Vector3 size){var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.name="Controlled support";obj.transform.position=top-Vector3.up*.5f;obj.transform.localScale=size;return obj;}
    static void Position(GameObject actor,Vector3 p){actor.transform.position=p;var body=actor.GetComponent<Rigidbody>();if(body!=null){body.position=p;body.velocity=Vector3.zero;}Physics.SyncTransforms();}
    static EnemyProjectile Web(Vector3 origin,Vector3 direction){var obj=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/WebProjectile"),origin,Quaternion.LookRotation(direction));var web=obj.GetComponent<EnemyProjectile>();web.MasterLaunch(direction,1,PlayerStatusType.Webbed,2);return web;}
    static IEnumerator Checks(){
        Application.runInBackground=true;yield return .3f;
        foreach(var ai in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())ai.gameObject.SetActive(false);
        var actor=GameObject.Find("MapAcceptanceNaika");var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;actor.GetComponent<Rigidbody>().isKinematic=true;
        var health=actor.GetComponent<PlayerHealth>();var status=actor.GetComponent<PlayerStatusController>();
        var source=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Spider_Green"),new Vector3(200,1,200),Quaternion.identity);
        yield return .2f;var aiSource=source.GetComponent<EnemyAIController>();Set(aiSource,"detectionRadius",.1f);source.GetComponent<Rigidbody>().isKinematic=true;
        var ranged=source.GetComponent<EnemyRangedAttack>();
        foreach(float elevation in new[]{0f,2f,-2f}){
            Position(actor,new Vector3(200,1+elevation,204));health.MasterRespawnFull(0);
            Set(ranged,"nextShot",0d);Set(ranged,"preparingShot",false);
            Check(ranged.MasterTick(health),"Green Spider starts real ranged action height="+elevation);yield return .22f;ranged.MasterTick(health);
            var projectile=UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Single(p=>p.name.StartsWith("WebProjectile"));projectile.enabled=false;
            Vector3 aim=PlanarCollisionProbe.PhysicsBounds(actor.GetComponent<Collider>()).center-projectile.transform.position;
            Check(Vector3.Dot(aim.normalized,Get<Vector3>(projectile,"direction"))>.999f,"Web aims at actual 3D capsule height="+elevation);
            Check(projectile.GetComponentInChildren<SpriteRenderer>()!=null&&projectile.GetComponentInChildren<MeshRenderer>()==null,"Authored web uses transparent SpriteRenderer");
            Call(projectile,"LateUpdate");var camera=PlayerTargetRegistry.LocalGameplayCamera;
            Check(camera!=null&&Mathf.Abs(Vector3.Dot(projectile.transform.Find("Visual").forward,camera.transform.forward))>.999f,"Web billboard preserves camera-facing plane");
            Set(projectile,"speed",300f);Call(projectile,"Update");
            Check(health.CurrentHealth==health.MaxHealth-1&&status.IsWebbed,"Swept web hits raised/lowered actual Naika");
            double until=Get<double>(status,"webbedUntil");Call(projectile,"OnTriggerEnter",actor.GetComponent<Collider>());
            Check(health.CurrentHealth==health.MaxHealth-1&&until==Get<double>(status,"webbedUntil"),"Duplicate contact cannot reapply damage or Webbed");
            yield return .05f;
        }
        Position(actor,new Vector3(200,1,204));health.MasterRespawnFull(0);
        var wall=Floor(new Vector3(200,2,202),new Vector3(3,3,.04f));Physics.SyncTransforms();
        Set(ranged,"nextShot",0d);Set(ranged,"preparingShot",false);ranged.MasterTick(health);yield return .22f;ranged.MasterTick(health);
        Check(!UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Any(p=>p.name.StartsWith("WebProjectile")),"Real Green Spider refuses shot through thin Default-layer wall");
        var blocked=Web(new Vector3(200,1,200.8f),Vector3.forward);blocked.enabled=false;Set(blocked,"speed",300f);Call(blocked,"Update");
        Check(Get<bool>(blocked,"arrowImpacted")&&health.IsFullHealth&&blocked.transform.position.z<202.2f,"Swept web hits thin wall before player");
        yield return .05f;UnityEngine.Object.Destroy(wall);UnityEngine.Object.Destroy(source);yield return .05f;
        Position(actor,new Vector3(220,1,220));
        var upper=Floor(new Vector3(200,0,200),new Vector3(4,1,4));var lower=Floor(new Vector3(203.5f,-4,200),new Vector3(3,1,4));
        var rows=new List<string>{"enemy,phase,x,y,z,velocityY"};
        foreach(string name in new[]{"Spider_Brown","Spider_RedBlack","Spider_Green","Spider_White","Spider_Mother","Goblin_Sword","Goblin_Bow","Goblin_Staff","Cyclops","BattleShip_SpikesDemon"}){
            lower.GetComponent<Collider>().enabled=true;
            var enemy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/"+name),new Vector3(200,.5f,200),Quaternion.identity);
            yield return .1f;var ai=enemy.GetComponent<EnemyAIController>();var rb=enemy.GetComponent<Rigidbody>();var hp=enemy.GetComponent<NetworkHealth>();
            foreach(var behaviour in enemy.GetComponents<MonoBehaviour>())if(!(behaviour is Photon.Pun.PhotonView))behaviour.enabled=false;
            Check(rb.useGravity&&!rb.isKinematic&&(rb.constraints&RigidbodyConstraints.FreezePositionY)==0,name+" authoritative gravity and free Y");
            Physics.autoSimulation=false;Physics.SyncTransforms();for(int i=0;i<80;i++)Physics.Simulate(.02f);
            float initialY=rb.position.y;
            Set(ai,"state",EnemyAIState.Patrol);Set(ai,"patrolDestination",new Vector3(208,initialY,200));
            for(int i=0;i<200;i++){Call(ai,"FixedUpdate");Physics.Simulate(.02f);}
            Check(rb.position.x<202f&&Mathf.Abs(rb.position.y-initialY)<.2f,name+" navigation stops before pit");
            rows.Add(string.Join(",",name,"edge",rb.position.x,rb.position.y,rb.position.z,rb.velocity.y));
            Position(enemy,new Vector3(203,initialY,200));
            for(int i=0;i<120;i++){Call(ai,"FixedUpdate");Physics.Simulate(.02f);}
            Check(rb.position.y<initialY-3&&rb.position.y>initialY-4.3f&&Mathf.Abs(rb.velocity.y)<.15f&&!hp.IsDead,name+" physically falls and lands on lower platform");
            rows.Add(string.Join(",",name,"landed",rb.position.x,rb.position.y,rb.position.z,rb.velocity.y));
            lower.GetComponent<Collider>().enabled=false;Physics.SyncTransforms();
            for(int i=0;i<180&&!hp.IsDead;i++){Call(ai,"FixedUpdate");Physics.Simulate(.02f);}
            Check(hp.IsDead,name+" bottomless pit triggers normal authoritative death");
            rows.Add(string.Join(",",name,"void",rb.position.x,rb.position.y,rb.position.z,rb.velocity.y));
            Physics.autoSimulation=true;UnityEngine.Object.Destroy(enemy);yield return .05f;
        }
        Directory.CreateDirectory(Path.GetFullPath("../../ElevatorReview"));File.WriteAllLines(Path.GetFullPath("../../ElevatorReview/EnemyGravity.csv"),rows);
    }
}
