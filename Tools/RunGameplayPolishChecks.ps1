param(
    [string]$UnityEditor = 'C:\Program Files\Unity\Hub\Editor\2021.2.0f1\Editor\Unity.exe',
    [string]$Python = 'python',
    [ValidateSet('Probe', 'Integration')][string[]]$Suites = @('Probe', 'Integration')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repo
$scratch = Join-Path $repo 'Temp/GameplayPolish'
New-Item -ItemType Directory -Force $scratch | Out-Null
$editorData = Join-Path (Split-Path $UnityEditor -Parent) 'Data'
$mono = Join-Path $editorData 'MonoBleedingEdge/bin/mono.exe'
$compiler = Join-Path $editorData 'MonoBleedingEdge/lib/mono/4.5/csc.exe'

& $Python (Join-Path $PSScriptRoot 'ValidateGameplayPolish.py')
if ($LASTEXITCODE -ne 0) { throw 'Static asset checks failed.' }

# Use Unity's existing reference/define set; do not replace project settings.
$response = Get-ChildItem -LiteralPath (Join-Path $repo 'Library/Bee/artifacts') -Directory |
    Where-Object Name -Like '*EDbg.dag' |
    ForEach-Object { Join-Path $_.FullName 'Assembly-CSharp.rsp' } |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (!$response) { throw 'Open the main project in Unity once to generate its compiler response file.' }
$lines = @(Get-Content -LiteralPath $response | Where-Object { $_ -notmatch '^-(out|refout):' })
foreach ($source in @('Assets/Scripts/DemoGameplay/Player/PlayerActionPresentation.cs',
    'Assets/Scripts/DemoGameplay/World/PlanarCollisionProbe.cs')) {
    if (!(($lines -join "`n").Contains($source))) { $lines += '"' + $source + '"' }
}
$lines += '-out:"Temp/GameplayPolish/Assembly-CSharp.dll"'
$responsePath = Join-Path $scratch 'Compile.rsp'
[IO.File]::WriteAllLines($responsePath, $lines)
& $mono $compiler ('@' + $responsePath)
if ($LASTEXITCODE -ne 0) { throw 'Gameplay C# compilation failed.' }

foreach ($kind in $Suites) {
    $project = Join-Path $scratch ($kind + 'Project')
    $editor = Join-Path $project 'Assets/Editor'
    foreach ($folder in @($editor, (Join-Path $project 'Packages'), (Join-Path $project 'ProjectSettings'))) {
        New-Item -ItemType Directory -Force $folder | Out-Null
    }
    [IO.File]::WriteAllText((Join-Path $project 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: 2021.2.0f1`n")
    $modules = @('physics','physics2d','audio','animation','imgui','ui','particlesystem','jsonserialize')
    $dependencies = @{}
    foreach ($module in $modules) { $dependencies['com.unity.modules.' + $module] = '1.0.0' }
    [IO.File]::WriteAllText((Join-Path $project 'Packages/manifest.json'),
        (@{dependencies=$dependencies} | ConvertTo-Json -Compress))
    $testName = 'UnityPolish' + $kind + 'Tests'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot ($testName + '.cs')) -Destination $editor
    if ($kind -eq 'Probe') {
        Copy-Item -LiteralPath 'Assets/Scripts/DemoGameplay/World/PlanarCollisionProbe.cs' -Destination (Join-Path $project 'Assets')
    } else {
        # Actual Naika clips/textures, not empty synthetic presentation clips.
        $naikaArt = Join-Path $project 'Assets/NaikaArt'
        New-Item -ItemType Directory -Force $naikaArt | Out-Null
        Copy-Item -Path 'Assets/Addressables/CharacterAssets/NaikaElf/*' -Destination $naikaArt -Recurse -Force
        foreach ($suffix in @('', '.meta')) {
            Copy-Item -LiteralPath ('Assets/Addressables/ItemsArt/13.png' + $suffix) -Destination (Join-Path $project ('Assets/13.png' + $suffix))
        }
        # Import the actual new pickup/icon. The integration fixture remaps only
        # the copied MonoScript references to the compiled test DLL, never source.
        $items = Join-Path $project 'Assets/Resources/Prefabs/DynamicItems'
        $icons = Join-Path $project 'Assets/Resources/Inventory/Icons'
        $geometry = Join-Path $project 'Assets/OrgateGeometry'
        foreach ($folder in @($items, $icons, $geometry)) { New-Item -ItemType Directory -Force $folder | Out-Null }
        foreach ($suffix in @('', '.meta')) {
            Copy-Item -LiteralPath ('Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems/GlovePickup.prefab' + $suffix) -Destination $items
            Copy-Item -LiteralPath ('Assets/Resources/Inventory/Icons/Glove.png' + $suffix) -Destination $icons
            foreach ($name in @('arch_sewers_floor_A','arch_sewers_floor_big','arch_sewers_floorEdge_1line','arch_sewers_floorEdge_corner')) {
                Copy-Item -LiteralPath ('Assets/ZerinLabs_enviroKit_RetroBundleDungeons/Meshes/Meshes_sewers/' + $name + '.FBX' + $suffix) -Destination $geometry
            }
        }
        $plugins = Join-Path $project 'Assets/Plugins'
        New-Item -ItemType Directory -Force $plugins | Out-Null
        foreach ($name in @('PhotonUnityNetworking','PhotonRealtime','PhotonChat','Unity.TextMeshPro',
            'UnityEngine.UI','Unity.Mathematics','Rewired_Windows_Functions')) {
            Copy-Item -LiteralPath ('Library/ScriptAssemblies/' + $name + '.dll') -Destination $plugins
        }
        foreach ($file in @('Assets/Photon/PhotonLibs/Photon3Unity3D.dll',
            'Assets/Photon/PhotonLibs/WebSocket/websocket-sharp.dll',
            'Assets/Rewired/Internal/Libraries/Runtime/Rewired_Core.dll',
            'Assets/Rewired/Internal/Libraries/Runtime/Rewired_Windows.dll')) {
            Copy-Item -LiteralPath $file -Destination $plugins
        }
        & $mono $compiler ('@' + $responsePath) ('/out:' + (Join-Path $plugins 'UnothGameplay.dll'))
        if ($LASTEXITCODE -ne 0) { throw 'Integration assembly compilation failed.' }
    }
    $log = Join-Path $scratch ($kind + 'Tests.log')
    $arguments = '-batchmode -nographics -projectPath "' + $project + '" -executeMethod ' +
        $testName + '.Run -logFile "' + $log + '"'
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    while (!$process.WaitForExit(10000)) { Write-Output ($kind + ' Unity checks running...') }
    $marker = 'UNOTH_' + $kind.ToUpperInvariant() + '_TESTS_PASS'
    if (!(Test-Path -LiteralPath $log) -or !(Select-String -LiteralPath $log -Pattern $marker -Quiet)) {
        throw ($kind + ' Unity checks did not pass. Inspect ' + $log)
    }
    Select-String -LiteralPath $log -Pattern $marker | ForEach-Object { $_.Line }
}
