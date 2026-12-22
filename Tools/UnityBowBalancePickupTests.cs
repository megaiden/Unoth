using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using Photon.Pun;
using Behaviors;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;

public static partial class UnityPlayerWeaponsTests
{
    static IEnumerator BowBalanceChecks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var movement=actor.GetComponent<PlayerActionsBehaviour>();movement.enabled=false;movement.Body.isKinematic=true;
        var interactor=actor.GetComponent<PlayerInteractor>();interactor.enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);
        var sword=actor.GetComponent<PlayerSwordCombat>();
        var swordItem=NearPickup("Prefabs/DynamicItems/SwordPickup",holder);Check(swordItem.MasterTryAssignToHolder(holder),"Balance real Sword pickup");
        var bowItem=NearPickup("Prefabs/DynamicItems/BowPickup",holder);Check(bowItem.MasterTryAssignToHolder(holder),"Balance real Bow pickup");yield return .1f;Set(bow,"focused",true);
        var enemy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Goblin_Bow"),new Vector3(movement.BodyCollider.bounds.center.x,0,movement.BodyCollider.bounds.center.z-2.3f),Quaternion.identity);
        enemy.GetComponent<Unoth.DemoGameplay.Enemies.EnemyAIController>().enabled=false;enemy.GetComponent<Unoth.DemoGameplay.Enemies.EnemyRangedAttack>().enabled=false;enemy.GetComponent<Rigidbody>().isKinematic=true;
        var hp=enemy.GetComponent<NetworkHealth>();hp.ConfigureRuntime(100);yield return .02f;
        float before=hp.EffectiveHealth;Check(sword.TryAttack(),"Balance actual Sword attack");yield return .6f;float baseline=before-hp.EffectiveHealth;
        Check(baseline==1&&sword.StandardDamage==1,"Measured configured Sword hit is1");
        bow.SetAim(Vector3.back);
        for(int i=0;i<10;i++){
            before=hp.EffectiveHealth;Check(bow.BeginDraw()&&bow.ReleaseShot(),"Quick release "+i);yield return .4f;
            Check(Mathf.Abs(before-hp.EffectiveHealth-.1f*baseline)<.0001f,"Actual quick arrow accumulates10 percent "+i);yield return .52f;
        }
        Check(hp.CurrentHealth==98&&hp.PendingHitDamage<.0001f,"Ten quick arrows equal one integer Sword damage without rounding up");
        foreach(float duration in new[]{.675f,1.35f,2.1f}){
            before=hp.EffectiveHealth;Check(bow.BeginDraw(),"Begin measured charge "+duration);yield return duration;
            float expected=bow.DamageAtCharge(bow.Charge);Check(bow.ReleaseShot(),"Commit measured charge "+duration);
            var arrow=UnityEngine.Object.FindObjectOfType<PlayerArrowProjectile>();Check(arrow!=null&&Mathf.Abs(arrow.Damage-expected)<.0001f,"Projectile preserves fractional damage without hidden multiplier");
            yield return .4f;float applied=before-hp.EffectiveHealth;
            Check(Mathf.Abs(applied-expected)<.0001f&&applied<=baseline*.2501f,"Measured charged hit "+duration+" = "+applied);yield return .52f;
        }
        // Partial damage survives the actual Photon stream for host migration/late join.
        var stream=new PhotonStream(true,null);typeof(PhotonStream).GetMethod("SetWriteStream",Flags).Invoke(stream,new object[]{new System.Collections.Generic.List<object>(),0});hp.OnPhotonSerializeView(stream,default);
        var clone=UnityEngine.Object.Instantiate(enemy,new Vector3(12,0,12),Quaternion.identity).GetComponent<NetworkHealth>();
        clone.OnPhotonSerializeView(new PhotonStream(false,stream.ToArray()),default);
        Check(Mathf.Abs(hp.EffectiveHealth-clone.EffectiveHealth)<.0001f,"PUN snapshot preserves fractional accumulation");UnityEngine.Object.Destroy(clone.gameObject);
        float originalDamage=sword.StandardDamage;Set(bow,"swordDamageFraction",new Vector2(.1f,2));Check(bow.DamageAtCharge(1)==baseline*.25f,"Inspector overconfiguration cannot exceed25 percent cap");Set(bow,"swordDamageFraction",new Vector2(.1f,.25f));
        // Actual move steps through the same FixedUpdate used in gameplay.
        enemy.transform.position=new Vector3(12,0,12);Set(movement,"moveVector",Vector3.right);float baseSpeed=movement.moveSpeed;
        foreach(string phase in new[]{"equipped","charging","iceCharging","swordSelected","iceOnly","normal"}){
            if(phase=="charging")Check(bow.BeginDraw(),"Begin movement charge");
            if(phase=="iceCharging")actor.GetComponent<PlayerStatusController>().MasterApply(PlayerStatusType.Frozen,2.8f);
            if(phase=="swordSelected")holder.TrySelectSlot(holder.FindSlotContainingPickup(swordItem.PickupId));
            if(phase=="normal")actor.GetComponent<PlayerStatusController>().MasterClearAll();
            float multiplier=phase=="equipped"?1f:phase=="charging"?.5f:phase=="iceCharging"?.225f:phase=="normal"?1f:.45f;
            Vector3 start=movement.Body.position;Call(movement,"FixedUpdate");yield return .025f;
            float moved=Vector3.Distance(start,movement.Body.position);
            Check(Mathf.Abs(moved-baseSpeed*multiplier*Time.fixedDeltaTime)<.012f,"Physical move "+phase+" multiplier="+multiplier+" distance="+moved);
            Check(movement.moveSpeed==baseSpeed,"Base speed preserved "+phase);
        }
        Set(movement,"moveVector",Vector3.zero);holder.TrySelectSlot(holder.FindSlotContainingPickup(bowItem.PickupId));yield return .03f;
        // Fresh normalized trigger edges at100Hz cannot bypass release interval.
        int firstCount=bow.ShotsSpawned;double startSpam=Time.timeAsDouble;double lastShot=-100;int observed=firstCount;
        while(Time.timeAsDouble-startSpam<3.1){
            bow.ProcessBowButton(false);bow.ProcessBowButton(true);bow.ProcessBowButton(false);
            if(bow.ShotsSpawned!=observed){Check(Time.timeAsDouble-lastShot>=.9-.0001,"Measured release spacing >=0.90s");lastShot=Time.timeAsDouble;observed=bow.ShotsSpawned;}
            yield return .01f;
        }
        Check(bow.ShotsSpawned-firstCount<=4&&bow.ShotsSpawned-firstCount>=3,"Spam capped at four releases in3.1s");yield return .95f;
        foreach(var a in UnityEngine.Object.FindObjectsOfType<PlayerArrowProjectile>())UnityEngine.Object.Destroy(a.gameObject);
        // Drop grace and physical radius on the actual prefab.
        Set(bowItem,"nextLocalRequestTime",float.PositiveInfinity); // Explicit pickup requests below; avoid trigger auto-collection during grace waits.
        Check(holder.TryDropSelectedItem(),"Drop Bow for pickup measurements");Check(!bowItem.CanPickup(holder)&&!bowItem.MasterTryAssignToHolder(holder),"Actual drop grace rejected by both local and authority");yield return 1.05f;
        var collider=(BoxCollider)bowItem.GetComponent<Collider>();Check(collider.size==Vector3.one*.7f,"Actual Bow trigger dimensions0.7 cubed");
        Debug.Log("COMBAT_PICKUP_BOUNDS "+collider.bounds+" worldScale="+bowItem.transform.lossyScale);
        foreach(float distance in new[]{.1f,1.2f,1.5f,1.501f,3f,8f}){
            bowItem.MasterPlaceInWorld(movement.Body.position+Vector3.right*distance);Physics.SyncTransforms();bool expected=distance<=1.5f;
            Check(bowItem.CanPickup(holder)==expected,"Local physical XZ eligibility at "+distance);
            Check(bowItem.MasterTryAssignToHolder(holder)==expected,"Master physical XZ eligibility at "+distance);
            if(expected)Check(holder.TryDropSelectedItem(),"Drop between radius scenarios");
        }
        foreach(float elevation in new[]{1.251f,-1.251f,3f,-3f}){
            bowItem.MasterPlaceInWorld(movement.Body.position+Vector3.right*.7f+Vector3.up*elevation);Physics.SyncTransforms();
            Check(!bowItem.CanPickup(holder)&&!bowItem.MasterTryAssignToHolder(holder),"Separate floor rejected deltaY="+elevation);
        }
        bowItem.MasterPlaceInWorld(movement.Body.position+Vector3.right*1.2f);
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=movement.Body.position+Vector3.right*.6f;wall.transform.localScale=new Vector3(.2f,3,2);Physics.SyncTransforms();
        Check(!bowItem.CanPickup(holder)&&!bowItem.MasterTryAssignToHolder(holder),"Solid wall blocks local and Master pickup");UnityEngine.Object.Destroy(wall);yield return .03f;
        var visual=bowItem.transform.Find("Visual");visual.localScale=Vector3.one*8;bowItem.MasterPlaceInWorld(movement.Body.position+Vector3.right*1.6f);Physics.SyncTransforms();
        Check(!bowItem.CanPickup(holder)&&collider.size==Vector3.one*.7f,"Eightfold visual scale does not change interaction range");visual.localScale=Vector3.one;
        // Real cross-player transfer. A's grace cannot block B or retain A's weapon.
        bowItem.MasterPlaceInWorld(movement.Body.position+Vector3.right*.7f);Check(bowItem.MasterTryAssignToHolder(holder),"A reacquires after radius scenarios");
        var other=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Naika"),actor.transform.position+Vector3.back*.7f,Quaternion.Euler(60,0,0));other.name="PickupPlayerB";foreach(var listener in other.GetComponentsInChildren<AudioListener>(true))listener.enabled=false;
        other.GetComponent<PlayerActionsBehaviour>().enabled=false;other.GetComponent<Rigidbody>().isKinematic=true;other.GetComponent<PlayerInteractor>().enabled=false;
        var otherHolder=other.GetComponent<PlayerToolHolder>();otherHolder.enabled=false;var otherBow=other.GetComponent<PlayerBowCombat>();Set(otherBow,"input",null);yield return .05f;Set(otherBow,"focused",true);
        Check(holder.TryDropSelectedItem(),"A drops for B");Check(!holder.HasToolType(ToolType.Bow)&&!bow.BeginDraw(),"A immediately loses Bow eligibility");
        other.transform.position=bowItem.transform.position+Vector3.left*.5f;Physics.SyncTransforms();
        Check(bowItem.MasterTryAssignToHolder(otherHolder),"B can collect during A-only drop grace");yield return .03f;
        Check(otherBow.BeginDraw()&&otherBow.ReleaseShot(),"B immediately uses transferred Bow");
        var bSword=NearPickup("Prefabs/DynamicItems/SwordPickup",otherHolder);Check(bSword.MasterTryAssignToHolder(otherHolder),"B also carries Sword");
        var bLamp=NearPickup("Lamp",otherHolder);Check(bLamp.MasterTryAssignToHolder(otherHolder),"B also carries Lamp");otherHolder.TrySelectSlot(otherHolder.FindSlotContainingPickup(bowItem.PickupId));
        Check(other.GetComponent<PlayerSwordCombat>().TryAttack(),"Transferred Bow does not block B Sword");yield return .6f;
        Check(other.GetComponent<PlayerInteractor>().TryInteract(GameplayAction.Lamp),"Transferred Bow does not block B Lamp");
        otherHolder.TrySelectSlot(otherHolder.FindSlotContainingPickup(bowItem.PickupId));Check(otherHolder.TryDropSelectedItem(),"B returns Bow to world");
        other.transform.position=Vector3.one*15;bowItem.transform.position=movement.Body.position+Vector3.right*.5f;Physics.SyncTransforms();
        Check(bowItem.MasterTryAssignToHolder(holder),"A collects Bow transferred back by B");
        for(int cycle=0;cycle<20;cycle++){
            Check(holder.TryDropSelectedItem(),"Repeat physical drop "+cycle);yield return 1.05f;
            Check(bowItem.CanPickup(holder)&&bowItem.MasterTryAssignToHolder(holder),"Repeat grace expiry and collect "+cycle);
            Check(bow.BeginDraw()&&bow.ReleaseShot(),"Immediate shot on recollection "+cycle);
            yield return .95f;
        }
        foreach(string obstacle in new[]{"wall","furniture","chest","elevated","moving"}){
            Vector3 old=movement.Body.position;
            if(obstacle=="elevated"){movement.Body.position+=Vector3.up*3;yield return .03f;Physics.SyncTransforms();}
            if(obstacle=="moving"){Set(movement,"moveVector",Vector3.right);Call(movement,"FixedUpdate");yield return .025f;Set(movement,"moveVector",Vector3.zero);}
            GameObject block=null;
            if(obstacle=="chest")block=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/DynamicItems/Chest_Interactable"));
            else if(obstacle=="wall"||obstacle=="furniture"){block=GameObject.CreatePrimitive(PrimitiveType.Cube);block.transform.localScale=new Vector3(3,3,.2f);}
            Vector3 origin=movement.BodyCollider.bounds.center;
            if(block!=null){block.transform.position=origin+Vector3.back*.75f;Physics.SyncTransforms();}
            bow.SetAim(Vector3.back);Check(holder.TryDropSelectedItem(),"Drop near "+obstacle);
            Vector3 delta=bowItem.transform.position-origin;
            Check(delta.magnitude<=2.001f,"Safe drop stays local near "+obstacle);
            if(block!=null){Check(!Physics.RaycastAll(origin,delta.normalized,delta.magnitude,~0,QueryTriggerInteraction.Ignore).Any(h=>h.collider.transform.IsChildOf(block.transform)),"Drop does not pass through "+obstacle);UnityEngine.Object.Destroy(block);}
            yield return 1.05f;Check(bowItem.MasterTryAssignToHolder(holder),"Pickup works after drop near "+obstacle);
            movement.Body.position=old;yield return .03f;
        }
        UnityEngine.Object.Destroy(other);UnityEngine.Object.Destroy(enemy);
        Debug.Log("COMBAT_BALANCE_PICKUP_SCOPE actual Rigidbody, prefabs, accepted fractional damage, real lifecycle; PUN snapshot only, not live two clients");
    }
}
