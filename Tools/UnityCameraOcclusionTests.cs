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
using UnityEngine.Rendering;
using Photon.Pun;
using Behaviors;
using Unoth.DemoGameplay.Player;

public static class UnityCameraOcclusionTests
{
    static int passed;
    static readonly BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
    static void Check(bool condition, string message)
    { if (!condition) throw new Exception("FAILED: " + message); passed++; Debug.Log("PASS: " + message); }
    static void Set(object o, string field, object value) => o.GetType().GetField(field, flags).SetValue(o, value);
    static object Get(object o, string field) => o.GetType().GetField(field, flags).GetValue(o);
    static void Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, flags).Invoke(o, args);
    static string Output => Path.GetFullPath(Path.Combine(Application.dataPath, "../../"));
    static Shader FadeShader => AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/LocalDungeonFade.shader");
    static Shader SilhouetteShader => AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/LocalPlayerSilhouette.shader");
    static Material WallMaterial => AssetDatabase.LoadAssetAtPath<Material>("Assets/ZerinLabs_enviroKit_RetroBundleDungeons/Materials/Materials_sewers/mat_sewers_variationA.mat");
    static void Step(LocalCameraOcclusion effect)
    { Set(effect, "nextDetection", 0f); Call(effect, "Tick", .25f); }
    static int Count(LocalCameraOcclusion effect) => ((IDictionary)Get(effect, "fades")).Count;
    static GameObject Wall(string name, Vector3 position, Vector3 size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
        go.transform.position = position; go.transform.localScale = size;
        go.layer = 14; go.GetComponent<Renderer>().sharedMaterial = WallMaterial; return go;
    }
    static LocalCameraOcclusion Configure(GameObject actor, Camera camera, SpriteRenderer sprite)
    {
        var view = actor.GetComponent<PhotonView>() ?? actor.AddComponent<PhotonView>();
        var movement = actor.GetComponent<PlayerActionsBehaviour>() ?? actor.AddComponent<PlayerActionsBehaviour>();
        movement.camera = camera;
        var effect = actor.GetComponent<LocalCameraOcclusion>() ?? actor.AddComponent<LocalCameraOcclusion>();
        Set(effect, "ownerView", view); Set(effect, "player", movement); Set(effect, "bodySprite", sprite);
        Set(effect, "dungeonFadeShader", FadeShader); Set(effect, "silhouetteShader", SilhouetteShader);
        Call(effect, "Awake"); Call(effect, "OnDisable"); Call(effect, "OnEnable");
        return effect;
    }
    static void RemapScripts()
    {
        var scripts = new Dictionary<string, MonoScript>();
        foreach (var dll in Directory.GetFiles("Assets/Plugins", "*.dll"))
            foreach (var script in AssetDatabase.LoadAllAssetsAtPath(dll).OfType<MonoScript>())
                if (!scripts.ContainsKey(script.name)) scripts.Add(script.name, script);
        var mappings = new Dictionary<string, string>();
        foreach (string line in File.ReadAllLines("ScriptGuids.txt"))
        {
            var parts = line.Split('|');
            if (scripts.TryGetValue(parts[1], out MonoScript script) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script, out string guid, out long id))
                mappings[parts[0]] = "{fileID: " + id + ", guid: " + guid + ", type: 3}";
        }
        foreach (string file in Directory.GetFiles("Assets", "*", SearchOption.AllDirectories).Where(p => p.EndsWith(".prefab") || p.EndsWith(".unity")))
        {
            string original = File.ReadAllText(file);
            string changed = Regex.Replace(original, @"\{fileID: 11500000, guid: (\w+), type: 3\}", m => mappings.TryGetValue(m.Groups[1].Value, out string value) ? value : m.Value);
            if (changed != original) File.WriteAllText(file, changed);
        }
        AssetDatabase.Refresh();
    }
    public static void Run() => RunChecks(true);
    public static void VerifyFinal() => RunChecks(false);
    static void RunChecks(bool renderOrgate)
    {
        try
        {
            if (renderOrgate) RemapScripts();
            Check(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Real graphics device available");
            Check(FadeShader != null && FadeShader.isSupported && !ShaderUtil.ShaderHasError(FadeShader), "Fade shader compiles on actual graphics device");
            Check(SilhouetteShader != null && SilhouetteShader.isSupported && !ShaderUtil.ShaderHasError(SilhouetteShader), "Silhouette shader compiles");
            Check(WallMaterial.shader.name == "zerinlabs/sh_SOLID_standardWithVertexColor", "Actual Orgate wall shader inspected");
            Synthetic();
            if (renderOrgate) RenderOrgate();
            Debug.Log("UNOTH_OCCLUSION_PASS " + passed);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Synthetic()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("LocalCamera"); var camera = camGo.AddComponent<Camera>();
        camera.transform.position = new Vector3(0,2,-8); camera.transform.LookAt(new Vector3(0,1,0));
        var actor = new GameObject("OwnedNaika"); var sprite = actor.AddComponent<SpriteRenderer>();
        var texture = new Texture2D(16,32); var pixels = Enumerable.Repeat(new Color(.8f,.2f,.15f,1),512).ToArray(); texture.SetPixels(pixels); texture.Apply();
        sprite.sprite = Sprite.Create(texture, new Rect(0,0,16,32), new Vector2(.5f,0),16); sprite.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        var effect = Configure(actor,camera,sprite);
        Physics.SyncTransforms(); Step(effect); Check(Count(effect)==0,"Visible player has no faded geometry");
        var wall = Wall("ForegroundWall",new Vector3(0,1,-3),new Vector3(3,3,.3f));
        var renderer = wall.GetComponent<MeshRenderer>(); var collider = wall.GetComponent<Collider>(); Material original = renderer.sharedMaterial;
        Physics.SyncTransforms(); Step(effect); Check(Count(effect)==1,"Head torso feet detect obstructing section");
        Check(renderer.sharedMaterial==original,"Original material intact outside camera scope");
        Call(effect,"BeforeCamera",camera);
        Check(renderer.sharedMaterial!=original && renderer.sharedMaterial.shader==FadeShader,"Local camera uses deliberate material variant");
        Check(Mathf.Abs(renderer.sharedMaterial.GetFloat("_Visibility")-.3f)<.001f,"Target coverage is 30 percent");
        Check(renderer.sharedMaterial.GetTexture("_MainTex")==original.GetTexture("_MainTex") && renderer.sharedMaterial.GetColor("_Color")==original.GetColor("_Color"),"Texture and tint preserved");
        Check(collider.enabled && !collider.isTrigger && wall.activeSelf,"Collision and object activity unchanged");
        var otherGo = new GameObject("OtherCamera"); var other = otherGo.AddComponent<Camera>();
        Call(effect,"BeforeCamera",other); Check(renderer.sharedMaterial==original,"Other camera restores opaque originals");
        Call(effect,"BeforeCamera",camera); Call(effect,"AfterCamera",camera); Check(renderer.sharedMaterial==original,"After render restores originals");
        other.CopyFrom(camera); other.transform.SetPositionAndRotation(camera.transform.position,camera.transform.rotation);
        Color32[] opaque=RenderPixels(other), faded=RenderPixels(camera);
        Check(!opaque.SequenceEqual(faded),"Actual gameplay camera render differs from opaque secondary camera");
        bool stableOrder=true;
        for(int order=0;order<6;order++)
        {
            Color32[] first=RenderPixels(order%2==0 ? camera : other);
            Color32[] secondImage=RenderPixels(order%2==0 ? other : camera);
            stableOrder &= (order%2==0 ? faded : opaque).SequenceEqual(first) &&
                (order%2==0 ? opaque : faded).SequenceEqual(secondImage) && renderer.sharedMaterial==original;
        }
        Check(stableOrder,"Alternating camera order produces stable pixels and opaque secondary rendering");
        other.orthographic=true; other.orthographicSize=4f;
        Color32[] minimap=RenderPixels(other); RenderPixels(camera);
        Check(minimap.SequenceEqual(RenderPixels(other)),"Orthographic minimap unaffected after gameplay render");
        Call(effect,"BeforeCamera",camera); Call(effect,"BeforeCamera",other);
        Check(renderer.sharedMaterial==original,"Interrupted main render restored before minimap without post-render callback");
        other.orthographic=false;
        var second = Wall("SecondSection",new Vector3(0,1,-5),new Vector3(3,3,.3f)); Physics.SyncTransforms(); Step(effect);
        Check(Count(effect)==2,"Multiple sections are detected");
        Call(effect,"BeforeCamera",camera); Call(effect,"OnDisable");
        Check(renderer.sharedMaterial==original && second.GetComponent<Renderer>().sharedMaterial==original && Count(effect)==0,"Disable restores every overlapping occluder");
        Call(effect,"OnEnable"); Step(effect);
        second.transform.position=Vector3.right*10; Physics.SyncTransforms(); Step(effect); Check(Count(effect)==1,"Nearby nonobstructing wall remains opaque");
        wall.transform.position=Vector3.right*10; Physics.SyncTransforms(); Step(effect); Check(Count(effect)==0,"Leaving occlusion restores and releases local materials");
        int materialCount=Resources.FindObjectsOfTypeAll<Material>().Count(m=>m.shader==FadeShader);
        bool cyclesRestore=true;
        for(int cycle=0;cycle<25;cycle++)
        {
            wall.transform.position=new Vector3(0,1,-3); Physics.SyncTransforms(); Step(effect);
            Call(effect,"BeforeCamera",camera); Material local=renderer.sharedMaterial; Call(effect,"AfterCamera",camera);
            wall.transform.position=Vector3.right*10; Physics.SyncTransforms(); Step(effect);
            cyclesRestore &= local==null && renderer.sharedMaterial==original && Count(effect)==0;
        }
        Check(cyclesRestore && Resources.FindObjectsOfTypeAll<Material>().Count(m=>m.shader==FadeShader)==materialCount,"25 enter/exit cycles dispose local materials without accumulating instances");
        wall.transform.position=new Vector3(0,1,-3); Physics.SyncTransforms();
        Set(effect,"nextDetection",0f); Call(effect,"Tick",.055f); Call(effect,"BeforeCamera",camera);
        float partial=renderer.sharedMaterial.GetFloat("_Visibility"); Check(partial>.3f && partial<1f,"Fade interpolates rather than snapping"); Call(effect,"AfterCamera",camera);
        camera.transform.position=Vector3.right*9; camera.transform.LookAt(Vector3.up); Step(effect); Check(Count(effect)==0,"Rapid camera relocation clears old sections");
        camera.transform.position=new Vector3(0,2,-8); camera.transform.LookAt(Vector3.up); Step(effect);
        Call(effect,"BeforeCamera",camera); Call(effect,"OnDisable"); Check(renderer.sharedMaterial==original && Count(effect)==0,"Disable restores an applied fade"); Call(effect,"OnEnable");
        wall.transform.localScale=new Vector3(30,3,.3f); Physics.SyncTransforms(); Step(effect);
        Check(Count(effect)==0 && (bool)Get(effect,"needsSilhouette"),"Combined mesh stays opaque and uses silhouette");
        Call(effect,"BeforeCamera",camera); Check(camera.GetCommandBuffers(CameraEvent.AfterForwardAlpha).Length==1,"Silhouette submitted only to owning camera");
        Check(other.GetCommandBuffers(CameraEvent.AfterForwardAlpha).Length==0,"Other camera has no silhouette"); Call(effect,"AfterCamera",camera);
        Check(camera.GetCommandBuffers(CameraEvent.AfterForwardAlpha).Length==0,"Silhouette command removed after camera");
        wall.transform.position=Vector3.right*50; Physics.SyncTransforms(); Step(effect); Call(effect,"BeforeCamera",camera);
        Check(!(bool)Get(effect,"needsSilhouette") && (float)Get(effect,"fallbackOpacity")==0f && camera.GetCommandBuffers(CameraEvent.AfterForwardAlpha).Length==0,"Silhouette disappears when character becomes visible");
        wall.transform.position=new Vector3(0,1,-3);
        wall.transform.localScale=new Vector3(3,3,.3f); collider.isTrigger=true; Physics.SyncTransforms(); Step(effect); Check(Count(effect)==0 && !(bool)Get(effect,"needsSilhouette"),"Trigger excluded"); collider.isTrigger=false;
        wall.layer=13; Physics.SyncTransforms(); Step(effect); Check(Count(effect)==0,"Ground layer excluded"); wall.layer=14;
        Step(effect); Check(Count(effect)==1,"Wall reentry restores fade capability");
        var health=actor.AddComponent<PlayerHealth>(); Set(effect,"health",health); Set(health,"currentHealth",0);
        Step(effect); Check(Count(effect)==0 && renderer.sharedMaterial==original,"Death clears wall presentation");
        Set(health,"currentHealth",5); Step(effect); Check(Count(effect)==1,"Respawn reacquires visibility target");
        camera.enabled=false; Step(effect); Check(Count(effect)==0,"Disabled camera cleans materials");
        camera.enabled=true; Step(effect); Check(Count(effect)==1,"Reenabled camera resumes detection");
        Call(effect,"SceneUnloaded",default(UnityEngine.SceneManagement.Scene)); Check(Count(effect)==0,"Scene unload restores a live fade");
        Step(effect); Call(effect,"BeforeCamera",camera); UnityEngine.Object.DestroyImmediate(camGo); Step(effect);
        Check(Count(effect)==0 && renderer.sharedMaterial==original,"Destroying active camera restores scoped material overrides");
        other.transform.SetPositionAndRotation(new Vector3(0,2,-8),Quaternion.LookRotation(new Vector3(0,-1,8)));
        actor.GetComponent<PlayerActionsBehaviour>().camera=other; Step(effect);
        Check(Count(effect)==1,"Replacement camera resumes fading after destruction");
        Step(effect); UnityEngine.Object.DestroyImmediate(wall); Step(effect); Check(Count(effect)==0,"Destroyed renderer releases material cache");
        actor.GetComponent<PlayerActionsBehaviour>().camera=other; Step(effect); Check((Camera)Get(effect,"targetCamera")==other,"Replacement uses explicit player camera reference");
        var client=PhotonNetwork.NetworkingClient;
        var previousState=client.State;
        typeof(Photon.Realtime.LoadBalancingClient).GetProperty("State").SetValue(client,Photon.Realtime.ClientState.Joined);
        var owned=actor.GetComponent<PhotonView>();
        typeof(PhotonView).GetProperty("IsMine").SetValue(owned,false);
        Check(PhotonNetwork.InRoom && !effect.HasLocalOwnership,"Remote player rejected even in a room");
        typeof(PhotonView).GetProperty("IsMine").SetValue(owned,true);
        Check(!effect.HasLocalOwnership,"Controller of an ownerless view is not treated as the local character");
        typeof(PhotonView).GetProperty("Owner").SetValue(owned,PhotonNetwork.LocalPlayer);
        Check(effect.HasLocalOwnership,"Locally controlled player accepted without a MasterClient requirement");
        typeof(Photon.Realtime.LoadBalancingClient).GetProperty("State").SetValue(client,previousState);
        Check(!typeof(LocalCameraOcclusion).GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).Any(m=>m.GetCustomAttributes(typeof(PunRPC),true).Length>0) && !typeof(IPunObservable).IsAssignableFrom(typeof(LocalCameraOcclusion)),"Component has no RPCs or observed synchronization");
        Call(effect,"SceneUnloaded",default(UnityEngine.SceneManagement.Scene)); Check(Count(effect)==0,"Scene unload clears presentation state");
        Set(effect,"ownerView",null); Check(!effect.HasLocalOwnership,"Missing ownership reference never selects first player");
        Call(effect,"OnDisable"); UnityEngine.Object.DestroyImmediate(actor); UnityEngine.Object.DestroyImmediate(camGo); UnityEngine.Object.DestroyImmediate(otherGo); UnityEngine.Object.DestroyImmediate(second);
        UnityEngine.Object.DestroyImmediate(texture);
    }
    static Color32[] RenderPixels(Camera camera)
    {
        var rt=new RenderTexture(128,128,24); var previousTarget=camera.targetTexture; var previous=RenderTexture.active;
        camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt;
        var image=new Texture2D(128,128,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,128,128),0,0); image.Apply();
        Color32[] pixels=image.GetPixels32(); RenderTexture.active=previous; camera.targetTexture=previousTarget;
        UnityEngine.Object.DestroyImmediate(image); rt.Release(); UnityEngine.Object.DestroyImmediate(rt); return pixels;
    }
    static void Capture(Camera camera,string name)
    {
        var rt=new RenderTexture(960,640,24); camera.targetTexture=rt; camera.Render();
        var previous=RenderTexture.active; RenderTexture.active=rt;
        var image=new Texture2D(960,640,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,960,640),0,0); image.Apply();
        File.WriteAllBytes(Path.Combine(Output,name+".png"),image.EncodeToPNG());
        RenderTexture.active=previous; camera.targetTexture=null; UnityEngine.Object.DestroyImmediate(image); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
    }
    static void RenderOrgate()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab");
        Check(prefab.GetComponent<LocalCameraOcclusion>()!=null,"Naika prefab contains configured component");
        var actor=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
        var player=actor.GetComponent<PlayerActionsBehaviour>(); var camera=player.camera;
        var effect=actor.GetComponent<LocalCameraOcclusion>();
        Check(Get(effect,"ownerView")==actor.GetComponent<PhotonView>() && Get(effect,"actionSprite")!=null && Get(effect,"dungeonFadeShader")!=null && Get(effect,"silhouetteShader")!=null,"Prefab references are assigned and local");
        var wall=UnityEngine.Object.FindObjectsOfType<MeshRenderer>().First(r=>r.name.StartsWith("wall_A") && r.gameObject.layer==14 && r.GetComponent<MeshCollider>()!=null && r.bounds.size.z<r.bounds.size.x);
        // Keep Naika's actual front-facing camera direction, not a side-on view
        // of the 2D sprite. Only place the player behind a real foreground wall.
        actor.transform.position=wall.bounds.center+Vector3.forward*1.2f; actor.transform.position=new Vector3(actor.transform.position.x,wall.bounds.min.y+.6f,actor.transform.position.z);
        camera.transform.LookAt(actor.GetComponent<SpriteRenderer>().bounds.center);
        Call(effect,"Awake"); Call(effect,"OnDisable"); Call(effect,"OnEnable"); Physics.SyncTransforms();
        Capture(camera,"Orgate-Opaque"); Step(effect);
        Debug.Log("ORGATE_RENDER selected="+wall.name+" size="+wall.bounds.size+" fades="+Count(effect)+" silhouette="+Get(effect,"needsSilhouette"));
        Check(Count(effect)>0,"Actual Orgate wall sections detected");
        Capture(camera,"Orgate-Faded");
        Set(effect,"maximumSectionSpan",.1f); Call(effect,"Cleanup"); Step(effect);
        Capture(camera,"Orgate-Silhouette");
        Check((bool)Get(effect,"needsSilhouette"),"Actual Orgate geometry supports fallback");
        Call(effect,"OnDisable"); Capture(camera,"Orgate-Restored");
        Check(!ShaderUtil.ShaderHasError(FadeShader) && !ShaderUtil.ShaderHasError(SilhouetteShader),"No shader errors after real scene rendering");
        Debug.Log("ORGATE_EDITOR_RENDER_ONLY - no Play Mode or multiplayer simulation");
    }
}
