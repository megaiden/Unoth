"""Reuse the established isolated Unity harness for the actual Bow prefab."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
text=(root/'Tools/UnityGoblinSwordTests.cs').read_text()
text=text.replace('UnityGoblinSwordTests','UnityGoblinBowTests').replace('Goblin_Sword','Goblin_Bow').replace('Goblin Sword','Goblin Bow').replace('UnothGoblinPlayChecks','UnothBowPlayChecks').replace('UNOTH_GOBLIN_PLAY_PASS','UNOTH_BOW_PLAY_PASS')
text=text.replace('var original=File.ReadAllText(PrefabPath);','foreach(var asset in new[]{PrefabPath,"Assets/Resources/Prefabs/Enemies/Projectiles/ArrowProjectile.prefab"})\n            { var original=File.ReadAllText(asset);').replace('File.WriteAllText(PrefabPath,Regex.Replace','File.WriteAllText(asset,Regex.Replace').replace('value:m.Value));','value:m.Value)); }')
text=text.replace('action==EnemySpriteAction.Idle?4:action==EnemySpriteAction.Hurt?3:6','action==EnemySpriteAction.Idle||action==EnemySpriteAction.Hurt?3:action==EnemySpriteAction.Death?5:6')
text=text.replace('SessionState.SetBool(Pending,true);','passed=0;results.Clear();\n            SessionState.SetBool(Pending,true);')
text=text.replace('var pose=visual.transform;','var pose=visual.Renderer.transform;')
text=text.replace('camera.orthographic=true;','camera.tag="MainCamera";camera.orthographic=true;')
start=text.index('        yield return .18f;\n        Check(visual.Action==EnemySpriteAction.Run')
end=text.index('        var stream=new PhotonStream',start)
text=text[:start]+'''        var ranged=go.GetComponent<EnemyRangedAttack>();
        double until=Time.timeAsDouble+2;
        while(enemy.State!=EnemyAIState.Attack&&Time.timeAsDouble<until)yield return .005f;
        Check(enemy.State==EnemyAIState.Attack&&visual.Action==EnemySpriteAction.Attack,"Real detection starts authored Aim/Attack");
        double started=(double)Get(enemy,"presentationStateStartedAt");
        var initial=visual.Renderer.sprite;
        while(Time.timeAsDouble<started+.20)yield return .005f;
        Check(UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Length==0,"No arrow before release frame");
        Check(visual.Renderer.sprite!=initial,"Aim advances through distinct drawings");
        while(Time.timeAsDouble<started+.385)yield return .001f;
        var arrows=UnityEngine.Object.FindObjectsOfType<EnemyProjectile>();
        Check(arrows.Length==1,"Exactly one arrow at visual release");
        Check(visual.Renderer.sprite.name.EndsWith("_04"),"Release uses fifth drawing");
        var arrow=arrows[0];
        var arrowVisual=arrow.transform.Find("Visual");
        Check(arrowVisual.GetComponent<SpriteRenderer>().sprite==Resources.Load<Sprite>("EnemyProjectiles/ArrowProjectile"),"Correct existing arrow sprite retained");
        Check(arrowVisual.localScale==Vector3.one*.58f&&arrowVisual.GetComponent<SpriteRenderer>().sortingOrder==16,"Arrow scale and sorting retained");
        Vector3 socket=pose.TransformPoint(new Vector3(.28f,.45f,0));
        Check(Vector3.Distance(arrow.transform.position,socket)<.4f,"Arrow originates at the DOWN bow socket");
        Vector3 travel=(Vector3)Get(arrow,"direction");
        Check(Vector3.Dot(travel,(playerGo.transform.position+Vector3.up*.45f-socket).normalized)>.999f,"Arrow travels from bow toward locked target");
        Capture("Arrow_Release");
        yield return .11f;
        Check(UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Length==1,"Recovery does not duplicate projectile");
        Vector3 projected=Vector3.ProjectOnPlane(travel,camera.transform.forward).normalized;
        Check(Vector3.Dot(arrowVisual.right,projected)>.999f,"Arrow artwork follows projected flight direction");
''' +text[end:]
text=text.replace('        playerGo.transform.position=new Vector3(100,0,100);','''        // Cooldown circling is genuine Chase movement and uses accelerated Walk.
        yield return .20f;
        Check(enemy.State==EnemyAIState.Chase&&visual.Action==EnemySpriteAction.Run,"Cooldown chase uses accelerated Walk");
        Capture("Chase");
        // Start another attack, then interrupt its windup with accepted damage.
        foreach(var shot in UnityEngine.Object.FindObjectsOfType<EnemyProjectile>())UnityEngine.Object.Destroy(shot.gameObject);
        Set(ranged,"nextShot",0d);
        yield return .04f;
        Check(ranged.IsPreparingShot,"Second windup begins after cooldown reset in test");
        playerGo.transform.position=new Vector3(100,0,100);''')
text=text.replace('var hurt=visual.Renderer.sprite;yield return .12f;','var hurt=visual.Renderer.sprite;yield return .12f;\n        Check(!ranged.IsPreparingShot,"Hurt cancels pending release");')
text=text.replace('deadFrames.Count>=5','deadFrames.Count>=4').replace('at least five','at least four').replace('EndsWith("_05")','EndsWith("_04")')
text=text.replace('        Capture("Death_Final");','''        Capture("Death_Final");
        Check(UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Length==0,"Interrupted windup and death never emit a delayed arrow");
        // Real arrow prefab, high speed, very thin Default-layer wall.
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Thin wall";wall.transform.position=new Vector3(0,1,6);wall.transform.localScale=new Vector3(3,2,.02f);
        var arrowPrefab=Resources.Load<GameObject>("Prefabs/Enemies/Projectiles/ArrowProjectile");
        var fast=UnityEngine.Object.Instantiate(arrowPrefab,new Vector3(0,1,5),Quaternion.identity).GetComponent<EnemyProjectile>();
        Set(fast,"speed",100f);fast.MasterLaunch(Vector3.forward,1,default(PlayerStatusType),0);
        Physics.SyncTransforms();yield return .08f;
        Check(fast==null,"Swept arrow collides with thin wall at 100 units/sec");
        UnityEngine.Object.Destroy(wall);
        playerGo.transform.position=new Vector3(0,.55f,8);var hitbox=playerGo.AddComponent<SphereCollider>();hitbox.radius=.45f;
        var extraHitbox=playerGo.AddComponent<BoxCollider>();extraHitbox.size=Vector3.one*.7f;
        Physics.SyncTransforms();int before=player.CurrentHealth;
        var hit=UnityEngine.Object.Instantiate(arrowPrefab,new Vector3(0,1,6.5f),Quaternion.identity).GetComponent<EnemyProjectile>();
        Set(hit,"speed",100f);hit.MasterLaunch(Vector3.forward,2,default(PlayerStatusType),0);
        yield return .10f;
        Check(hit==null&&player.CurrentHealth==before-2,"Multiple target colliders still receive exactly one arrow hit");''')
(root/'Tools/UnityGoblinBowTests.cs').write_text(text)
runner=(root/'Tools/RunGoblinSwordChecks.ps1').read_text().replace('GoblinSword','GoblinBow').replace('Goblin_Sword','Goblin_Bow').replace('Goblin Sword','Goblin Bow').replace('UNOTH_GOBLIN_PLAY_PASS','UNOTH_BOW_PLAY_PASS')
insert='''
$arrowPrefab='Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/Projectiles/ArrowProjectile.prefab'
$arrowDest=Join-Path $project 'Assets/Resources/Prefabs/Enemies/Projectiles/ArrowProjectile.prefab'
New-Item -ItemType Directory -Force -Path (Split-Path $arrowDest -Parent),(Join-Path $project 'Assets/Resources/EnemyProjectiles') | Out-Null
foreach($suffix in @('','.meta')){
 Copy-Item -LiteralPath ($arrowPrefab+$suffix) -Destination ($arrowDest+$suffix)
 Copy-Item -LiteralPath ('Assets/Resources/EnemyProjectiles/ArrowProjectile.png'+$suffix) -Destination (Join-Path $project ('Assets/Resources/EnemyProjectiles/ArrowProjectile.png'+$suffix))
}
'''
runner=runner.replace("Copy-Item -LiteralPath 'Tools/UnityGoblinBowTests.cs'",insert+"Copy-Item -LiteralPath 'Tools/UnityGoblinBowTests.cs'")
(root/'Tools/RunGoblinBowChecks.ps1').write_text(runner)
