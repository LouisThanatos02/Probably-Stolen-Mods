param(
    [string]$GameDir = $env:PROBABLY_STOLEN_DIR
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Probably Stolen'
}

$managed = Join-Path $GameDir 'Probably Stolen_Data\Managed'
$required = @(
    (Join-Path $managed 'Assembly-CSharp.dll'),
    (Join-Path $managed 'UnityEngine.dll'),
    (Join-Path $managed 'UnityEngine.CoreModule.dll'),
    (Join-Path $managed 'UnityEngine.UI.dll'),
    (Join-Path $managed 'UnityEngine.UIModule.dll')
    (Join-Path $managed '0Harmony.dll')
)
foreach ($file in $required) {
    if (-not (Test-Path -LiteralPath $file)) {
        throw "Missing game assembly: $file. Set PROBABLY_STOLEN_DIR to the folder containing Probably Stolen.exe."
    }
}

$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Microsoft .NET Framework C# compiler was not found.'
}

$outDir = Join-Path $PSScriptRoot 'release'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$manifest = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.xml') -Raw -Encoding utf8)
$version = $manifest.Manifest.ModVersion
$outDll = Join-Path $outDir "InterfaceFocus_$version.dll"
$assemblyCSharp = Join-Path $managed 'Assembly-CSharp.dll'
$unityEngine = Join-Path $managed 'UnityEngine.dll'
$unityCore = Join-Path $managed 'UnityEngine.CoreModule.dll'
$unityUI = Join-Path $managed 'UnityEngine.UI.dll'
$unityUIModule = Join-Path $managed 'UnityEngine.UIModule.dll'
$harmony = Join-Path $managed '0Harmony.dll'
$netStandard = Join-Path $managed 'netstandard.dll'
$source = Join-Path $PSScriptRoot 'ModEntry.cs'
$compilerArguments = '/nologo /target:library /optimize+ /out:"' + $outDll + '" /reference:"' + $netStandard + '" /reference:"' + $assemblyCSharp + '" /reference:"' + $unityEngine + '" /reference:"' + $unityCore + '" /reference:"' + $unityUIModule + '" /reference:"' + $unityUI + '" /reference:"' + $harmony + '" "' + $source + '"'
$process = Start-Process -FilePath $compiler -ArgumentList $compilerArguments -Wait -PassThru -WindowStyle Hidden
if ($process.ExitCode -ne 0) {
    throw "Compilation failed with exit code $($process.ExitCode)."
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'manifest.xml') -Destination $outDir -Force
Write-Output "Built installable mod at $outDir"
