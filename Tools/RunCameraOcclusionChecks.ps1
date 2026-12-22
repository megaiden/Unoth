param(
    [string]$UnityEditor = 'C:\Program Files\Unity\Hub\Editor\2021.2.0f1\Editor\Unity.exe',
    [string]$Python = 'python',
    [switch]$FinalOnly
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repo
$scratch = Join-Path $repo 'Temp/CameraOcclusion'
New-Item -ItemType Directory -Force $scratch | Out-Null
$response = Get-ChildItem -LiteralPath 'Library/Bee/artifacts' -Directory |
    Where-Object Name -Like '*EDbg.dag' |
    ForEach-Object { Join-Path $_.FullName 'Assembly-CSharp.rsp' } |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (!$response) { throw 'Unity compiler response file is required.' }
$lines = @(Get-Content -LiteralPath $response | Where-Object { $_ -notmatch '^-(out|refout):' })
foreach ($source in @('Assets/Scripts/DemoGameplay/Player/PlayerActionPresentation.cs',
    'Assets/Scripts/DemoGameplay/World/PlanarCollisionProbe.cs',
    'Assets/Scripts/DemoGameplay/Player/LocalCameraOcclusion.cs')) {
    if (!(($lines -join "`n").Contains($source))) { $lines += '"' + $source + '"' }
}
$lines += '-out:"Temp/CameraOcclusion/UnothGameplay.dll"'
$responsePath = Join-Path $scratch 'Compile.rsp'
[IO.File]::WriteAllLines($responsePath, $lines)
$editorData = Join-Path (Split-Path $UnityEditor -Parent) 'Data'
& (Join-Path $editorData 'MonoBleedingEdge/bin/mono.exe') (Join-Path $editorData 'MonoBleedingEdge/lib/mono/4.5/csc.exe') ('@' + $responsePath)
if ($LASTEXITCODE -ne 0) { throw 'Gameplay compilation failed.' }
& $Python (Join-Path $PSScriptRoot 'PrepareCameraOcclusionProject.py')
if ($LASTEXITCODE -ne 0) { throw 'Isolated project preparation failed.' }
Copy-Item -LiteralPath (Join-Path $scratch 'UnothGameplay.dll') -Destination (Join-Path $scratch 'Project/Assets/Plugins/UnothGameplay.dll')
$log = Join-Path $scratch 'Tests.log'
$method = if ($FinalOnly) { 'VerifyFinal' } else { 'Run' }
$arguments = '-batchmode -force-d3d11 -projectPath "' + (Join-Path $scratch 'Project') +
    '" -executeMethod UnityCameraOcclusionTests.' + $method + ' -logFile "' + $log + '"'
$process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
while (!$process.WaitForExit(10000)) { Write-Output 'Unity occlusion rendering checks running...' }
if (!(Select-String -LiteralPath $log -Pattern '^UNOTH_OCCLUSION_PASS' -Quiet)) { throw ('Occlusion checks failed: ' + $log) }
Select-String -LiteralPath $log -Pattern '^UNOTH_OCCLUSION_PASS|^ORGATE_' | ForEach-Object { $_.Line }
