using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Collections;
using Behaviors;
using Photon.Pun;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Radar;
using UnityEngine.UI;

[InitializeOnLoad]
public static class UnityOrgateMapTests
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static IEnumerator routine;static double resume,deadline;static int passed;
    static readonly System.Collections.Generic.List<string> uiErrors=new System.Collections.Generic.List<string>();
    static void Set(object o,string key,object value)=>o.GetType().GetField(key,Flags).SetValue(o,value);
    static object Get(object o,string key)=>o.GetType().GetField(key,Flags).GetValue(o);
    static void Check(bool value,string message){if(!value)throw new Exception(message);passed++;Debug.Log("PASS: "+message);}
    static UnityOrgateMapTests(){EditorApplication.update+=Tick;}
    static void Tick(){
        if(!SessionState.GetBool("OrgateMap",false)||!EditorApplication.isPlaying)return;
        try{
            if(routine==null){routine=Checks();deadline=EditorApplication.timeSinceStartup+240;}
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Map tests timed out");
            if(Time.timeAsDouble<resume){EditorApplication.QueuePlayerLoopUpdate();return;}
            if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float delay?delay:0);return;}
            SessionState.SetBool("OrgateMap",false);Debug.Log("COMBAT_ORGATE_MAP_PASS "+passed);EditorApplication.Exit(0);
        }catch(Exception e){SessionState.SetBool("OrgateMap",false);Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Run(){
        try{
            typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
            foreach(var script in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
                if(!(script is Unoth.DemoGameplay.Interactables.ChestInteractable))script.enabled=false;
            foreach(var pickup in UnityEngine.Object.FindObjectsOfType<ToolPickup>()){
                pickup.enabled=true;Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);
            }
            var actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab"));
            actor.name="MapAcceptanceNaika";actor.transform.SetPositionAndRotation(new Vector3(-14,0,7),Quaternion.Euler(60,0,0));
            Directory.CreateDirectory("Assets/Resources");
            if(Resources.Load<ServerSettings>("PhotonServerSettings")==null)AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ServerSettings>(),"Assets/Resources/PhotonServerSettings.asset");
            // This is the existing disposable scene copy; keep its Orgate identity.
            EditorSceneManager.SaveScene(scene);
            SessionState.SetBool("OrgateMap",true);EditorApplication.EnterPlaymode();
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Capture(Camera cam,string name,int width=1920,int height=1080){
        var previous=cam.targetTexture;var active=RenderTexture.active;
        var rt=new RenderTexture(width,height,24);cam.targetTexture=rt;cam.aspect=(float)width/height;
        Screen.SetResolution(width,height,false);Canvas.ForceUpdateCanvases();cam.Render();RenderTexture.active=rt;
        var owner=cam.GetComponentInParent<PlayerMapDisplay>();
        if(owner!=null&&owner.IsExpanded){
            var panel=(RectTransform)Get(owner,"expandedPanel");var corners=new Vector3[4];panel.GetWorldCorners(corners);
            float w=Vector2.Distance(RectTransformUtility.WorldToScreenPoint(cam,corners[1]),RectTransformUtility.WorldToScreenPoint(cam,corners[2]));
            float h=Vector2.Distance(RectTransformUtility.WorldToScreenPoint(cam,corners[0]),RectTransformUtility.WorldToScreenPoint(cam,corners[1]));
            Debug.Log("MAP_CAPTURE_DIMENSIONS "+name+" "+w.ToString("F2")+"x"+h.ToString("F2")+" on "+width+"x"+height);
            Check(Mathf.Abs(w/width-.76f)<.01f&&Mathf.Abs(h/height-.76f)<.01f,"Rendered overlay dimensions: "+name);
        }
        var tex=new Texture2D(width,height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,width,height),0,0);tex.Apply();
        string path=Path.GetFullPath("../../MapEvidence");Directory.CreateDirectory(path);File.WriteAllBytes(Path.Combine(path,name+".png"),tex.EncodeToPNG());
        UnityEngine.Object.Destroy(tex);cam.targetTexture=previous;RenderTexture.active=active;UnityEngine.Object.Destroy(rt);
    }
    static IEnumerator Checks(){
        Application.logMessageReceived+=(message,stack,type)=>{if(type==LogType.Exception || ((type==LogType.Error || type==LogType.Assert) && (message.Contains("Canvas")||stack.Contains("UnityEngine.UI"))))uiErrors.Add(message);};
        Application.runInBackground=true;Time.captureFramerate=60;
        var actor=GameObject.Find("MapAcceptanceNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        var map=actor.GetComponent<PlayerMapDisplay>();var input=actor.GetComponent<GameplayInputRouter>();
        var cam=move.camera;cam.targetTexture=new RenderTexture(1920,1080,24);cam.aspect=16f/9;
        actor.GetComponent<PlayerInteractor>().enabled=false;
        int canvases=actor.GetComponentsInChildren<Canvas>(true).Length;
        yield return .1f;
        Check(map.DungeonDefinition!=null&&map.DungeonDefinition.rooms.Length==13,"Real Naika references authored Orgate definition");
        Check(map.DungeonDefinition.rooms.Select(r=>r.id).Distinct().Count()==13&&map.DungeonDefinition.rooms.Count(r=>r.secret)==1,"13 stable zones, exactly one southern secret");
        Check(map.DungeonDefinition.connections.Length==14&&map.DungeonDefinition.connections.All(c=>map.DungeonDefinition.FindRoom(c.from)!=null&&map.DungeonDefinition.FindRoom(c.to)!=null),"All 14 authored connections reference valid rooms");
        Check(!map.HasMapAccess&&!map.ToggleExpandedMap(),"No physical Map means no small or expanded map");Capture(cam,"F-No-Map");
        var item=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Radar);
        item.transform.position=actor.transform.position+Vector3.right*.5f;Physics.SyncTransforms();
        Check(item.MasterTryAssignToHolder(holder),"Actual Orgate Map pickup assigned through inventory authority");yield return .2f;
        Check(map.HasMapAccess&&!map.IsExpanded,"Pickup grants small map only");
        Check(map.IsRoomDiscovered("entry"),"Carrier's actual room discovered on physical item");
        Check(!map.CanShowRoom(map.DungeonDefinition.FindRoom("secret_south")),"Southern secret absent before discovery");
        var hiddenBounds=map.MapWorldBounds(true);Check(hiddenBounds.yMin>-25,"Hidden secret does not affect map framing");Capture(cam,"A-Small-Map");
        Check(map.ToggleExpandedMap(),"Expand owned map");yield return .15f;Capture(cam,"B-Expanded-Map");Capture(cam,"D-Secret-Hidden");
        var panel=(RectTransform)Get(map,"expandedPanel");var canvas=panel.GetComponentInParent<Canvas>();
        var corners=new Vector3[4];panel.GetWorldCorners(corners);
        float panelPixels=Vector2.Distance(RectTransformUtility.WorldToScreenPoint(cam,corners[1]),RectTransformUtility.WorldToScreenPoint(cam,corners[2]));
        float panelHeight=Vector2.Distance(RectTransformUtility.WorldToScreenPoint(cam,corners[0]),RectTransformUtility.WorldToScreenPoint(cam,corners[1]));
        Check(Mathf.Abs(panelHeight/cam.pixelHeight-.76f)<.01f,"Overlay height is 76 percent");
        Debug.Log("MAP_DIMENSIONS width="+panelPixels+" camera="+cam.pixelWidth+" panel="+panel.rect+" scale="+panel.localScale.ToString("F6")+" canvas="+((RectTransform)canvas.transform).rect+" cameraMatch="+(canvas.worldCamera==cam));
        foreach(var graphic in actor.GetComponentsInChildren<Graphic>(true))Check(graphic.GetComponents<CanvasRenderer>().Length==1,"Exactly one CanvasRenderer: "+graphic.name);
        Check(panel.IsChildOf(canvas.transform)&&Mathf.Abs(panelPixels/cam.pixelWidth-.76f)<.01f,"Overlay occupies 76 percent of existing canvas projection");
        Check(actor.GetComponentsInChildren<Canvas>(true).Length==canvases,"No extra Canvas created");
        Check(Time.timeScale==1&&move.IsMovementLocked,"Map focuses local movement without pausing time");
        foreach(GameplayAction action in new[]{GameplayAction.Sword,GameplayAction.Jump,GameplayAction.Lamp,GameplayAction.Glove,GameplayAction.Bow,GameplayAction.DropSelected,GameplayAction.Interact,GameplayAction.PreviousSlot})
            Check(!input.IsActionAvailable(action),"Map blocks gameplay action "+action);
        Check(!input.ReadBowHeld()&&input.ReadSlotCycleDirection(true)==0&&!input.WasNumberSlotPressed(0),"Map blocks held fire and inventory controls");
        Check(input.IsActionAvailable(GameplayAction.Radar),"Map close remains available");
        foreach(var family in new[]{InputDeviceFamily.KeyboardMouse,InputDeviceFamily.Xbox,InputDeviceFamily.PlayStation}){
            typeof(GameplayInputRouter).GetMethod("SetDevice",Flags).Invoke(input,new object[]{family});
            string expected=family==InputDeviceFamily.KeyboardMouse?"T":family==InputDeviceFamily.Xbox?"View":"Share";
            Check(string.Equals(input.GetPrompt(GameplayAction.Radar),expected,StringComparison.OrdinalIgnoreCase),"Map binding label "+family+" = "+expected);
        }
        typeof(GameplayInputRouter).GetMethod("SetDevice",Flags).Invoke(input,new object[]{InputDeviceFamily.KeyboardMouse});
        move.SetMovementLock(PlayerMovementLockReason.Stunned,true);map.CloseExpandedMap();
        Check(move.IsMovementLocked,"Closing preserves independent stun lock");move.SetMovementLock(PlayerMovementLockReason.Stunned,false);
        Check(!move.IsMovementLocked,"Map lock removed without stale movement lock");
        // Physical transfer and repeated pickup use existing authority methods, never fabricated slots.
        for(int i=0;i<20;i++){
            Check(map.ToggleExpandedMap(),"Reopen cycle "+i);
            Set(item,"nextLocalRequestTime",float.PositiveInfinity);
            holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Radar));
            Check(holder.TryDropSelectedItem(),"Authority drop cycle "+i);
            Check(!map.HasMapAccess&&!map.IsExpanded&&!move.IsMovementLocked,"Loss clears UI/focus cycle "+i);
            Set(item,"blockedUntilNetworkTime",0f);item.transform.position=actor.transform.position+Vector3.right*.5f;Physics.SyncTransforms();
            Check(item.MasterTryAssignToHolder(holder),"Re-pick physical map cycle "+i);
            Check(map.IsRoomDiscovered("entry"),"Discovery survives cycle "+i);
        }
        actor.transform.position=new Vector3(80,0,27);move.Body.position=actor.transform.position;yield return .2f;
        Check(map.CurrentMapRoomId=="northeast"&&map.IsRoomDiscovered("northeast"),"Distant room uses actual world coordinates");
        Check(map.ToggleExpandedMap(),"Open in distant room");yield return .2f;
        var distantMarkers=(System.Collections.IDictionary)Get(map,"markers");
        var localMarker=distantMarkers.Values.Cast<object>().First(m=>(Transform)m.GetType().GetField("Target").GetValue(m)==actor.transform);
        var markerRect=(RectTransform)localMarker.GetType().GetField("Rect").GetValue(localMarker);
        var mapGraphic=(DungeonMapGraphic)Get(map,"expandedGraphic");
        Check(Vector2.Distance(markerRect.anchoredPosition,mapGraphic.Project(new Vector2(80,27)))<1,"Distant local arrow matches room world coordinates");
        Capture(cam,"C-Distant-Room");Capture(cam,"C-Distant-1280",1280,720);map.CloseExpandedMap();
        actor.transform.position=new Vector3(10,0,-24);move.Body.position=actor.transform.position;yield return .15f;
        Check(!map.IsRoomDiscovered("secret_south"),"Walking secret approach does not discover treasury early");
        actor.transform.position=new Vector3(10,0,-33);move.Body.position=actor.transform.position;yield return 1.1f;
        Check(map.IsRoomDiscovered("secret_south")&&map.CanShowRoom(map.DungeonDefinition.FindRoom("secret_south")),"Entering southern treasury legitimately discovers it");
        Check(map.MapWorldBounds(true).yMin<-39,"Discovered secret included in framing");
        actor.transform.position=new Vector3(7,0,-34);move.Body.position=actor.transform.position;
        Check(map.ToggleExpandedMap(),"Open discovered secret");yield return .15f;Capture(cam,"E-Secret-Discovered");
        // Test eligibility against real chest state and hidden-corridor teammate positions.
        var chest=UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Interactables.ChestInteractable>().First(c=>c.transform.position.z<-30);
        var markers=(System.Collections.IDictionary)Get(map,"markers");
        Check(markers.Values.Cast<object>().Any(m=>(Transform)m.GetType().GetField("Target").GetValue(m)==chest.transform),"Discovered nearby secret chest receives marker");
        map.CloseExpandedMap();
        var other=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Naika"),new Vector3(10,0,-32.5f),actor.transform.rotation);other.name="MapTransferNaika";
        other.GetComponent<PlayerActionsBehaviour>().enabled=false;other.GetComponent<Rigidbody>().isKinematic=true;
        var otherHolder=other.GetComponent<PlayerToolHolder>();otherHolder.enabled=false;
        // The clone carries serialized prefab defaults, not the original's private slot arrays.
        var otherMap=other.GetComponent<PlayerMapDisplay>();
        holder.TrySelectSlot(holder.FindSlotContainingTool(ToolType.Radar));Check(holder.TryDropSelectedItem(),"Transfer: original owner drops Map");
        Set(item,"blockedUntilNetworkTime",0f);item.transform.position=other.transform.position+Vector3.right*.4f;Physics.SyncTransforms();
        Check(item.MasterTryAssignToHolder(otherHolder),"Transfer: second player receives SAME physical Map");yield return .15f;
        Check(!map.HasMapAccess&&otherMap.HasMapAccess,"Exclusive transfer access");
        Check(otherMap.IsRoomDiscovered("entry")&&otherMap.IsRoomDiscovered("secret_south"),"Transfer retains original discovery set");
        Check(otherMap.ToggleExpandedMap(),"New carrier can expand transferred Map");yield return .15f;Capture(other.GetComponent<PlayerActionsBehaviour>().camera,"G-Transferred-Map-Offline");
        var hp=other.GetComponent<PlayerHealth>();Set(hp,"nextAllowedDamageTime",0d);hp.MasterTakeDamage(99);yield return .1f;
        Check(!otherMap.IsExpanded&&!otherMap.HasMapAccess,"Death immediately clears map presentation");
        Check(!other.GetComponent<PlayerActionsBehaviour>().IsMovementLocked||hp.IsDead,"Death cleanup preserves death status");
        Check(uiErrors.Count==0,"Zero Play Mode exceptions / UI errors: "+string.Join(";",uiErrors));
    }
    public static void Inspect()
    {
        try{
            typeof(UnityCombatExpansionTests).GetMethod("Remap",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/Multiplayer/Orgate.unity");
            var output=new System.Text.StringBuilder();
            foreach(var root in scene.GetRootGameObjects())
                output.AppendLine("ROOT "+root.name+" "+root.transform.position+" children="+root.transform.childCount);
            foreach(var mesh in UnityEngine.Object.FindObjectsOfType<MeshRenderer>()){
                string n=mesh.name.ToLowerInvariant();
                if(n.Contains("floor_big")||n.Contains("stairs")||n.Contains("door")||n.Contains("chest"))
                    output.AppendLine("LANDMARK "+mesh.name+" center="+mesh.bounds.center.ToString("F2")+" size="+mesh.bounds.size.ToString("F2"));
            }
            foreach(var c in UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Interactables.ChestInteractable>())output.AppendLine("CHEST "+c.name+" "+c.transform.position);
            foreach(var c in UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.Tools.ToolPickup>())output.AppendLine("ITEM "+c.ToolType+" "+c.transform.position);
            File.WriteAllText("OrgateMapInspection.txt",output.ToString());
            var tiles=new System.Text.StringBuilder("name,x,z,y,width,depth\n");
            foreach(var mesh in UnityEngine.Object.FindObjectsOfType<MeshRenderer>()){
                string n=mesh.name.ToLowerInvariant();
                if(n.Contains("floor")||n.Contains("stairs")){
                    var b=mesh.bounds;
                    tiles.AppendLine(string.Join(",",mesh.name,b.center.x.ToString(System.Globalization.CultureInfo.InvariantCulture),b.center.z.ToString(System.Globalization.CultureInfo.InvariantCulture),b.max.y.ToString(System.Globalization.CultureInfo.InvariantCulture),b.size.x.ToString(System.Globalization.CultureInfo.InvariantCulture),b.size.z.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
            File.WriteAllText("OrgateMapFloors.csv",tiles.ToString());
            var upper=new System.Text.StringBuilder("name,x,z,y,width,depth\n");
            foreach(var collider in UnityEngine.Object.FindObjectsOfType<Collider>()){
                string n=collider.name.ToLowerInvariant();var b=collider.bounds;
                if(collider.isTrigger||!(n.StartsWith("wall_")||n.StartsWith("floor_")||n.StartsWith("stairs_"))||b.size.x<1.4f||b.size.z<1.4f||b.max.y<1.6f||b.max.y>4.2f)continue;
                upper.AppendLine(string.Join(",",collider.name,b.center.x,b.center.z,b.max.y,b.size.x,b.size.z));
            }
            File.WriteAllText("OrgateMapUpperSupports.csv",upper.ToString());
            var faces=new System.Text.StringBuilder("name,x1,z1,x2,z2,x3,z3,y\n");
            foreach(var collider in UnityEngine.Object.FindObjectsOfType<MeshCollider>()){
                string n=collider.name.ToLowerInvariant();
                if(collider.isTrigger||collider.sharedMesh==null||!(n.StartsWith("wall_")||n.StartsWith("floor_")||n.StartsWith("stairs_")))continue;
                var vertices=collider.sharedMesh.vertices;var indices=collider.sharedMesh.triangles;
                for(int i=0;i<indices.Length;i+=3){
                    Vector3 a=collider.transform.TransformPoint(vertices[indices[i]]),b=collider.transform.TransformPoint(vertices[indices[i+1]]),c=collider.transform.TransformPoint(vertices[indices[i+2]]);
                    var normal=Vector3.Cross(b-a,c-a).normalized;
                    if(normal.y<.95f||a.y<1.6f||a.y>4.2f)continue;
                    faces.AppendLine(string.Join(",",collider.name,a.x,a.z,b.x,b.z,c.x,c.z,(a.y+b.y+c.y)/3));
                }
            }
            File.WriteAllText("OrgateMapUpperFaces.csv",faces.ToString());
            tiles.Clear();
            foreach(var mesh in UnityEngine.Object.FindObjectsOfType<MeshRenderer>()){
                var b=mesh.bounds;
                if(mesh.name.Contains("wall_box") || (b.size.y<1.6f && b.size.x>1 && b.size.z>1 && !mesh.name.ToLowerInvariant().Contains("floor")))
                    tiles.AppendLine(mesh.name+" "+b.center.ToString("F2")+" "+b.size.ToString("F2"));
            }
            File.WriteAllText("OrgateMapPlatforms.txt",tiles.ToString());
            Debug.Log("ORGATE_MAP_INSPECT_PASS");EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}

