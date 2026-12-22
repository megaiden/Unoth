param([string]$Method='Baseline',[switch]$SkipPrepare,[string]$TestClass='UnityCombatExpansionTests')
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repo
$scratch=Join-Path $repo 'Temp/CombatExpansion'
$project=Join-Path $scratch 'Project'
$plugins=Join-Path $project 'Assets/Plugins'
New-Item -ItemType Directory -Force $plugins | Out-Null
$response=Get-ChildItem Library/Bee/artifacts -Directory | Where-Object Name -Like '*EDbg.dag' | ForEach-Object {Join-Path $_.FullName 'Assembly-CSharp.rsp'} | Where-Object {Test-Path $_} | Select-Object -First 1
$lines=@(Get-Content $response | Where-Object {$_ -notmatch '^-(out|refout):'})
foreach($source in Get-ChildItem Assets/Scripts/DemoGameplay -Recurse -Filter '*.cs') {
 $relative=$source.FullName.Substring($repo.Length+1).Replace('\','/')
 if(!(($lines -join "`n").Contains($relative))){$lines+='"'+$relative+'"'}
}
$lines+='-out:"Temp/CombatExpansion/UnothGameplay.dll"'
[IO.File]::WriteAllLines((Join-Path $scratch 'Compile.rsp'),$lines)
$unity='C:\Program Files\Unity\Hub\Editor\2021.2.0f1\Editor\Unity.exe'
$data=Join-Path (Split-Path $unity -Parent) 'Data'
& (Join-Path $data 'MonoBleedingEdge/bin/mono.exe') (Join-Path $data 'MonoBleedingEdge/lib/mono/4.5/csc.exe') ('@'+(Join-Path $scratch 'Compile.rsp'))
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
if(!$SkipPrepare){
 & 'C:\Users\Mishael\.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe' Tools/PrepareCombatExpansionProject.py
 if($LASTEXITCODE -ne 0){throw 'Preparation failed'}
}
Copy-Item (Join-Path $scratch 'UnothGameplay.dll') $plugins
foreach($name in @('PhotonUnityNetworking','PhotonRealtime','PhotonChat','Unity.TextMeshPro','UnityEngine.UI','Unity.Mathematics','Rewired_Windows_Functions')){Copy-Item ('Library/ScriptAssemblies/'+$name+'.dll') $plugins}
foreach($file in @('Assets/Photon/PhotonLibs/Photon3Unity3D.dll','Assets/Photon/PhotonLibs/WebSocket/websocket-sharp.dll','Assets/Rewired/Internal/Libraries/Runtime/Rewired_Core.dll','Assets/Rewired/Internal/Libraries/Runtime/Rewired_Windows.dll')){Copy-Item $file $plugins}
Copy-Item Tools/UnityCombatExpansionTests.cs (Join-Path $project 'Assets/Editor')
if(Test-Path Tools/UnityPlayerWeaponsTests.cs){Copy-Item Tools/UnityPlayerWeaponsTests.cs (Join-Path $project 'Assets/Editor')}
if(Test-Path Tools/UnityNaikaBowTests.cs){Copy-Item Tools/UnityNaikaBowTests.cs (Join-Path $project 'Assets/Editor')}
if(Test-Path Tools/UnityBowRegressionTests.cs){Copy-Item Tools/UnityBowRegressionTests.cs (Join-Path $project 'Assets/Editor')}
if(Test-Path Tools/UnityBowBalancePickupTests.cs){Copy-Item Tools/UnityBowBalancePickupTests.cs (Join-Path $project 'Assets/Editor')}
if(Test-Path Tools/UnityBowMicroTests.cs){Copy-Item Tools/UnityBowMicroTests.cs (Join-Path $project 'Assets/Editor')}
if(Test-Path Tools/UnityBowUserTests.cs){Copy-Item Tools/UnityBowUserTests.cs (Join-Path $project 'Assets/Editor')}
if(Test-Path (Join-Path $PSScriptRoot ($TestClass+'.cs'))){Copy-Item (Join-Path $PSScriptRoot ($TestClass+'.cs')) (Join-Path $project 'Assets/Editor')}
$log=Join-Path $scratch ($Method+'.log')
$process=Start-Process $unity -ArgumentList ('-batchmode -disable-assembly-updater -force-d3d11 -projectPath "'+$project+'" -executeMethod '+$TestClass+'.'+$Method+' -logFile "'+$log+'"') -WindowStyle Hidden -PassThru
while(!$process.WaitForExit(10000)){Write-Output 'Orgate combat checks running...'}
if($process.ExitCode -ne 0){throw ('Unity failed: '+$log)}
Select-String $log -Pattern '^COMBAT_|^PASS:|^ARROW_' | ForEach-Object {$_.Line}
