# Offline mit einer lokalen F5-ZIP. Die DLL wird nur als Datei verwendet, nie geladen.
param([Parameter(Mandatory=$true)][string]$Package)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Join-Path $env:TEMP ('oshub-install-' + [guid]::NewGuid().ToString('N'))
$previous = $env:OSHUB_HOME
function Check($condition, $message) {
    if (-not $condition) { throw "FAIL: $message" }
    "ok: $message"
}
# ganze Datei als ein Text: -eq auf ein Zeilen-Array wuerde nur passende Zeilen filtern
function Txt($f) { [IO.File]::ReadAllText($f).TrimEnd("`r", "`n") }
try {
    $env:OSHUB_HOME = "$root\home"
    $app = [Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $PSScriptRoot) 'OptiScaler-Hub.exe'))
    $core = $app.GetType('Core')
    $release = [Activator]::CreateInstance($app.GetType('Release'))
    $release.Source = $core.GetField('F5').GetValue($null)
    $release.Version = [version]'0.1.0'
    $release.Tag = '0.1.0'
    $plan = [Activator]::CreateInstance($app.GetType('Plan'))
    $plan.Proxy = 'version.dll'
    $plan.ReShadeMode = 'separate'
    $plan.ReShadeName = 'dxgi.dll'
    New-Item -ItemType Directory "$root\pkg\OptiScaler", "$root\effects\Shaders", "$root\game\reshade-shaders\Shaders" | Out-Null
    [IO.File]::WriteAllText("$root\pkg\OptiScaler\libxess.dll", 'Paket')
    $zip = [IO.Compression.ZipFile]::OpenRead($Package)
    try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('OptiScaler.dll'), "$root\pkg\OptiScaler.dll") }
    finally { $zip.Dispose() }
    [IO.Compression.ZipFile]::CreateFromDirectory("$root\pkg", "$root\incomplete.zip")
    [IO.File]::WriteAllLines("$root\pkg\OptiScaler.ini", @('[Plugins]', 'LoadReshade=false'))
    [IO.Compression.ZipFile]::CreateFromDirectory("$root\pkg", "$root\pkg.zip")
    [IO.File]::WriteAllText("$root\rs.dll", 'ReShade')
    [IO.File]::WriteAllText("$root\effects\Shaders\a.fx", 'neu')
    $game = "$root\game"
    $shader = "$game\reshade-shaders\Shaders\a.fx"
    $manifest = "$game\.optiscaler-f5.manifest"
    [IO.File]::WriteAllText("$game\dxgi.dll", 'andere Mod')
    [IO.File]::WriteAllText($shader, 'eigener Shader')
    function Invoke-Install($archive = "$root\pkg.zip") {
        $core.GetMethod('Install').Invoke($null, @($game, $release, $archive, $plan, "$root\rs.dll", "$root\effects", $null, $false))
    }
    Check ($core.GetMethod('ReShadeConflict').Invoke($null, @($game, $plan, "$root\effects")) -eq 'dxgi.dll') 'Warnung bei belegtem DLL-Namen'
    $plan.ReShadeMode = 'via'
    Check ($core.GetMethod('ReShadeConflict').Invoke($null, @($game, $plan, "$root\effects\")) -eq 'reshade-shaders\Shaders\a.fx') 'Warnung bei belegtem Shader-Namen'
    $plan.ReShadeMode = 'separate'
    foreach ($path in "$game\dxgi.dll", $shader) {
        $lock = [IO.File]::Open($path, 'Open', 'Read', 'Read')
        $failed = $false
        try { Invoke-Install } catch { $failed = $_.Exception.GetBaseException() -is [IO.IOException] }
        finally { $lock.Dispose() }
        Check ($failed -and !(Test-Path $manifest) -and !(Test-Path "$game\version.dll") -and !(Test-Path "$game\OptiScaler.ini") -and
            (Txt "$game\dxgi.dll") -eq 'andere Mod' -and (Txt $shader) -eq 'eigener Shader') "Rollback bei Sperre von $path"
    }
    Invoke-Install
    $saved = (Get-ChildItem "$game\.optiscaler-hub-backups" -Directory -Recurse -Filter 'ersetzt' | Where-Object { Test-Path "$($_.FullName)\dxgi.dll" }).FullName
    Check ($saved -and (Txt "$saved\dxgi.dll") -eq 'andere Mod' -and (Txt "$saved\reshade-shaders\Shaders\a.fx") -eq 'eigener Shader' -and
        (Txt "$game\dxgi.dll") -eq 'ReShade' -and (Txt $shader) -eq 'neu') 'ReShade sichert fremde DLL und Shader'
    $plan.ReShadeMode = 'via'
    Check ($null -eq $core.GetMethod('ReShadeConflict').Invoke($null, @($game, $plan, "$root\effects"))) 'Kein Konflikt bei identischen Shadern'
    $lock = [IO.File]::Open($manifest, 'Open', 'Read', 'None')
    try { Check ($core.GetMethod('GetProxy').Invoke($null, @($game)).File -eq "$game\version.dll") 'Standardname trotz gesperrter Dateiliste erkannt' }
    finally { $lock.Dispose() }
    Invoke-Install
    Check (@(Get-ChildItem "$game\.optiscaler-hub-backups" -Recurse -Filter 'a.fx').Count -eq 1) 'Keine doppelte Shader-Sicherung'
    $plan.ReShadeMode = 'separate'
    $failed = $false
    $iniHash = (Get-FileHash "$game\OptiScaler.ini").Hash
    try { Invoke-Install "$root\incomplete.zip" } catch { $failed = $_.Exception.GetBaseException().Message -like '*OptiScaler.ini*' }
    Check ($failed -and (Get-FileHash "$game\OptiScaler.ini").Hash -eq $iniHash) 'Unvollstaendiges Paket laesst bestehende INI intakt'
    $plan.Proxy = 'dinput8.dll'
    $swap = "$game\OptiScaler\libxess"
    [IO.File]::Move("$swap.dll", "$swap.dlsss")
    [IO.File]::WriteAllText("$swap.dll", 'getauscht')
    [IO.File]::SetLastWriteTime("$swap.dll", (Get-Date).AddMinutes(5))
    [IO.File]::WriteAllText("$game\OptiScaler.ini", '[Alt]')
    [IO.File]::WriteAllText($shader, 'angepasst')
    $oldManifest = (Get-FileHash $manifest).Hash
    $lock = [IO.File]::Open("$game\.optiscaler-hub-backups\template.ini", 'Open', 'Read', 'Read')
    $failed = $false
    try { Invoke-Install } catch { $failed = $_.Exception.GetBaseException() -is [IO.IOException] }
    finally { $lock.Dispose() }
    Check ($failed -and (Get-FileHash $manifest).Hash -eq $oldManifest -and (Test-Path "$game\version.dll") -and !(Test-Path "$game\dinput8.dll") -and
        (Txt "$game\OptiScaler.ini") -eq '[Alt]' -and (Txt $shader) -eq 'angepasst' -and
        (Txt "$swap.dll") -eq 'getauscht' -and (Txt "$swap.dlsss") -eq 'Paket') 'Abbruch am Ende eines Updates stellt den alten Stand wieder her'
    $plan.ReShadeMode = $null
    Invoke-Install
    Check ((Txt "$swap.dll") -eq 'getauscht' -and (Txt "$swap.dlsss") -eq 'Paket') 'Update erhaelt getauschte DLL samt Original'
    Check ($core.GetMethod('GetProxy').Invoke($null, @($game)).File -eq "$game\dinput8.dll" -and !(Test-Path "$game\version.dll")) 'Eigener DLL-Name erkannt'
    $core.GetMethod('Uninstall', [type[]]@([string])).Invoke($null, @($game))
    Check (!(Test-Path "$game\dinput8.dll") -and !(Test-Path $manifest)) 'Eigener DLL-Name deinstalliert'
} finally {
    $env:OSHUB_HOME = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
