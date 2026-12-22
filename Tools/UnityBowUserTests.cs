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

public static partial class UnityPlayerWeaponsTests
{
    static IEnumerator BowMapChecks()
    {
        Time.captureFramerate=60;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        actor.GetComponent<PlayerInteractor>().enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);Set(bow,"focused",true);
        var pickup=Pickup("Prefabs/DynamicItems/BowPickup");Check(pickup.MasterTryAssignToHolder(holder),"Map actual Bow pickup");
        var lamp=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Lamp&&!p.IsTaken);lamp.transform.position=actor.transform.position+Vector3.right*.5f;
        Check(lamp.MasterTryAssignToHolder(holder),"Map actual Lamp pickup");
        var map=actor.GetComponent<PlayerMapDisplay>();map.enabled=false;Call(map,"EnsureMarkerOverlay");
        var camera=(Camera)Get(map,"minimapCamera");camera.transform.position=actor.transform.position+Vector3.up*50;camera.transform.rotation=Quaternion.LookRotation(Vector3.down,Vector3.forward);camera.orthographicSize=200;var follower=camera.GetComponent<Minimap>();if(follower!=null)follower.enabled=false;
        var kind=typeof(PlayerMapDisplay).GetNestedType("MarkerKind",System.Reflection.BindingFlags.NonPublic);
        Call(map,"AddMarker","test-local",actor.transform,Enum.Parse(kind,"LocalPlayer"));
        var dictionary=(System.Collections.IDictionary)Get(map,"markers");var marker=dictionary["test-local"];
        var rect=(RectTransform)marker.GetType().GetField("Rect").GetValue(marker);
        var directions=new[]{Vector3.back,Vector3.forward,Vector3.left,Vector3.right};
        Action<Vector3,string> verify=(direction,label)=>{
            Call(map,"PositionMarkers");var a=camera.WorldToViewportPoint(actor.transform.position);var b=camera.WorldToViewportPoint(actor.transform.position+direction);
            float expected=Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg-90;
            Check(Mathf.Abs(Mathf.DeltaAngle(rect.localEulerAngles.z,expected))<.1f,label+" expected="+expected+" actual="+rect.localEulerAngles.z+" viewport="+a);
        };
        for(int i=0;i<4;i++){
            holder.TrySelectSlot(holder.FindSlotContainingPickup(pickup.PickupId));Set(move,"moveVector",directions[i]);bow.SetAim(-directions[i]);yield return .04f;
            verify(directions[i],"Actual minimap Rect follows Bow movement "+i);
            Set(move,"moveVector",Vector3.zero);yield return .03f;verify(directions[i],"Minimap keeps idle facing "+i);
            bow.ProcessBowButton(false);bow.ProcessBowButton(true);bow.SetAim((directions[i]+directions[(i+2)%4]*.3f).normalized);yield return .03f;
            verify(bow.Aim,"Minimap follows precise charged aim "+i);
            bow.ProcessBowButton(false);verify(bow.Aim,"Minimap follows release direction "+i);yield return .5f;
            verify(directions[i],"Minimap returns to movement after recovery "+i);
            holder.TrySelectSlot(holder.FindSlotContainingPickup(lamp.PickupId));Set(move,"moveVector",directions[(i+1)%4]);Call(move,"UpdateMovementAnimation");yield return .03f;
            verify(directions[(i+1)%4],"Immediate Lamp selection uses movement direction "+i);yield return .45f;
            bow.ProcessBowButton(false);bow.ProcessBowButton(true);bow.SetAim(directions[i]);yield return .03f;
            Check(bow.IsCharging,"Carried Bow works during Lamp-selected map test "+i);verify(directions[i],"Lamp-selected temporary Bow aim updates marker "+i);
            bow.ProcessBowButton(false);yield return .95f;
        }
        // Exercise actual owner packet data, without claiming connected-client coverage.
        holder.TrySelectSlot(holder.FindSlotContainingPickup(pickup.PickupId));Set(move,"moveVector",Vector3.left);yield return .03f;
        var stream=new Photon.Pun.PhotonStream(true,null);typeof(Photon.Pun.PhotonStream).GetMethod("SetWriteStream",Flags).Invoke(stream,new object[]{new System.Collections.Generic.List<object>(),0});bow.OnPhotonSerializeView(stream,default);
        var copy=UnityEngine.Object.Instantiate(actor);var remote=copy.GetComponent<PlayerBowCombat>();remote.enabled=false;
        remote.OnPhotonSerializeView(new Photon.Pun.PhotonStream(false,stream.ToArray()),default);
        Check(remote.Facing==2&&(bool)Get(remote,"walking"),"PUN packet roundtrip preserves moving Left");
        Check(stream.ToArray().Length==7,"Bow stream contains state,aim,clocks,phase and locomotion");
        UnityEngine.Object.Destroy(copy);
    }

    static IEnumerator BowUserChecks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        actor.GetComponent<PlayerInteractor>().enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);
        var item=NearPickup("Prefabs/DynamicItems/BowPickup",holder);Check(item.MasterTryAssignToHolder(holder),"User sequence picks up Bow");yield return .1f;Set(bow,"focused",true);
        bow.ProcessBowButton(false);bow.ProcessBowButton(true);bow.ProcessBowButton(false);Check(bow.ShotsSpawned==1,"Recognized Bow edges fire before Lamp pickup");yield return .95f;
        var lamp=NearPickup("Lamp",holder);Check(lamp.MasterTryAssignToHolder(holder),"Actual Lamp pickup after Bow");yield return .03f;
        Check(holder.HasToolType(ToolType.Bow)&&holder.SelectedTool==ToolType.Lamp,"Both carried, Lamp selected by actual pickup lifecycle");
        bow.ProcessBowButton(false);bow.ProcessBowButton(true);
        if(SessionState.GetBool("BowUserRepro",false))
        {
            Check(!bow.IsCharging,"REPRO: Bow held input rejected after Lamp pickup");
            holder.TrySelectSlot(holder.FindSlotContainingPickup(item.PickupId));Set(move,"moveVector",Vector3.right);bow.SetAim(Vector3.back);yield return .05f;
            Check(Mathf.Abs(bow.MovementMultiplier-.65f)<.001f,"REPRO: selected idle Bow slows movement to65 percent");
            Check(bow.Facing==0,"REPRO: walking right remains facing stale down aim");yield break;
        }
        Check(bow.IsCharging,"Bow input works while Lamp remains selected");
        int selected=holder.SelectedSlotIndex;bow.ProcessBowButton(false);Check(bow.ShotsSpawned==2&&holder.SelectedSlotIndex==selected,"Release fires exactly once without selecting Bow");yield return .5f;
        var pose=actor.GetComponent<PlayerActionPresentation>();Check(!pose.OwnsVisual,"Temporary Bow presentation returns to selected Lamp");
        var interactor=actor.GetComponent<PlayerInteractor>();Check(interactor.TryInteract(GameplayAction.Lamp),"R works after temporary Bow action");yield return .5f;
        var bag=NearPickup("Prefabs/DynamicItems/BackpackPickup",holder);Check(bag.MasterTryAssignToHolder(holder),"Backpack provides slots for full tools matrix");
        var swordItem=NearPickup("Prefabs/DynamicItems/SwordPickup",holder);Check(swordItem.MasterTryAssignToHolder(holder),"Sword joins owned Bow and Lamp");
        var glove=NearPickup("Prefabs/DynamicItems/GlovePickup",holder);Check(glove.MasterTryAssignToHolder(holder),"Glove joins inventory");
        var sword=actor.GetComponent<PlayerSwordCombat>();var cube=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Prefabs/DynamicItems/PushableCube"),Vector3.right*12,Quaternion.identity).GetComponent<Unoth.DemoGameplay.Interactables.PushableObject>();
        for(int cycle=0;cycle<20;cycle++){
            int slot=holder.SelectedSlotIndex;int shots=bow.ShotsSpawned;
            bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(bow.IsCharging,"Matrix draw while Glove selected "+cycle);bow.ProcessBowButton(false);
            Check(bow.ShotsSpawned==shots+1&&holder.SelectedSlotIndex==slot,"Matrix single release preserves slot "+cycle);
            Check(sword.TryAttack(),"Matrix F works "+cycle);yield return .6f;
            Check(interactor.TryInteract(GameplayAction.Lamp),"Matrix R works "+cycle);yield return .4f;
            var position=move.BodyCollider.bounds.center+Vector3.back*1.9f;position.y=0;cube.GetComponent<Rigidbody>().position=position;Set(move,"moveVector",Vector3.back);Physics.SyncTransforms();
            interactor.UpdateGloveHold(true);Check(move.IsGripping,"Matrix E grip "+cycle);
            bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(!bow.IsCharging,"Actual grip excludes incompatible Bow "+cycle);
            interactor.UpdateGloveHold(false);Check(!move.IsGripping,"Matrix release E "+cycle);cube.GetComponent<Rigidbody>().position=Vector3.right*12;yield return .15f;
        }
        UnityEngine.Object.Destroy(cube);Set(move,"moveVector",Vector3.right);
        holder.TrySelectSlot(holder.FindSlotContainingPickup(item.PickupId));yield return .03f;
        float baseSpeed=move.moveSpeed;
        foreach(string phase in new[]{"selected","aim","heldMax","released","ice","iceAim","iceEnds","cancel"}){
            if(phase=="aim"||phase=="iceAim"){bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(bow.IsCharging,"Enter aiming for "+phase);}
            if(phase=="heldMax")yield return 1.4f;
            if(phase=="released")bow.ProcessBowButton(false);
            if(phase=="ice"){actor.GetComponent<PlayerStatusController>().MasterApply(PlayerStatusType.Frozen,5);yield return .95f;}
            if(phase=="iceEnds")actor.GetComponent<PlayerStatusController>().MasterClearAll();
            if(phase=="cancel")Call(bow,"OnApplicationFocus",false);
            float expected=phase=="aim"||phase=="heldMax"||phase=="iceEnds"?.5f:phase=="iceAim"?.225f:phase=="ice"?.45f:1;
            Vector3 start=move.Body.position;Call(move,"FixedUpdate");yield return .025f;
            Check(Mathf.Abs(Vector3.Distance(start,move.Body.position)-baseSpeed*expected*Time.fixedDeltaTime)<.005f,"Measured physical movement "+phase+" multiplier="+expected+" step="+Vector3.Distance(start,move.Body.position));
            Check(move.moveSpeed==baseSpeed,"Base speed unchanged "+phase);
        }
        Call(bow,"OnApplicationFocus",true);Set(item,"nextLocalRequestTime",float.PositiveInfinity);
        Check(holder.TryDropSelectedItem(),"Drop Bow");bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(!bow.IsCharging,"No owned Bow rejects LMB");yield return 1.05f;
        Check(item.MasterTryAssignToHolder(holder),"Recollect Bow");bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(bow.IsCharging,"Recollected Bow immediately accepts fresh input");bow.ProcessBowButton(false);yield return .95f;
        holder.TrySelectSlot(holder.FindSlotContainingPickup(lamp.PickupId));Set(lamp,"nextLocalRequestTime",float.PositiveInfinity);Check(holder.TryDropSelectedItem(),"Drop Lamp");Check(!interactor.TryInteract(GameplayAction.Lamp),"No owned Lamp rejects R");yield return 1.05f;
        Check(lamp.MasterTryAssignToHolder(holder)&&interactor.TryInteract(GameplayAction.Lamp),"Recollected Lamp immediately accepts R");yield return .4f;
        bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(bow.IsCharging,"Bow still accepts LMB after recollected Lamp R");bow.ProcessBowButton(false);

    }
    static IEnumerator BowUserVisualChecks()
    {
        Time.captureFramerate=60;Application.runInBackground=true;
        var actor=GameObject.Find("LifecycleNaika");var holder=actor.GetComponent<PlayerToolHolder>();holder.enabled=false;
        var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;move.Body.isKinematic=true;
        actor.GetComponent<PlayerInteractor>().enabled=false;
        var bow=actor.GetComponent<PlayerBowCombat>();Set(bow,"input",null);
        var pickup=Pickup("Prefabs/DynamicItems/BowPickup");Check(pickup.MasterTryAssignToHolder(holder),"Visual actual Bow pickup");yield return .1f;Set(bow,"focused",true);
        var renderer=actor.GetComponent<PlayerActionPresentation>().CharacterSprites[1];var cam=move.camera;cam.targetTexture=new RenderTexture(1920,1080,24);cam.aspect=16f/9f;
        Vector3 origin=move.Body.position;
        string[] names={"Down","Up","Left","Right"};Vector3[] directions={Vector3.back,Vector3.forward,Vector3.left,Vector3.right};
        var walkClips=(AnimationClip[])Get(bow,"walk");var idleClips=(AnimationClip[])Get(bow,"idle");
        foreach(string phase in new[]{"initial","afterLamp","afterSword","afterRepick"}){
            if(phase=="afterLamp"){
                var lamp=UnityEngine.Object.FindObjectsOfType<ToolPickup>().First(p=>p.ToolType==ToolType.Lamp&&!p.IsTaken);lamp.transform.position=actor.transform.position+Vector3.right*.5f;
                Check(lamp.MasterTryAssignToHolder(holder),"Actual Lamp pickup before repeating locomotion");
                bow.ProcessBowButton(false);bow.ProcessBowButton(true);Check(bow.IsCharging,"Lamp-selected Bow action works in Orgate");bow.ProcessBowButton(false);yield return .95f;
                holder.TrySelectSlot(holder.FindSlotContainingPickup(pickup.PickupId)); // Explicit player selection for Bow locomotion presentation.
            }
            if(phase=="afterSword"){
                var sword=Pickup("Prefabs/DynamicItems/SwordPickup");Check(sword.MasterTryAssignToHolder(holder),"Sword selection before switching back to Bow");holder.TrySelectSlot(holder.FindSlotContainingPickup(pickup.PickupId));
            }
            if(phase=="afterRepick"){
                Set(pickup,"nextLocalRequestTime",float.PositiveInfinity);Check(holder.TryDropSelectedItem(),"Visual Bow drop");yield return 1.05f;Check(pickup.MasterTryAssignToHolder(holder),"Visual Bow recollection");
            }
            for(int d=0;d<4;d++){
                move.Body.position=origin;Set(move,"moveVector",directions[d]);bow.SetAim(-directions[d]);yield return .03f;
                var frames=new System.Collections.Generic.HashSet<Sprite>();var binding=AnimationUtility.GetObjectReferenceCurveBindings(walkClips[d]).Single();var allowed=AnimationUtility.GetObjectReferenceCurve(walkClips[d],binding).Select(k=>(Sprite)k.value).ToArray();
                double end=Time.timeAsDouble+2;int tick=0;
                while(Time.timeAsDouble<end){Call(move,"FixedUpdate");yield return .02f;frames.Add(renderer.sprite);if(tick++==12)BowCapture(cam,"Walk-"+phase+"-"+names[d]);}
                Check(renderer.enabled&&frames.Count>=3&&frames.All(f=>allowed.Contains(f)),"Actual visible "+phase+" "+names[d]+" walk uses "+frames.Count+" distinct authored frames");
                Check(bow.Facing==d&&bow.MovementMultiplier==1,"Movement facing/full speed beats stale aim "+names[d]);
                Debug.Log("BOW_WALK_FRAMES "+phase+" "+names[d]+" "+string.Join(",",frames.Select(f=>f.name)));
                Set(move,"moveVector",Vector3.zero);yield return .04f;var idleBinding=AnimationUtility.GetObjectReferenceCurveBindings(idleClips[d]).Single();
                Check(AnimationUtility.GetObjectReferenceCurve(idleClips[d],idleBinding).Any(k=>(Sprite)k.value==renderer.sprite),"Stop retains matching Idle "+names[d]);
            }
        }
        move.Body.position=origin;Set(move,"moveVector",Vector3.forward+Vector3.right);yield return .03f;int diagonal=bow.Facing;
        for(int i=0;i<12;i++){Set(move,"moveVector",new Vector3(i%2==0?.99f:1.01f,0,1).normalized);yield return .02f;Check(bow.Facing==diagonal,"Diagonal hysteresis prevents flicker "+i);}
        for(int d=0;d<4;d++){
            Set(move,"moveVector",directions[(d+1)%4]);bow.SetAim(directions[d]);bow.ProcessBowButton(false);bow.ProcessBowButton(true);yield return .04f;
            Check(bow.IsCharging&&bow.Facing==d&&bow.MovementMultiplier==.5f,"Active aim overrides movement "+names[d]);BowCapture(cam,"AimVsWalk-"+names[d]);
            bow.SetAim(directions[(d+2)%4]);yield return .03f;Check(bow.Facing==(d+2)%4,"Aim can turn continuously during held draw");
            bow.ProcessBowButton(false);Check(bow.MovementMultiplier==1,"Release immediately restores full speed");yield return .5f;
            Check(bow.Facing==(d+1)%4,"Release recovery returns to movement facing");yield return .45f;
        }
    }

}
