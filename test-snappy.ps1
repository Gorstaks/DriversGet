param([switch]$AllowPeerTraffic)
$ErrorActionPreference = 'Stop'
if (!$AllowPeerTraffic) { throw 'BitTorrent exposes your IP to peers and may upload data. Specify -AllowPeerTraffic to opt in.' }
$app = [Reflection.Assembly]::LoadFile((Join-Path $PSScriptRoot 'bin\DriversGet.exe'))
$type = $app.GetType('DriversGet.Packages')
$packages = $type.GetConstructors(36)[0].Invoke(@([Action[string]]{param($message) Write-Host $message}))
try {
    $files = $type.GetMethod('Acquire',36).Invoke($packages,@([string[]]@('ACPI\QCOM0263'),'DP_Battery_'))
    if (!$files.Count) { throw 'No battery pack matched the sample ID.' }
    foreach ($path in $files) {
        if ((Split-Path $path -Leaf) -notlike 'DP_Battery_*.7z') { throw 'Unexpected selection' }
        Get-FileHash -LiteralPath $path -Algorithm SHA256
    }
} finally {
    $packages.Dispose()
}
