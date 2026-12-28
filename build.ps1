# Build script for DriversGet (C# 5 / .NET Framework 4.8 WinForms app).
# Uses the .NET Framework C# compiler (csc.exe) directly since no MSBuild /
# Visual Studio / dotnet CLI is available on this machine.

param([string]$OutDir)
$ErrorActionPreference = "Stop"

$root    = Split-Path -Parent $MyInvocation.MyCommand.Definition
$srcDir  = Join-Path $root "src"
$outDir  = if ($OutDir) { $OutDir } else { Join-Path $root "bin" }
$exePath = Join-Path $outDir "DriversGet.exe"
$manifest = Join-Path $srcDir "app.manifest"

# Locate csc.exe (prefer 64-bit framework compiler).
$cscCandidates = @(
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw "Could not find csc.exe (.NET Framework 4.x compiler)."
}
Write-Host "Using compiler: $csc"

if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir | Out-Null
}

# Gather all source files.
$sources = Get-ChildItem -Path $srcDir -Recurse -Filter *.cs | ForEach-Object { $_.FullName }
Write-Host "Compiling $($sources.Count) source file(s)..."

# Compile against the 4.8 API even on developer machines running 4.8.1.
$refDir = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if (!(Test-Path (Join-Path $refDir 'mscorlib.dll'))) {
    $package = Join-Path $outDir 'net48.nupkg'
    if (!(Test-Path $package)) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $url = 'https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg'
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $package
    }
    if ((Get-FileHash $package -Algorithm SHA256).Hash -ne '8A7E348538E7EB91351696911689F49E3D4F63F8BAB517432BBE159B8B1104A2') {
        throw 'Unexpected .NET Framework 4.8 reference package checksum.'
    }
    $cache = Join-Path $outDir 'net48-1.0.3'
    if (!(Test-Path $cache)) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($package, $cache)
    }
    $refDir = Join-Path $cache 'build\.NETFramework\v4.8'
}
Write-Host "Using .NET Framework 4.8 reference assemblies: $refDir"
$refs = @(
    "mscorlib.dll",
    "System.dll",
    "System.Core.dll",
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Management.dll",
    "System.Xml.dll",
    "System.Web.Extensions.dll",
    "System.IO.Compression.FileSystem.dll",
    "System.Configuration.dll"
)

$cscArgs = @(
    "/nologo",
    "/noconfig",
    "/nostdlib+",
    "/target:winexe",
    "/langversion:5",
    "/platform:anycpu",
    "/optimize+",
    "/win32manifest:`"$manifest`"",
    "/out:`"$exePath`""
)
foreach ($r in $refs) { $cscArgs += ('/reference:"{0}"' -f (Join-Path $refDir $r)) }
foreach ($s in $sources) { $cscArgs += "`"$s`"" }

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE."
}

# Copy app.config next to the exe so runtime config (TLS etc.) applies.
$appConfig = Join-Path $srcDir "App.config"
if (Test-Path $appConfig) {
    Copy-Item $appConfig (Join-Path $outDir "DriversGet.exe.config") -Force
}

Write-Host ""
Write-Host "Build succeeded: $exePath" -ForegroundColor Green
