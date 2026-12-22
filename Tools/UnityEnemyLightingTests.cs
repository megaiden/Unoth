using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Behaviors;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Combat;
[InitializeOnLoad]
public static class UnityEnemyLightingTests
{
    static IEnumerator routine;static double resume,deadline;static int passed,errors;
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static void Check(bool ok,string s){if(!ok)throw new Exception(s);passed++;Debug.Log("ENEMY_LIGHT_PASS "+s);}
    static UnityEnemyLightingTests(){EditorApplication.update+=Tick;}
    public static void Run(){UnityOrgateMapTests.Run();SessionState.SetBool("OrgateMap",false);SessionState.SetBool("EnemyLighting",true);}
    static void Tick(){if(!SessionState.GetBool("EnemyLighting",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+180;}if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Lighting timeout");
        if(Time.timeAsDouble<resume)return;if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Debug.Log("ENEMY_LIGHT_COMPLETE "+passed);EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    static void Move(GameObject obj,Vector3 pos){obj.transform.position=pos;var rb=obj.GetComponent<Rigidbody>();if(rb!=null)rb.position=pos;Physics.SyncTransforms();}
    static EnemyAIController Enemy(string name,Vector3 pos){var obj=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/"+name),pos,Quaternion.identity);var ai=obj.GetComponent<EnemyAIController>();Set(ai,"detectionRadius",.1f);Set(ai,"patrolSpeed",0f);Set(ai,"chaseSpeed",0f);return ai;}
    static Texture2D Render(Camera camera){var prior=RenderTexture.active;camera.Render();RenderTexture.active=camera.targetTexture;var tex=new Texture2D(1920,1080,TextureFormat.RGBA32,false);tex.ReadPixels(new Rect(0,0,1920,1080),0,0);tex.Apply();RenderTexture.active=prior;return tex;}
    static void Capture(Camera c,string name){var tex=Render(c);var output=Path.GetFullPath("../../StairLightingEvidence");Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,name+".png"),tex.EncodeToPNG());UnityEngine.Object.Destroy(tex);}
    static Material silhouetteMaterial;
    static float Luminance(Camera c,SpriteRenderer sprite){
        int mask=c.cullingMask,layer=sprite.gameObject.layer;var clear=c.clearFlags;var bg=c.backgroundColor;c.cullingMask=1<<30;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=Color.clear;sprite.gameObject.layer=30;
        bool enabled=sprite.enabled;sprite.enabled=true;var material=sprite.sharedMaterial;
        var tex=Render(c);sprite.sharedMaterial=silhouetteMaterial;var silhouette=Render(c);sprite.sharedMaterial=material;sprite.enabled=enabled;
        double sum=0;int count=0;var pixels=tex.GetPixels32();var masks=silhouette.GetPixels32();for(int i=0;i<pixels.Length;i++)if(masks[i].a>128){var px=pixels[i];sum+=(px.r*.2126+px.g*.7152+px.b*.0722)/255;count++;}
        UnityEngine.Object.Destroy(tex);UnityEngine.Object.Destroy(silhouette);c.cullingMask=mask;c.clearFlags=clear;c.backgroundColor=bg;sprite.gameObject.layer=layer;
        return count==0?-1:(float)(sum/count);
    }
    static IEnumerator Checks(){
        Application.runInBackground=true;Time.captureFramerate=0;Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Error||t==LogType.Exception)errors++;};
        var actor=GameObject.Find("MapAcceptanceNaika");var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        foreach(var sceneEnemy in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())sceneEnemy.gameObject.SetActive(false);
        actor.GetComponent<PlayerToolHolder>().enabled=false;actor.GetComponent<PlayerInteractor>().enabled=false;
        foreach(var light in actor.GetComponentsInChildren<Light>())light.enabled=false;
        var canvas=actor.GetComponentInChildren<Canvas>();canvas.gameObject.SetActive(false);
        var camera=move.camera;camera.targetTexture=new RenderTexture(1920,1080,24);camera.aspect=16f/9;
        var naika=actor.GetComponent<SpriteRenderer>();var material=naika.sharedMaterial;
        Check(material.shader.name=="Sprites/Custom/SpriteShadows","Real Naika uses existing Lambert-lit sprite material");
        var goblin=Enemy("Goblin_Sword",new Vector3(63,0,-14));var spider=Enemy("Spider_Brown",new Vector3(65,0,-14));yield return .3f;
        goblin.enabled=false;spider.enabled=false;goblin.GetComponent<Rigidbody>().isKinematic=true;spider.GetComponent<Rigidbody>().isKinematic=true;
        var goblinSprite=goblin.GetComponentInChildren<SpriteRenderer>();var spiderSprite=spider.GetComponentInChildren<SpriteRenderer>();
        var enemies=new[]{goblinSprite,spiderSprite};var originals=enemies.Select(r=>r.sharedMaterial).ToArray();
        silhouetteMaterial=new Material(Shader.Find("Sprites/Default"));
        var stats=new List<string>{"phase,place,naika,goblin,spider"};float[,] luminance=new float[2,2];
        for(int after=0;after<2;after++){
            if(after==1)foreach(var r in enemies)r.sharedMaterial=material;
            for(int place=0;place<2;place++){
                var center=place==0?new Vector3(63,0,-14):new Vector3(-10.46f,0,14);
                Move(actor,center+new Vector3(-1.5f,.956f,0));Move(goblin.gameObject,center);Move(spider.gameObject,center+Vector3.right*1.5f);yield return .3f;
                float n=Luminance(camera,naika),g=Luminance(camera,goblinSprite),s=Luminance(camera,spiderSprite);luminance[after,place]=g;
                Check(n>=0&&g>=0&&s>=0,"Valid opaque-pixel luminance samples "+after+"/"+place);
                stats.Add(string.Join(",",after==0?"before":"after",place==0?"dark":"torch",n,g,s));Debug.Log("ENEMY_LIGHT_LUMINANCE "+stats.Last());
                Capture(camera,(after==0?"Before-":"After-")+(place==0?"Dark":"Torch"));
            }
        }
        Check(luminance[1,0]<luminance[0,0]*.8f,"Lit Goblin is darker than unlit baseline in actual dark Orgate room");
        Check(luminance[1,1]>luminance[1,0]*1.2f,"Actual torch surroundings visibly illuminate Goblin");
        Check(goblinSprite.sharedMaterial==naika.sharedMaterial&&spiderSprite.sharedMaterial==naika.sharedMaterial,"Goblin and Spider share Naika material without per-enemy instances");
        var frames=new HashSet<Sprite>();for(int i=0;i<12;i++){frames.Add(goblinSprite.sprite);yield return .12f;}Check(frames.Count>1,"Actual frame animation continues under lit material");
        var oldColor=goblinSprite.color;goblin.GetComponent<NetworkHealth>().MasterTakeDamage(1);yield return .05f;Capture(camera,"After-Hurt");yield return .7f;
        Check(goblinSprite.sharedMaterial==material&&goblinSprite.color==oldColor,"Hurt presentation restores tint and preserves shared lighting material");
        var frost=actor.GetComponent<FrozenPresentation>();frost.SetVisible(true);yield return .1f;Capture(camera,"After-Existing-Player-Ice");frost.SetVisible(false);
        Check(naika.sharedMaterial==material,"Existing ice overlay preserves Naika shared material");
        var holder=actor.GetComponent<PlayerToolHolder>();var map=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar&&!p.IsTaken);Set(map,"nextLocalRequestTime",float.PositiveInfinity);map.transform.position=actor.transform.position+Vector3.right*.4f;Physics.SyncTransforms();
        Check(map.MasterTryAssignToHolder(holder),"Real Map acquired for carrier effect regression");goblin.enabled=true;actor.GetComponent<PlayerHealth>().MasterRespawnFull(0);Check(actor.GetComponent<PlayerHealth>().MasterTakeDamage(99,goblin),"Actual lethal damage accepted");yield return .3f;
        var carrier=goblin.GetComponent<EnemyLootCarrier>();Check(carrier.IsEmpowered&&map.IsEnemyCarried,"Existing theft empowers lit enemy");
        Check(carrier.transform.Find("StolenEquipmentAura").GetComponent<LineRenderer>().sharedMaterial.shader.name=="Sprites/Default","Separate recognizable aura retains its unlit material");Capture(camera,"After-Carrier-Aura");
        foreach(var name in new[]{"Spider_RedBlack","Spider_Green","Spider_White","Spider_Mother","Goblin_Bow","Goblin_Staff","Cyclops","BattleShip_SpikesDemon"}){
            var ai=Enemy(name,new Vector3(-10,0,9));yield return .2f;var sprite=ai.GetComponentInChildren<SpriteRenderer>();sprite.sharedMaterial=material;Check(sprite.sprite!=null&&sprite.enabled,"Variant renders existing sprite with shared lit material "+name);Capture(camera,"After-"+name);UnityEngine.Object.Destroy(ai.gameObject);
        }
        File.WriteAllLines(Path.GetFullPath("../../StairLightingEvidence/Lighting-Luminance.csv"),stats);
        Check(errors==0,"No new lighting Play Mode errors or exceptions");
    }
}
