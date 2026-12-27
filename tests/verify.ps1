# Run in a fresh PowerShell 7 process on Windows.
param([string]$GameManaged = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dll = Join-Path $root 'bin\Release\net472\FraggnAUT.Torches.dll'
dotnet build "$root\FraggnAUT.Torches.csproj" -c Release "-p:GameManaged=$GameManaged" -warnaserror
if ($LASTEXITCODE) { throw 'Release build failed' }
dotnet run --project "$PSScriptRoot\Regression.csproj" -c Release
if ($LASTEXITCODE) { throw 'Logic tests failed' }
node "$PSScriptRoot\ui.mjs"
if ($LASTEXITCODE) { throw 'Panel tests failed' }

$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion
if ($version -ne '1.3.0' -or
    !(Select-String -Quiet -SimpleMatch -LiteralPath "$root\FraggnAUT.Torches.mjs" -Pattern "Version: $version")) {
    throw 'DLL and UI release versions must match'
}
$stream = [IO.File]::OpenRead($dll)
$pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
try {
    foreach ($entry in $pe.ReadDebugDirectory()) {
        if ($entry.Type -eq 'CodeView' -and !$pe.ReadCodeViewDebugDirectoryData($entry).Path.StartsWith('/_/Torches/')) {
            throw 'Debug path was not mapped'
        }
    }
} finally { $pe.Dispose(); $stream.Dispose() }

# Use the actual game structs. No ECS world or running game is needed for these guards.
$assembly = [Reflection.Assembly]::LoadFrom($dll)
foreach ($ref in $assembly.GetReferencedAssemblies()) {
    $file = Join-Path $GameManaged ($ref.Name + '.dll')
    if ($ref.Name -notin 'mscorlib','System','System.Core','netstandard' -and (Test-Path -LiteralPath $file)) {
        $null = [Reflection.Assembly]::LoadFrom($file)
    }
}
$null = $assembly.GetTypes()
$guard = $assembly.GetType('FraggnAUT.Torches.LightTarget', $true)
$target = $guard.GetMethod('MatchesPlacedTorch')
$index = $guard.GetMethod('ValidIndex')
$owner = [Unity.Entities.Entity]::new()
$owner.Index = 7
$light = [Unity.Entities.Entity]::new()
$light.Index = 3
$state = [Game.Effects.EnabledEffectData]::new()
$state.m_Owner = $owner
$state.m_Prefab = $light
$enabled = [Game.Effects.EnabledEffectFlags]::IsLight -bor [Game.Effects.EnabledEffectFlags]::IsEnabled
$state.m_Flags = $enabled
if (!$target.Invoke($null, @($state,$owner,$light))) { throw 'Valid light rejected' }
$stale = $enabled -bor [Game.Effects.EnabledEffectFlags]::TempOwner
$state.m_Flags = $stale
if (!$target.Invoke($null, @($state,$owner,$light))) { throw 'Placed torch with stale TempOwner rejected' }
$state.m_EffectIndex = 1
if ($target.Invoke($null, @($state,$owner,$light))) { throw 'Wrong effect slot accepted' }
$state.m_EffectIndex = 0
if ($target.Invoke($null, @($state,$light,$light)) -or $target.Invoke($null, @($state,$owner,$owner))) {
    throw 'Foreign owner or light accepted'
}
foreach ($reason in 'Deleted','WrongPrefab','OwnerCollapsed') {
    $state.m_Flags = $stale -bor [Game.Effects.EnabledEffectFlags]$reason
    if ($target.Invoke($null, @($state,$owner,$light))) { throw "Accepted $reason" }
}
$state.m_Flags = [Game.Effects.EnabledEffectFlags]::IsLight
if ($target.Invoke($null, @($state,$owner,$light))) { throw 'Disabled light acknowledged' }
$entry = [Game.Effects.EnabledEffect]::new()
foreach ($i in -1,0,1,2) {
    $entry.m_EnabledIndex = $i
    if ($index.Invoke($null, @($entry,2)) -ne ($i -in 0,1)) { throw "Invalid light index handling for $i" }
}
Write-Output 'PASS release metadata, runtime type loading and light ownership checks'
