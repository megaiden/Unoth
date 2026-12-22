using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Behaviors;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Interactables;

public static partial class UnityPlayerWeaponsTests
{
    static ToolPickup NearPickup(string path,PlayerToolHolder holder)
    {
        var item=Pickup(path);item.transform.position=holder.transform.position+Vector3.right*.5f;Physics.SyncTransforms();return item;
    }
    static IEnumerator BowP0Checks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var movement=actor.GetComponent<PlayerActionsBehaviour>();movement.enabled=false;movement.Body.isKinematic=true;
        var interactor=actor.GetComponent<PlayerInteractor>();interactor.enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);
        var sword=actor.GetComponent<PlayerSwordCombat>();var router=actor.GetComponent<GameplayInputRouter>();var pose=actor.GetComponent<PlayerActionPresentation>();
        var swordItem=NearPickup("Prefabs/DynamicItems/SwordPickup",holder);Check(swordItem.MasterTryAssignToHolder(holder),"P0 collect actual Sword");
        var lamp=NearPickup("Lamp",holder);Check(lamp.MasterTryAssignToHolder(holder),"P0 collect actual Orgate Lamp");
        var bowItem=NearPickup("Prefabs/DynamicItems/BowPickup",holder);Check(bowItem.MasterTryAssignToHolder(holder),"P0 collect actual Bow last");yield return .1f;Set(bow,"focused",true);
        if(SessionState.GetBool("BowRangeRepro",false)){
            Check(holder.TryDropSelectedItem(),"Range repro drops actual Bow");
            bowItem.MasterPlaceInWorld(actor.transform.position+Vector3.right*8);Physics.SyncTransforms();
            Debug.Log("COMBAT_PICKUP_BASELINE rootDistance="+Vector3.Distance(actor.transform.position,bowItem.transform.position)+" collider="+bowItem.GetComponent<Collider>().bounds);
            Check(bowItem.MasterTryAssignToHolder(holder),"REPRO: authoritative pickup accepts actual Bow eight meters away");yield break;
        }
        if(SessionState.GetBool("BowRepro",false)){
            Check(!router.IsActionAvailable(GameplayAction.Sword)&&!sword.TryAttack(),"REPRO: carried Sword F blocked by Bow selection");
            Check(!interactor.TryInteract(GameplayAction.Lamp),"REPRO: carried Lamp R blocked by Bow selection");
            Check(bow.BeginDraw()&&pose.BlocksNewActions,"REPRO: Bow charge creates global action lock");
            Debug.Log("COMBAT_P0_REPRO_CONFIRMED");yield break;
        }
        Check(router.IsActionAvailable(GameplayAction.Sword)&&sword.TryAttack(),"Carried Sword F works while Bow selected");yield return .6f;
        Check(!sword.IsAttacking&&!movement.IsMovementLocked&&bow.IsEquipped,"Sword finishes and returns to selected Bow");
        Check(interactor.TryInteract(GameplayAction.Lamp),"Carried Lamp R works while Bow selected");yield return .4f;
        Check(bow.BeginDraw(),"Bow resumes after Lamp");Check(interactor.TryInteract(GameplayAction.Lamp)&&!bow.IsCharging,"R cancels held Bow without firing");yield return .4f;
        Check(bow.BeginDraw(),"Bow charges before F");int shots=bow.ShotsSpawned;Check(sword.TryAttack()&&!bow.IsCharging,"F interrupts charge");yield return .6f;Check(bow.ShotsSpawned==shots,"Interruption produces no projectile");
        var bag=NearPickup("Prefabs/DynamicItems/BackpackPickup",holder);Check(bag.MasterTryAssignToHolder(holder),"Real Backpack permits four carried tools");
        var glove=NearPickup("Prefabs/DynamicItems/GlovePickup",holder);Check(glove.MasterTryAssignToHolder(holder),"Real Glove joins Sword Lamp Bow");
        var cube=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/DynamicItems/PushableCube"),new Vector3(12,0,0),Quaternion.identity).GetComponent<PushableObject>();
        var torch=GameObject.Find("LifecycleTorchFixture").GetComponent<TorchInteractable>();
        var target=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/Enemies/Goblin_Bow"),new Vector3(10,0,10),Quaternion.identity);
        target.GetComponent<Unoth.DemoGameplay.Enemies.EnemyAIController>().enabled=false;target.GetComponent<Unoth.DemoGameplay.Enemies.EnemyRangedAttack>().enabled=false;target.GetComponent<Rigidbody>().isKinematic=true;
        var targetHP=target.GetComponent<NetworkHealth>();targetHP.ConfigureRuntime(200);
        for(int cycle=0;cycle<20;cycle++){
            holder.TrySelectSlot(holder.FindSlotContainingPickup(bowItem.PickupId));yield return .02f;
            Vector3 center=movement.BodyCollider.bounds.center;Vector3 enemyPosition=center+Vector3.back*2.3f;enemyPosition.y=0;target.transform.position=enemyPosition;Physics.SyncTransforms();
            Set(movement,"moveVector",Vector3.back);int hp=targetHP.CurrentHealth;
            Check(sword.TryAttack(),"Matrix "+cycle+" Sword F with Bow selected");yield return .6f;
            Check(targetHP.CurrentHealth==hp-1,"Matrix "+cycle+" actual Sword damage accepted");target.transform.position=new Vector3(10,0,10);
            bow.SetAim(Vector3.right);Check(bow.BeginDraw()&&bow.ReleaseShot(),"Matrix "+cycle+" Bow after Sword");
            torch.transform.position=actor.transform.position+Vector3.forward*.7f;Set(torch,"isLit",false);Physics.SyncTransforms();
            Check(interactor.TryInteract(GameplayAction.Lamp)&&torch.IsLit,"Matrix "+cycle+" carried Lamp ignites actual Orgate torch");yield return .4f;
            torch.transform.position=new Vector3(15,0,10);yield return .55f;
            Check(bow.BeginDraw(),"Matrix "+cycle+" Bow resumes after Lamp");
            holder.TrySelectSlot(holder.FindSlotContainingPickup(glove.PickupId));Check(!bow.IsCharging,"Matrix "+cycle+" selecting Glove cancels draw");
            Vector3 cubePos=movement.BodyCollider.bounds.center+Vector3.back*1.9f;cubePos.y=0;cube.GetComponent<Rigidbody>().position=cubePos;Physics.SyncTransforms();
            interactor.UpdateGloveHold(true);Check(movement.IsGripping,"Matrix "+cycle+" hold E grips actual cube");
            Vector3 before=cube.GetComponent<Rigidbody>().position;
            Vector3 step=cube.TryMoveGripped(movement,Vector3.right,Vector3.back,.02f);yield return .03f;
            Check(step.sqrMagnitude>0&&Vector3.Distance(before,cube.GetComponent<Rigidbody>().position)>.001f,"Matrix "+cycle+" grip moves cube");
            interactor.UpdateGloveHold(false);Check(!movement.IsGripping,"Matrix "+cycle+" releasing E releases immediately");cube.GetComponent<Rigidbody>().position=new Vector3(12,0,0);yield return .14f;
            Check(sword.TryAttack(),"Matrix "+cycle+" Sword after Glove");yield return .6f;
            Check(interactor.TryInteract(GameplayAction.Lamp),"Matrix "+cycle+" Lamp after Sword");yield return .4f;
            holder.TrySelectSlot(holder.FindSlotContainingPickup(bowItem.PickupId));Check(bow.BeginDraw()&&bow.ReleaseShot(),"Matrix "+cycle+" Bow remains usable");yield return .95f;
        }
        Set(bowItem,"nextLocalRequestTime",float.PositiveInfinity);
        Check(holder.TryDropSelectedItem(),"Combined sequence drops Bow after actions");yield return 1.05f;
        Check(bowItem.MasterTryAssignToHolder(holder)&&bow.BeginDraw()&&bow.ReleaseShot(),"Combined sequence reacquires Bow and immediately shoots");
        holder.TrySelectSlot(holder.FindSlotContainingPickup(lamp.PickupId));Set(lamp,"nextLocalRequestTime",float.PositiveInfinity);
        Check(holder.TryDropSelectedItem(),"Combined sequence drops Lamp");yield return 1.05f;
        Check(lamp.MasterTryAssignToHolder(holder),"Combined sequence recollects Lamp");
        torch.transform.position=actor.transform.position+Vector3.forward*.7f;Set(torch,"isLit",false);Physics.SyncTransforms();
        Check(interactor.TryInteract(GameplayAction.Lamp)&&torch.IsLit,"Immediate R after Lamp recollection actually ignites torch");yield return .4f;
        Check(sword.TryAttack(),"Combined sequence ends with usable Sword");
    }
}
