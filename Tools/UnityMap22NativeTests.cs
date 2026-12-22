using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Behaviors;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;

[InitializeOnLoad]
public static class UnityMap22NativeTests
{
    static UnityMap22NativeTests(){EditorApplication.update+=Tick;}
    public static void Run(){
        UnityOrgateMapTests.Run();SessionState.SetBool("OrgateMap",false);
        SessionState.SetBool("Map22Native",true);
        EditorApplication.delayCall+=()=>{
            var game=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"));game.Show();game.maximized=true;game.Focus();
        };
    }
    static void Tick(){
        if(!SessionState.GetBool("Map22Native",false)||!EditorApplication.isPlaying)return;
        if(UnityEngine.Object.FindObjectOfType<Map22NativeObserver>()==null)
            GameObject.Find("MapAcceptanceNaika").AddComponent<Map22NativeObserver>();
        if(File.Exists("Map22NativeStop.txt")){SessionState.SetBool("Map22Native",false);EditorApplication.Exit(0);}
    }
}
public class Map22NativeObserver:MonoBehaviour
{
    PlayerMapDisplay map;PlayerToolHolder holder;int keys,transitions,captures,lastFloor=1;bool previous;string result;
    void Start(){
        Application.runInBackground=true;Time.captureFramerate=0;
        map=GetComponent<PlayerMapDisplay>();holder=GetComponent<PlayerToolHolder>();
        transform.position=new Vector3(-11,.55f,6);GetComponent<Rigidbody>().position=transform.position;GetComponent<Rigidbody>().isKinematic=true;
        foreach(var type in new[]{ToolType.Radar,ToolType.Lamp}){
            var item=FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==type&&!p.IsTaken);
            item.transform.position=transform.position+Vector3.right*.4f;Physics.SyncTransforms();
            Debug.Log("MAP_NATIVE_PICKUP "+type+" "+item.MasterTryAssignToHolder(holder));
        }
        Debug.Log("MAP_NATIVE_READY radarComponents="+GetComponents<PlayerRadarAbility>().Length+" selected="+holder.SelectedTool+" access="+map.HasMapAccess);
        foreach(var root in gameObject.scene.GetRootGameObjects())foreach(var chest in root.GetComponentsInChildren<Unoth.DemoGameplay.Interactables.ChestInteractable>(true))
            Debug.Log("MAP_NATIVE_AUTHORED_CHEST "+chest.name+" position="+chest.transform.position+" active="+chest.isActiveAndEnabled+" open="+chest.IsOpen);
    }
    void Update(){if(Input.GetKeyDown(KeyCode.T)){keys++;Debug.Log("MAP_NATIVE_T "+keys+" selected="+holder.SelectedTool);}}
    void LateUpdate(){
        if(previous!=map.IsExpanded){previous=map.IsExpanded;transitions++;Debug.Log("MAP_NATIVE_TRANSITION "+transitions+" expanded="+previous+" selected="+holder.SelectedTool+" timeScale="+Time.timeScale+" movementLock="+GetComponent<PlayerActionsBehaviour>().IsMovementLocked);StartCoroutine(Capture());}
        if(lastFloor!=map.SelectedFloor){lastFloor=map.SelectedFloor;Debug.Log("MAP_NATIVE_FLOOR "+lastFloor);StartCoroutine(Capture());}
        result="Keys T: "+keys+" | Changes: "+transitions+" | Open: "+map.IsExpanded+" | Selected: "+holder.SelectedTool+" | Floor: "+map.SelectedFloor+" | ScanReady: "+GetComponent<PlayerRadarAbility>().IsCooldownReady;
        File.WriteAllText("Map22NativeState.txt",result);
    }
    void OnGUI(){GUI.Box(new Rect(8,8,700,35),"MAP 2.2 NATIVE INPUT | "+result);}
    System.Collections.IEnumerator Capture(){
        yield return new WaitForEndOfFrame();
        Debug.Log("MAP_NATIVE_CHESTS floor="+map.SelectedFloor+" rendered="+UnityMap22Tests.VisibleChests(map)+" visited="+string.Join(",",map.DungeonDefinition.rooms.Where(r=>map.IsRoomDiscovered(r.id)).Select(r=>r.id))+" scanReady="+GetComponent<PlayerRadarAbility>().IsCooldownReady+" player="+transform.position);
        string path=Path.GetFullPath("../../MapEvidence/Map22-Native-"+(++captures)+".png");
        ScreenCapture.CaptureScreenshot(path);Debug.Log("MAP_NATIVE_SCREENSHOT "+path);
    }
}
