param([string]$UnityEditor='C:\Program Files\Unity\Hub\Editor\2021.2.0f1\Editor\Unity.exe')
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repo
$runtime=Join-Path $repo 'Temp/SpikesDemon/UnothGameplay.dll'
if(!(Select-String -LiteralPath 'Temp/SpikesDemon/Tests.log' -Pattern '^UNOTH_DEMON_PLAY_PASS \d+' -Quiet)){throw 'Finish Demon checks first'}
$running=@()
foreach($entry in @(@('GoblinSword','Goblin_Sword'),@('GoblinBow','Goblin_Bow'),@('GoblinStaff','Goblin_Staff'),@('Cyclops','Cyclops'))){
 $name=$entry[0];$prefabName=$entry[1];$project=Join-Path $repo ('Temp/'+$name+'/Project')
 Copy-Item -LiteralPath $runtime -Destination (Join-Path $project 'Assets/Plugins/UnothGameplay.dll')
 $prefab='Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/'+$prefabName+'.prefab'
 foreach($suffix in @('','.meta')){Copy-Item -LiteralPath ($prefab+$suffix) -Destination (Join-Path $project ($prefab+$suffix))}
 Copy-Item -LiteralPath ('Tools/Unity'+$name+'Tests.cs') -Destination (Join-Path $project 'Assets/Editor')
 if($name -eq 'GoblinBow'){
  $arrow='Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/Projectiles/ArrowProjectile.prefab'
  foreach($suffix in @('','.meta')){Copy-Item -LiteralPath ($arrow+$suffix) -Destination (Join-Path $project ('Assets/Resources/Prefabs/Enemies/Projectiles/ArrowProjectile.prefab'+$suffix))}
 }
 $log=Join-Path $repo ('Temp/'+$name+'/FinalRegression.log')
 $process=Start-Process -FilePath $UnityEditor -ArgumentList ('-batchmode -force-d3d11 -projectPath "'+$project+'" -executeMethod Unity'+$name+'Tests.Run -logFile "'+$log+'"') -WindowStyle Hidden -PassThru
 $running+=@{name=$name;process=$process;log=$log;project=$project}
}
foreach($job in $running){
 while(!$job.process.WaitForExit(10000)){Write-Output ($job.name+' final checks running...')}
 $marker=Select-String -LiteralPath $job.log -Pattern '^UNOTH_.*_PLAY_PASS'
 if(!$marker){throw ('Final regression failed: '+$job.log)}
 $destination=Join-Path $repo ('Tools/ArtReview/FinalAcceptance/'+$job.name)
 New-Item -ItemType Directory -Force -Path $destination | Out-Null
 foreach($file in @('AssetChecks.txt','PlayChecks.txt')){Copy-Item -LiteralPath (Join-Path $job.project $file) -Destination $destination}
 Copy-Item -LiteralPath (Join-Path $job.project 'Evidence') -Destination (Join-Path $destination 'UnityEvidence') -Recurse -Force
 $marker.Line | Set-Content -LiteralPath (Join-Path $destination 'Result.txt')
 Write-Output $marker.Line
}
