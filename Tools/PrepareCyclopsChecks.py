from pathlib import Path
root=Path(__file__).resolve().parents[1]
text=(root/'Tools/UnityGoblinStaffTests.cs').read_text().replace('GoblinStaff','Cyclops').replace('Goblin_Staff','Cyclops').replace('Goblin Staff','Cyclops').replace('UnothStaffPlayChecks','UnothCyclopsPlayChecks').replace('UNOTH_STAFF_PLAY_PASS','UNOTH_CYCLOPS_PLAY_PASS')
start=text.index('        var allyGo=GameObject.CreatePrimitive')
end=text.index('        var stream=new PhotonStream',start)
text=text[:start]+'''        var playerGo=new GameObject("Slam target");playerGo.transform.position=go.transform.position+Vector3.back*3;
        var player=playerGo.AddComponent<PlayerHealth>();Set(player,"maxHealth",100);Set(player,"currentHealth",100);Set(player,"damageInvulnerability",0f);
        var statuses=playerGo.AddComponent<PlayerStatusController>();
        yield return .18f;
        Check(enemy.State==EnemyAIState.Chase&&visual.Action==EnemySpriteAction.Walk,"Real target detection uses heavy Walk during slow Cyclops chase");Capture("Chase");
        playerGo.transform.position=go.transform.position+Vector3.back*1.6f;
        playerGo.AddComponent<SphereCollider>();playerGo.AddComponent<BoxCollider>();
        var outsideGo=new GameObject("Outside area");outsideGo.transform.position=go.transform.position+Vector3.right*4;
        var outside=outsideGo.AddComponent<PlayerHealth>();var outsideStatus=outsideGo.AddComponent<PlayerStatusController>();
        var immuneGo=new GameObject("Invulnerable player");immuneGo.transform.position=go.transform.position+Vector3.left*1.8f;
        var immune=immuneGo.AddComponent<PlayerHealth>();immune.MasterRespawnFull(10f);var immuneStatus=immuneGo.AddComponent<PlayerStatusController>();
        var smash=go.GetComponent<CyclopsSmash>();double until=Time.timeAsDouble+2;
        while(enemy.State!=EnemyAIState.Attack&&Time.timeAsDouble<until)yield return .005f;
        Check(enemy.State==EnemyAIState.Attack&&visual.Action==EnemySpriteAction.Attack,"Real slam range starts authored windup");
        double started=(double)Get(enemy,"presentationStateStartedAt");var initial=visual.Renderer.sprite;
        while(Time.timeAsDouble<started+.3)yield return .005f;
        Check(player.CurrentHealth==100&&!statuses.IsStunned,"Windup has no damage or stun");
        Check(visual.Renderer.sprite!=initial,"Mace windup changes actual sprite");
        while(Time.timeAsDouble<started+.655)yield return .001f;
        Check(player.CurrentHealth==98&&statuses.IsStunned,"Impact applies configured damage and stun");
        Check(visual.Renderer.sprite.name.EndsWith("_04"),"Slam impact lands on fifth drawing");
        double stunEnd=(double)Get(statuses,"stunnedUntil");
        Check(Math.Abs(stunEnd-Time.timeAsDouble-1.4)<.04,"Stun deadline is exactly impact clock plus1.4seconds (frame sampling tolerance)");
        Check(statuses.BlocksActions&&playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Stun blocks actions and displays three local stars");
        Check(outside.CurrentHealth==5&&!outsideStatus.IsStunned,"Outside radius unaffected");
        Check(immune.CurrentHealth==5&&!immuneStatus.IsStunned,"Existing player invulnerability blocks whole slam hit");
        Capture("Slam_Impact");yield return .12f;
        Check(player.CurrentHealth==98,"Two player colliders still take one damage event per slam");
''' +text[end:]
start=text.index('        yield return .3f;\n        Check(ally.CurrentHealth')
end=text.index('        go.GetComponent<NetworkHealth>().MasterTakeDamage(1);',start)
text=text[:start]+'''        while(Time.timeAsDouble<stunEnd-.05)yield return .005f;
        Check(statuses.IsStunned,"Stun remains until scheduled expiry");
        while(Time.timeAsDouble<stunEnd+.03)yield return .005f;
        Check(!statuses.IsStunned&&!statuses.BlocksActions&&!playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"At1.4s action block and dizzy stars clear together");
        Check(player.CurrentHealth==98,"Cooldown does not repeat slam");
        Set(smash,"nextAttack",0d);yield return .05f;
        Check((bool)Get(smash,"attacking"),"New slam pending before interruption");
        playerGo.transform.position=new Vector3(100,0,100);outsideGo.transform.position=new Vector3(110,0,100);immuneGo.transform.position=new Vector3(120,0,100);
''' +text[end:]
text=text.replace('Check(Get(healer,"preparedAlly")==null,"Hurt cancels pending healing release");','Check(!(bool)Get(smash,"attacking"),"Hurt cancels pending slam impact");')
text=text.replace('Check(ally.CurrentHealth==6,"Death and interrupted windup never heal later");','''Check(player.CurrentHealth==98,"Death and interrupted windup never apply a delayed slam");
        statuses.MasterApply(PlayerStatusType.Stun,1.4f);Check(playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Manual status setup shows stars for death cleanup test");
        player.MasterTakeDamage(999);Check(!statuses.IsStunned&&!playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Death immediately removes stun and stars");
        player.MasterRespawnFull(0);Check(!statuses.BlocksActions&&!playerGo.GetComponent<DizzyStarsPresentation>().IsVisible,"Respawn has no stale stun or stars");''')
(root/'Tools/UnityCyclopsTests.cs').write_text(text)
runner=(root/'Tools/RunGoblinStaffChecks.ps1').read_text().replace('GoblinStaff','Cyclops').replace('Goblin_Staff','Cyclops').replace('Goblin Staff','Cyclops').replace('UNOTH_STAFF_PLAY_PASS','UNOTH_CYCLOPS_PLAY_PASS')
runner=runner.replace("'Assets/Scripts/DemoGameplay/Player/LocalCameraOcclusion.cs'","'Assets/Scripts/DemoGameplay/Player/LocalCameraOcclusion.cs','Assets/Scripts/DemoGameplay/Player/DizzyStarsPresentation.cs'")
(root/'Tools/RunCyclopsChecks.ps1').write_text(runner)
