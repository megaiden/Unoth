using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Photon.Pun;
using Behaviors;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Enemies;

public static partial class UnityPlayerWeaponsTests
{
    static PlayerArrowProjectile ImpactArrow(NetworkHealth hp,float damage,float duration,int source=1)
    {
        var arrow=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/PlayerArrow"),hp.transform.position,Quaternion.identity).GetComponent<PlayerArrowProjectile>();
        arrow.Initialize(new object[]{hp.transform.position,Vector3.forward,8f,damage,source,Time.timeAsDouble,duration,.65f});
        Call(arrow,"Impact",hp.GetComponent<Collider>());return arrow;
    }
    static IEnumerator BowMicroChecks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        actor.GetComponent<PlayerInteractor>().enabled=false;actor.GetComponent<PlayerDeathRespawn>().enabled=false;
        var player=actor.GetComponent<PlayerHealth>();player.MasterRespawnFull(999);
        foreach(var old in UnityEngine.Object.FindObjectsOfType<EnemyAIController>())foreach(var c in old.GetComponentsInChildren<Collider>())c.enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);
        var item=Pickup("Prefabs/DynamicItems/BowPickup");Check(item.MasterTryAssignToHolder(holder),"Micro test uses real Bow pickup");yield return .1f;Set(bow,"focused",true);
        var cam=move.camera;cam.targetTexture=new RenderTexture(1920,1080,24);cam.aspect=16f/9f;
        foreach(string kind in new[]{"Goblin_Sword","Spider_Brown"})
        {
            Vector3 spawn=actor.transform.position+Vector3.right*3.4f;spawn.y=0;
            var enemy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/"+kind),spawn,Quaternion.identity);
            var ai=enemy.GetComponent<EnemyAIController>();var hp=enemy.GetComponent<NetworkHealth>();var body=enemy.GetComponent<Rigidbody>();
            yield return .04f;ai.MasterForceTarget(player);
            // Only the fixture's nearby lamp is excluded; actual spider fire logic remains enabled.
            foreach(var light in UnityEngine.Object.FindObjectsOfType<Unoth.DemoGameplay.World.FireLightSource>())light.enabled=false;
            foreach(float charge in new[]{0f,.5f,1f})
            {
                body.position=spawn+Vector3.right*(charge*2f);Physics.SyncTransforms();double readyUntil=Time.timeAsDouble+1.5;while(ai.State==EnemyAIState.Attack&&Time.timeAsDouble<readyUntil)yield return .01f;ai.MasterForceTarget(player);yield return .15f;
                Check(ai.CurrentVelocity.sqrMagnitude>.01f,kind+" actually chases before arrow "+charge+" state="+ai.State);
                Call(bow,"AimAtPoint",enemy.GetComponent<Collider>().bounds.center);Check(bow.BeginDraw(),"Begin physical arrow charge "+charge);
                if(charge>0)yield return charge*1.35f;
                Call(bow,"AimAtPoint",enemy.GetComponent<Collider>().bounds.center);float damage=bow.DamageAtCharge(bow.Charge);float duration=bow.HitstunAtCharge(bow.Charge);
                float oldHp=hp.EffectiveHealth;Check(bow.ReleaseShot(),"Release physical arrow "+charge);
                double end=Time.timeAsDouble+1.2;
                while(!ai.IsBowHitstunned&&Time.timeAsDouble<end)yield return .001f;
                Check(ai.IsBowHitstunned,kind+" physical arrow reaches moving enemy");
                Check(Mathf.Abs(oldHp-hp.EffectiveHealth-damage)<.0001f,"Damage ratio preserved during micro-stun");
                Check(Math.Abs((double)Get(ai,"bowReactionUntil")-(double)Get(ai,"bowReactionStarted")-duration)<.001,"Measured hitstun duration "+duration);
                var frames=enemy.GetComponentInChildren<EnemySpriteAnimator>();
                if(frames!=null)Check(frames.Action==EnemySpriteAction.Hurt&&frames.CurrentClip!=null,"Actual authored Hurt clip selected");
                var at=body.position;BowCapture(cam,"Micro-"+kind+"-"+charge+"-Hurt");yield return .033f;
                Check(Vector3.Distance(at,body.position)<.025f&&ai.CurrentVelocity.sqrMagnitude<.001f,"Actual Rigidbody pauses during Hurt");
                yield return duration+.04f;
                Check(!ai.IsBowHitstunned&&ai.State!=EnemyAIState.Hurt&&ai.CurrentTarget==player,"AI target retained and Hurt ends on time");
                at=body.position;yield return .12f;
                Check(Vector3.Distance(at,body.position)>.01f || ai.State==EnemyAIState.Attack,"Actual Rigidbody resumes chase or reaches attack range; state="+ai.State+" distance="+Vector3.Distance(at,body.position));
                BowCapture(cam,"Micro-"+kind+"-"+charge+"-Resume");
                yield return .95f;
            }
            // Different source ids share one enemy protection window, not one per shooter.
            body.position=spawn;yield return .04f;ImpactArrow(hp,.1f,.1f,1);double protection=ai.BowProtectionUntil;
            float before=hp.EffectiveHealth;var duplicate=ImpactArrow(hp,.1f,.22f,2);Call(duplicate,"Impact",hp.GetComponent<Collider>());
            Check(ai.BowProtectionUntil==protection&&Mathf.Abs(before-hp.EffectiveHealth-.1f)<.0001f,"Two shooters/duplicate collision cannot extend stun or double damage");
            yield return .16f;Check(!ai.IsBowHitstunned,"Initial stun expires despite rapid hits");
            ImpactArrow(hp,.1f,.22f,2);Check(!ai.IsBowHitstunned&&ai.BowProtectionUntil==protection,"Protection permits damage without restarting stun");
            yield return .65f;ImpactArrow(hp,.1f,.1f);Check(ai.IsBowHitstunned,"Stagger available again after enemy protection expires");
            var packet=new PhotonStream(true,null);typeof(PhotonStream).GetMethod("SetWriteStream",Flags).Invoke(packet,new object[]{new System.Collections.Generic.List<object>(),0});ai.OnPhotonSerializeView(packet,default);
            var replica=UnityEngine.Object.Instantiate(enemy,spawn+Vector3.forward*5,Quaternion.identity);var replicaAi=replica.GetComponent<EnemyAIController>();
            replicaAi.OnPhotonSerializeView(new PhotonStream(false,packet.ToArray()),default);double saved=replicaAi.BowProtectionUntil;
            replica.GetComponent<NetworkHealth>().MasterTakeBowDamage(.1f,.22f,.65f);
            Check(saved==ai.BowProtectionUntil&&replicaAi.BowProtectionUntil==saved,"PUN snapshot retains shared protection on authority migration");UnityEngine.Object.Destroy(replica);
            enemy.SetActive(false);enemy.SetActive(true);Check(!ai.IsBowHitstunned&&ai.BowProtectionUntil==0,"Despawn/re-enable clears Bow reaction locks");ai.MasterForceTarget(player);
            if(kind=="Spider_Brown"){
                hp.MasterTakeBowDamage(hp.EffectiveHealth-.8f,.1f,.65f);yield return .15f;
                Check(ai.State==EnemyAIState.Flee,"Spider resumes existing low-health retreat after micro-stun");
            }
            hp.MasterTakeBowDamage(999,.22f,.65f);yield return .3f;Check(hp.IsDead&&ai.State==EnemyAIState.Dead&&!ai.IsBowHitstunned,"Lethal arrow remains terminal after recovery time");
            UnityEngine.Object.Destroy(enemy);yield return .03f;
        }
        var cyclops=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Cyclops"),actor.transform.position+Vector3.right*4,Quaternion.identity);
        var heavy=cyclops.GetComponent<EnemyAIController>();var heavyHp=cyclops.GetComponent<NetworkHealth>();yield return .03f;
        Check(heavy.MasterBeginAuthoredAction(Vector3.left,1),"Cyclops starts authored heavy action");double impact=(double)Get(heavy,"attackEndTime");
        float prior=heavyHp.EffectiveHealth;ImpactArrow(heavyHp,.25f,.22f);Check(heavy.State==EnemyAIState.Attack&&!heavy.IsBowHitstunned&&(double)Get(heavy,"attackEndTime")==impact&&heavyHp.EffectiveHealth<prior,"Cyclops takes damage/minor reaction without cancelling slam");
        Check(Math.Abs((double)Get(heavy,"bowReactionUntil")-(double)Get(heavy,"bowReactionStarted")-.077)<.001,"Cyclops configured35 percent stagger duration");UnityEngine.Object.Destroy(cyclops);
        var demonGo=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/BattleShip_SpikesDemon"),actor.transform.position+Vector3.right*5,Quaternion.identity);
        var demon=demonGo.GetComponent<SpikesDemonCharge>();var boss=demonGo.GetComponent<EnemyAIController>();var bossHp=demonGo.GetComponent<NetworkHealth>();yield return .03f;
        Call(demon,"SetPhase",DemonChargePhase.Charging,2f);prior=bossHp.EffectiveHealth;ImpactArrow(bossHp,.25f,.22f);
        Check(bossHp.EffectiveHealth==prior&&!boss.IsBowHitstunned&&boss.BowProtectionUntil==0&&demon.Phase==DemonChargePhase.Charging,"Protected BattleShip rejects damage and hitstun");
        Call(demon,"SetPhase",DemonChargePhase.Vulnerable,2.75f);double until=(double)Get(demon,"phaseEnds");ImpactArrow(bossHp,.25f,.22f);
        Check(bossHp.EffectiveHealth<prior&&(double)Get(demon,"phaseEnds")==until&&demon.IsVulnerable,"Vulnerable BattleShip takes damage without extending phase");yield return .3f;
        Check(demon.IsVulnerable&&!boss.IsBowHitstunned,"Boss returns to unchanged vulnerable presentation");
        UnityEngine.Object.Destroy(demonGo);
        Debug.Log("COMBAT_MICRO_SCOPE actual Orgate AI movement and projectile collisions; two source identities are local simulation, not two connected clients");
    }
}
