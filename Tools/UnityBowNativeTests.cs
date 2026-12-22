using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;

// Disposable-project acceptance observer. Never dispatches gameplay input or
// selects slots: only creates the pickup sequence and records native input results.
[InitializeOnLoad]
public static class UnityBowNativeTests
{
    static UnityBowNativeTests(){EditorApplication.update+=Tick;}
    public static void Run()
    {
        UnityPlayerWeaponsTests.BowOrgate();
        SessionState.SetBool("PlayerWeapons",false);
        SessionState.SetBool("BowNative",true);
    }
    static void Tick()
    {
        if(!SessionState.GetBool("BowNative",false)||!EditorApplication.isPlaying)return;
        if(UnityEngine.Object.FindObjectOfType<BowNativeObserver>()==null)
            GameObject.Find("LifecycleNaika").AddComponent<BowNativeObserver>();
        if(File.Exists("NativeStop.txt")){SessionState.SetBool("BowNative",false);EditorApplication.Exit(0);}
    }
}
public class BowNativeObserver : MonoBehaviour
{
    PlayerBowCombat bow; PlayerToolHolder holder; PlayerActionPresentation pose;
    ToolPickup lamp; bool lampOffered,swordOffered; int shots,lampUses,swordUses;
    bool wasLamp,wasSword; string latest="Pick up Bow, then click in the game";
    void Start()
    {
        Application.runInBackground=true;Time.captureFramerate=0;
        bow=GetComponent<PlayerBowCombat>();holder=GetComponent<PlayerToolHolder>();pose=GetComponent<PlayerActionPresentation>();
        lamp=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Lamp&&!p.IsTaken);
        UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/DynamicItems/BowPickup"),transform.position,Quaternion.identity);
        Debug.Log("NATIVE_READY actual router enabled="+GetComponent<GameplayInputRouter>().enabled);
    }
    void Update()
    {
        if(Input.GetMouseButtonDown(0)||Input.GetMouseButtonUp(0)||Input.GetKeyDown(KeyCode.F)||Input.GetKeyDown(KeyCode.R))
            Debug.Log("NATIVE_INPUT down="+Input.GetMouseButtonDown(0)+" up="+Input.GetMouseButtonUp(0)+" F="+Input.GetKeyDown(KeyCode.F)+" R="+Input.GetKeyDown(KeyCode.R)+" selected="+holder.SelectedTool+" state="+bow.State);
        if(bow.ShotsSpawned!=shots){shots=bow.ShotsSpawned;latest="Shot "+shots+" selected="+holder.SelectedTool;Debug.Log("NATIVE_SHOT "+latest);}
        if(shots>0&&!lampOffered){lampOffered=true;lamp.transform.position=transform.position;latest="Lamp offered: click again, then R";}
        if(pose.IsUsingLamp&&!wasLamp){lampUses++;Debug.Log("NATIVE_LAMP "+lampUses+" selected="+holder.SelectedTool);}
        wasLamp=pose.IsUsingLamp;
        bool attacking=GetComponent<PlayerSwordCombat>().IsAttacking;
        if(attacking&&!wasSword){swordUses++;Debug.Log("NATIVE_SWORD "+swordUses+" selected="+holder.SelectedTool);}
        wasSword=attacking;
        if(lampUses>0&&!swordOffered){swordOffered=true;UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/DynamicItems/SwordPickup"),transform.position,Quaternion.identity);}
    }
    void OnGUI()
    {
        GUI.Box(new Rect(12,12,650,100),"UNOTH native input acceptance (isolated Orgate)");
        GUI.Label(new Rect(25,38,630,25),"Selected: "+holder.SelectedTool+" | Shots: "+shots+" | Lamp R: "+lampUses+" | Sword F: "+swordUses);
        GUI.Label(new Rect(25,66,630,25),latest);
    }
}
