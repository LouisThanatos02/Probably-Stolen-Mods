param(
    [string]$GameDir = $env:PROBABLY_STOLEN_DIR
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Probably Stolen'
}

$managed = Join-Path $GameDir 'Probably Stolen_Data\Managed'
$required = @(
    'Assembly-CSharp.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.UIModule.dll', 'UnityEngine.UI.dll', 'UnityEngine.InputLegacyModule.dll', '0Harmony.dll', 'netstandard.dll'
)
foreach ($name in $required) {
    $path = Join-Path $managed $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing game assembly: $path"
    }
}

$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Microsoft .NET Framework C# compiler was not found.'
}

$manifest = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.xml') -Raw -Encoding utf8)
$version = $manifest.Manifest.ModVersion
$assemblyName = "TurboBoosterConvenience_$version.dll"
$release = Join-Path $PSScriptRoot 'release'
New-Item -ItemType Directory -Force -Path $release | Out-Null
$outDll = Join-Path $release $assemblyName
$source = Join-Path $PSScriptRoot 'ModEntry.cs'
$refs = @('netstandard.dll', 'Assembly-CSharp.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.UIModule.dll', 'UnityEngine.UI.dll', 'UnityEngine.InputLegacyModule.dll', '0Harmony.dll') | ForEach-Object { '/reference:"' + (Join-Path $managed $_) + '"' }
$args = '/nologo /target:library /optimize+ /out:"' + $outDll + '" ' + ($refs -join ' ') + ' "' + $source + '"'
$process = Start-Process -FilePath $compiler -ArgumentList $args -Wait -PassThru -WindowStyle Hidden
if ($process.ExitCode -ne 0) {
    throw "Compilation failed with exit code $($process.ExitCode)."
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'manifest.xml') -Destination (Join-Path $release 'manifest.xml') -Force
Write-Output "Built development mod at $release"
