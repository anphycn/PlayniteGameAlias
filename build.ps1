param(
    [string]$PlaynitePath = ''
)
# Build the GameAlias plugin with the in-box .NET Framework C# compiler (no extra installs).
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1 [-PlaynitePath "C:\path\to\Playnite"]
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$out = Join-Path $root 'dist\GameAlias'
New-Item -ItemType Directory -Force -Path $out | Out-Null

# Locate Playnite installation (must contain Playnite.SDK.dll)
if (-not $PlaynitePath) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Playnite'),
        'C:\Program Files\Playnite',
        'C:\Program Files (x86)\Playnite',
        'D:\Games\Playnite'
    )
    foreach ($c in $candidates) {
        if (Test-Path (Join-Path $c 'Playnite.SDK.dll')) { $PlaynitePath = $c; break }
    }
}
$sdk = Join-Path $PlaynitePath 'Playnite.SDK.dll'
if (-not $PlaynitePath -or -not (Test-Path $sdk)) {
    throw 'Playnite.SDK.dll not found. Pass -PlaynitePath pointing to your Playnite installation directory.'
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$fw = Split-Path $csc -Parent

$dll = Join-Path $out 'GameAlias.dll'
$refPf = Join-Path $fw 'WPF\PresentationFramework.dll'
$refPc = Join-Path $fw 'WPF\PresentationCore.dll'
$refWb = Join-Path $fw 'WPF\WindowsBase.dll'
$refXaml = Join-Path $fw 'System.Xaml.dll'
$csFile = Join-Path $src 'GameAlias.cs'
& $csc /nologo /target:library /optimize+ /out:$dll /r:$sdk /r:$refPf /r:$refPc /r:$refWb /r:$refXaml $csFile
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }

Copy-Item (Join-Path $src 'extension.yaml') $out -Force
Copy-Item (Join-Path $src 'icon.png') $out -Force

# Package .pext (a zip with extension.yaml at its root)
$pext = Join-Path $root 'GameAlias_1.0.0.pext'
if (Test-Path $pext) { Remove-Item $pext -Force }
$zip = $pext + '.zip'
Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip
Move-Item $zip $pext
Write-Host "Build OK: $pext"