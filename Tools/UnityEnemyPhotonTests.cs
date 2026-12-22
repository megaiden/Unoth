using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Photon.Pun;
using Photon.Realtime;
using Behaviors;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;

public static partial class UnityCombatPhotonTests
{
    public static void RunEnemies(){SessionState.SetBool("EnemyPhoton",true);Run();}
    static void Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
    static IEnumerator EnemyChecks()
    {
        Application.runInBackground=true;
        var config=JsonUtility.FromJson<Config>(File.ReadAllText("PhotonTestConfig.json"));
        PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime=config.appId;PhotonNetwork.PhotonServerSettings.AppSettings.FixedRegion="us";
        PhotonNetwork.GameVersion="unoth-combat-acceptance-20261112";PhotonNetwork.ConnectUsingSettings();
        while(!PhotonNetwork.IsConnectedAndReady)yield return .1f;
        PhotonNetwork.JoinOrCreateRoom(config.room+"-enemies",new RoomOptions{MaxPlayers=2,IsVisible=false},TypedLobby.Default);
        while(!PhotonNetwork.InRoom||PhotonNetwork.CurrentRoom.PlayerCount!=2)yield return .1f;
        bool master=PhotonNetwork.IsMasterClient;
        Debug.Log("PHOTON_ENEMY_ROOM room="+PhotonNetwork.CurrentRoom.Name+" actor="+PhotonNetwork.LocalPlayer.ActorNumber+" master="+PhotonNetwork.MasterClient.ActorNumber);
        var local=PhotonNetwork.Instantiate("Naika",master?Vector3.right*4:Vector3.zero,Quaternion.Euler(60,0,0));
        local.GetComponent<PlayerActionsBehaviour>().enabled=false;local.GetComponent<PlayerInteractor>().enabled=false;
        while(UnityEngine.Object.FindObjectsOfType<PlayerHealth>().Length<2)yield return .1f;
        var player=UnityEngine.Object.FindObjectsOfType<PlayerHealth>().Single(h=>h.photonView.OwnerActorNr!=PhotonNetwork.MasterClient.ActorNumber);
        var status=player.GetComponent<PlayerStatusController>();
        if(master){
            var goblin=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Goblin_Bow",new Vector3(0,0,-3),Quaternion.identity);
            yield return .2f;goblin.GetComponent<EnemyAIController>().MasterForceTarget(player);
            var ranged=goblin.GetComponent<EnemyRangedAttack>();int hp=player.CurrentHealth;
            double end=PhotonNetwork.Time+4;while(player.CurrentHealth==hp&&PhotonNetwork.Time<end){ranged.MasterTick(player);yield return .01f;}
            Check(player.CurrentHealth==hp-1,"Goblin Bow's actual network projectile applies one damage");ranged.enabled=false;Set(ranged,"nextShot",double.PositiveInfinity);Mark("goblinHit");
            while(!Stage("goblinObserved"))yield return .05f;
            var ally=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Goblin_Sword",new Vector3(2,0,-1),Quaternion.identity).GetComponent<NetworkHealth>();
            var staff=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Goblin_Staff",new Vector3(2,0,0),Quaternion.identity);
            yield return .2f;ally.MasterTakeFractionalDamage(.25f);yield return .1f;
            end=PhotonNetwork.Time+3;while(ally.EffectiveHealth<ally.MaxHealth&&PhotonNetwork.Time<end)yield return .01f;
            Check(ally.EffectiveHealth==ally.MaxHealth,"Real Staff heal completes on fractional wound");Mark("healed");
            staff.GetComponent<EnemyAIController>().MasterForceTarget(player);
            end=PhotonNetwork.Time+5;while(!status.IsFrozen&&PhotonNetwork.Time<end)yield return .01f;
            Check(status.IsFrozen,"Real Staff cast projectile applies ice over network");staff.GetComponent<GoblinStaffHealer>().enabled=false;Mark("staffIce");
            while(!Stage("staffObserved"))yield return .05f;
            status.MasterClearAll();player.MasterRespawnFull(0);yield return .1f;
            var cyclops=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/Cyclops",new Vector3(0,0,1.5f),Quaternion.identity);
            yield return .2f;cyclops.GetComponent<EnemyAIController>().MasterForceTarget(player);
            end=PhotonNetwork.Time+3;while(!status.IsStunned&&PhotonNetwork.Time<end)yield return .01f;
            Check(status.IsStunned,"Actual Cyclops slam applies authoritative stun");cyclops.GetComponent<CyclopsSmash>().enabled=false;Mark("cyclopsHit");
            while(!Stage("cyclopsObserved"))yield return .05f;
            var demon=PhotonNetwork.InstantiateRoomObject("Prefabs/Enemies/BattleShip_SpikesDemon",Vector3.right*25,Quaternion.identity).GetComponent<SpikesDemonCharge>();
            yield return .2f;Set(demon,"nextCharge",double.PositiveInfinity);var health=demon.GetComponent<NetworkHealth>();int before=health.CurrentHealth;health.MasterTakeDamage(1);
            Check(!demon.IsVulnerable&&health.CurrentHealth==before,"BattleShip protected state rejects ordinary damage");Mark("demonProtected");
            while(!Stage("protectedObserved"))yield return .05f;
            // Enter existing authored phase in the stationary fixture; physical wall impact has its separate regression.
            Call(demon,"SetPhase",DemonChargePhase.Vulnerable,2.75f);health.MasterTakeDamage(1);
            Check(demon.IsVulnerable&&health.CurrentHealth==before-1,"BattleShip vulnerability allows exactly one damage");Mark("demonVulnerable");
            while(!Stage("vulnerableObserved"))yield return .05f;
            Mark("enemyComplete");yield return .5f;
        }else{
            while(!Stage("goblinHit"))yield return .05f;yield return .2f;
            Check(player.CurrentHealth==player.MaxHealth-1,"Peer receives Goblin Bow's single damage");
            Check(enemyArrowIds.Count>0,"Peer saw actual replicated enemy projectile instance");Mark("goblinObserved");
            while(!Stage("healed"))yield return .05f;yield return .2f;
            var ally=UnityEngine.Object.FindObjectsOfType<NetworkHealth>().Single(h=>h.name.StartsWith("Goblin_Sword"));
            Check(ally.EffectiveHealth==ally.MaxHealth,"Peer receives Staff's healed authoritative health");
            while(!Stage("staffIce"))yield return .05f;yield return .15f;
            Check(status.IsFrozen&&status.MovementMultiplier==.45f,"Peer receives actual Staff ice and45 percent movement");Check(enemyIceIds.Count>0,"Peer saw replicated Staff ice projectile");
            Check(player.GetComponent<FrozenPresentation>().IsVisible,"Remote owner displays frozen presentation");
            VerifyLiveBars(local);Mark("staffObserved");
            while(!Stage("cyclopsHit"))yield return .05f;yield return .15f;
            Check(status.IsStunned&&local.GetComponent<PlayerActionsBehaviour>().IsMovementLocked,"Peer receives Cyclops stun and movement lock");Mark("cyclopsObserved");
            while(!Stage("demonProtected"))yield return .05f;yield return .2f;
            var demon=UnityEngine.Object.FindObjectOfType<SpikesDemonCharge>();var health=demon.GetComponent<NetworkHealth>();
            Check(!demon.IsVulnerable&&health.CurrentHealth==health.MaxHealth,"Peer agrees on protected BattleShip and unchanged health");Mark("protectedObserved");
            while(!Stage("demonVulnerable"))yield return .05f;yield return .25f;
            Check(demon.IsVulnerable&&health.CurrentHealth==health.MaxHealth-1,"Peer agrees on vulnerable BattleShip and accepted damage");Mark("vulnerableObserved");
            while(!Stage("enemyComplete"))yield return .1f;
        }
    }
    static void VerifyLiveBars(GameObject actor)
    {
        var hud=actor.GetComponent<EnemyHealthBarUI>();
        Check(hud.VisibleCount>0,"Connected local HUD displays enemy health bars");
        var bars=(System.Collections.IDictionary)typeof(EnemyHealthBarUI).GetField("active",F).GetValue(hud);int visible=0;
        foreach(System.Collections.DictionaryEntry entry in bars){var bar=entry.Value;var type=bar.GetType();var root=(RectTransform)type.GetField("root").GetValue(bar);if(!root.gameObject.activeSelf)continue;
            var health=(NetworkHealth)type.GetField("health").GetValue(bar);var label=(UnityEngine.UI.Text)type.GetField("label").GetValue(bar);
            Check(label.text==health.EffectiveHealth.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"/"+health.MaxHealth,"Visible network health label matches authoritative fractional value");visible++;
        }
        Check(visible>0,"At least one actual visible label verified");
    }
    static readonly System.Collections.Generic.HashSet<int> enemyArrowIds=new System.Collections.Generic.HashSet<int>();
    static readonly System.Collections.Generic.HashSet<int> enemyIceIds=new System.Collections.Generic.HashSet<int>();
}
