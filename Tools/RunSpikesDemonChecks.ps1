param([string]$UnityEditor='C:\Program Files\Unity\Hub\Editor\2021.2.0f1\Editor\Unity.exe')
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repo
$scratch=Join-Path $repo 'Temp/SpikesDemon'
$project=Join-Path $scratch 'Project'
$plugins=Join-Path $project 'Assets/Plugins'
New-Item -ItemType Directory -Force -Path $plugins,(Join-Path $project 'Assets/Editor') | Out-Null
$response=Get-ChildItem -LiteralPath 'Library/Bee/artifacts' -Directory | Where-Object Name -Like '*EDbg.dag' | ForEach-Object {Join-Path $_.FullName 'Assembly-CSharp.rsp'} | Where-Object {Test-Path -LiteralPath $_} | Select-Object -First 1
$lines=@(Get-Content -LiteralPath $response | Where-Object {$_ -notmatch '^-(out|refout):'})
foreach($source in @('Assets/Scripts/DemoGameplay/Enemies/EnemySpriteAnimator.cs','Assets/Scripts/DemoGameplay/Player/LocalCameraOcclusion.cs','Assets/Scripts/DemoGameplay/Player/DizzyStarsPresentation.cs')){
 if(!(($lines -join "`n").Contains($source))){$lines+='"'+$source+'"'}
}
$lines+='-out:"Temp/SpikesDemon/UnothGameplay.dll"'
[IO.File]::WriteAllLines((Join-Path $scratch 'Compile.rsp'),$lines)
$data=Join-Path (Split-Path $UnityEditor -Parent) 'Data'
& (Join-Path $data 'MonoBleedingEdge/bin/mono.exe') (Join-Path $data 'MonoBleedingEdge/lib/mono/4.5/csc.exe') ('@'+(Join-Path $scratch 'Compile.rsp'))
if($LASTEXITCODE -ne 0){throw 'Gameplay compilation failed'}
Copy-Item -LiteralPath (Join-Path $scratch 'UnothGameplay.dll') -Destination $plugins
foreach($name in @('PhotonUnityNetworking','PhotonRealtime','PhotonChat','Unity.TextMeshPro','UnityEngine.UI','Unity.Mathematics','Rewired_Windows_Functions')){
 Copy-Item -LiteralPath ('Library/ScriptAssemblies/'+$name+'.dll') -Destination $plugins
}
foreach($file in @('Assets/Photon/PhotonLibs/Photon3Unity3D.dll','Assets/Photon/PhotonLibs/WebSocket/websocket-sharp.dll','Assets/Rewired/Internal/Libraries/Runtime/Rewired_Core.dll','Assets/Rewired/Internal/Libraries/Runtime/Rewired_Windows.dll')){
 Copy-Item -LiteralPath $file -Destination $plugins
}
$prefab='Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/BattleShip_SpikesDemon.prefab'
New-Item -ItemType Directory -Force -Path (Split-Path (Join-Path $project $prefab) -Parent) | Out-Null
foreach($suffix in @('','.meta')){Copy-Item -LiteralPath ($prefab+$suffix) -Destination (Join-Path $project ($prefab+$suffix))}


foreach($asset in @('Assets/Audio/FX/Puzzles/Switch_Stone_Activate_01.wav','Assets/Audio/Mixers/UnothAudioMixer.mixer')){
 New-Item -ItemType Directory -Force -Path (Split-Path (Join-Path $project $asset) -Parent) | Out-Null
 foreach($suffix in @('','.meta')){Copy-Item -LiteralPath ($asset+$suffix) -Destination (Join-Path $project ($asset+$suffix))}
}
Copy-Item -LiteralPath 'Tools/UnitySpikesDemonTests.cs' -Destination (Join-Path $project 'Assets/Editor')
Copy-Item -LiteralPath 'ProjectSettings/TagManager.asset' -Destination (Join-Path $project 'ProjectSettings')
$mappings=Get-ChildItem 'Assets' -Filter '*.cs.meta' -Recurse | ForEach-Object {
 $guid=Select-String -LiteralPath $_.FullName -Pattern '^guid: (\w+)$'
 if($guid){$guid.Matches[0].Groups[1].Value+'|'+[IO.Path]::GetFileNameWithoutExtension([IO.Path]::GetFileNameWithoutExtension($_.Name))}
}
[IO.File]::WriteAllLines((Join-Path $project 'ScriptGuids.txt'),$mappings)
$log=Join-Path $scratch 'Tests.log'
$process=Start-Process -FilePath $UnityEditor -ArgumentList ('-batchmode -force-d3d11 -projectPath "'+$project+'" -executeMethod UnitySpikesDemonTests.Run -logFile "'+$log+'"') -WindowStyle Hidden -PassThru
while(!$process.WaitForExit(10000)){Write-Output 'SpikesDemon Unity Play Mode checks running...'}
if(!(Select-String -LiteralPath $log -Pattern '^UNOTH_DEMON_PLAY_PASS' -Quiet)){throw ('SpikesDemon tests failed. Inspect '+$log)}
Select-String -LiteralPath $log -Pattern '^UNOTH_DEMON_PLAY_PASS' | ForEach-Object {$_.Line}
