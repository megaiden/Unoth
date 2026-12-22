from pathlib import Path
root=Path(__file__).resolve().parents[1]
text=(root/'Tools/UnityGoblinBowTests.cs').read_text().replace('GoblinBow','GoblinStaff').replace('Goblin_Bow','Goblin_Staff').replace('Goblin Bow','Goblin Staff').replace('UnothBowPlayChecks','UnothStaffPlayChecks').replace('UNOTH_BOW_PLAY_PASS','UNOTH_STAFF_PLAY_PASS')
text=text.replace('new[]{PrefabPath,"Assets/Resources/Prefabs/Enemies/Projectiles/ArrowProjectile.prefab"}','new[]{PrefabPath}')
start=text.index('        var playerGo=new GameObject')
end=text.index('        var stream=new PhotonStream',start)
text=text[:start]+'''        var allyGo=GameObject.CreatePrimitive(PrimitiveType.Capsule);allyGo.name="Wounded ally";allyGo.transform.position=go.transform.position+Vector3.back*2;
        var ally=allyGo.AddComponent<NetworkHealth>();ally.ConfigureRuntime(10);ally.MasterTakeDamage(5);
        var lesserGo=GameObject.CreatePrimitive(PrimitiveType.Capsule);lesserGo.transform.position=go.transform.position+Vector3.left*3;
        var lesser=lesserGo.AddComponent<NetworkHealth>();lesser.ConfigureRuntime(10);lesser.MasterTakeDamage(2);
        var healer=go.GetComponent<GoblinStaffHealer>();Physics.SyncTransforms();
        double until=Time.timeAsDouble+2;
        while(enemy.State!=EnemyAIState.Attack&&Time.timeAsDouble<until)yield return .005f;
        Check(enemy.State==EnemyAIState.Attack&&visual.Action==EnemySpriteAction.Attack,"Real wounded ally detection triggers healing preparation");
        double started=(double)Get(enemy,"presentationStateStartedAt");var initial=visual.Renderer.sprite;
        while(Time.timeAsDouble<started+.20)yield return .005f;
        Check(ally.CurrentHealth==5,"Preparation does not heal early");
        Check(visual.Renderer.sprite!=initial,"Healing preparation changes actual sprite");
        while(Time.timeAsDouble<started+.385)yield return .001f;
        Check(ally.CurrentHealth==6&&lesser.CurrentHealth==8,"Release heals most injured ally by configured amount once");
        Check(visual.Renderer.sprite.name.EndsWith("_04"),"Healing release matches fifth drawing");Capture("Heal_Release");
        yield return .12f;
        Check(ally.CurrentHealth==6,"Recovery does not repeat heal");
''' +text[end:]
start=text.index('        // Cooldown circling')
end=text.index('        go.GetComponent<NetworkHealth>().MasterTakeDamage(1);',start)
text=text[:start]+'''        yield return .3f;
        Check(ally.CurrentHealth==6,"Original healing cooldown is respected");
        // Target leaves range during preparation: cast completes without healing it.
        Set(healer,"nextHeal",0d);yield return .04f;
        Check(Get(healer,"preparedAlly")==ally,"Next cast locks selected ally");
        allyGo.transform.position=new Vector3(100,0,100);yield return .60f;
        Check(ally.CurrentHealth==6,"Ally leaving range cannot receive the release");
        lesserGo.transform.position=new Vector3(110,0,100);
        var playerGo=new GameObject("Chase target");playerGo.transform.position=go.transform.position+Vector3.back*3;
        var player=playerGo.AddComponent<PlayerHealth>();yield return .18f;
        Check(enemy.State==EnemyAIState.Chase&&visual.Action==EnemySpriteAction.Run,"Actual target detection uses faster Walk in chase");Capture("Chase");
        playerGo.transform.position=new Vector3(100,0,100);
        allyGo.transform.position=go.transform.position+Vector3.back*2;Physics.SyncTransforms();Set(healer,"nextHeal",0d);
        yield return .05f;
        Check(Get(healer,"preparedAlly")==ally,"Pending heal begins before interruption");
''' +text[end:]
text=text.replace('Check(!ranged.IsPreparingShot,"Hurt cancels pending release");','Check(Get(healer,"preparedAlly")==null,"Hurt cancels pending healing release");')
start=text.index('        Check(UnityEngine.Object.FindObjectsOfType<EnemyProjectile>().Length==0,"Interrupted')
end=text.index('\n    }\n    static void Capture',start)
text=text[:start]+'''        Check(ally.CurrentHealth==6,"Death and interrupted windup never heal later");''' +text[end:]
(root/'Tools/UnityGoblinStaffTests.cs').write_text(text)
runner=(root/'Tools/RunGoblinBowChecks.ps1').read_text().replace('GoblinBow','GoblinStaff').replace('Goblin_Bow','Goblin_Staff').replace('Goblin Bow','Goblin Staff').replace('UNOTH_BOW_PLAY_PASS','UNOTH_STAFF_PLAY_PASS')
start=runner.index("$arrowPrefab=");end=runner.index("Copy-Item -LiteralPath 'Tools/UnityGoblinStaffTests.cs'",start)
runner=runner[:start]+runner[end:]
(root/'Tools/RunGoblinStaffChecks.ps1').write_text(runner)
