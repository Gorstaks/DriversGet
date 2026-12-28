$ErrorActionPreference = 'Stop'
$app = [Reflection.Assembly]::LoadFile((Join-Path $PSScriptRoot 'bin\DriversGet.exe'))
$hardware = $app.GetType('DriversGet.Hardware')
$device = [Activator]::CreateInstance($hardware)
$hardware.GetMethod('Add',36).Invoke($device,@('PCI\TEST','1.2.3.10'))
foreach ($version in '1.2.3.9','1.2.3.10','1.2.3.11','unknown') {
    $driver = [Activator]::CreateInstance([DriversGet.CatalogDriver])
    $driver.Title = "Test - $version"
    $driver.HardwareId = 'PCI\TEST'
    $hardware.GetMethod('Compare',36).Invoke($device,@($driver))
    if (($null -eq $driver.SkipReason) -ne ($version -eq '1.2.3.11')) { throw "Comparison failed for $version" }
}
$check = $app.GetType('DriversGet.DriverSources').GetMethod('IsNewerGeForce',40)
foreach ($version in '559.99','560.94','560.95','unknown') {
    if ($check.Invoke($null,@('32.0.15.6094',$version)) -ne ($version -eq '560.95')) { throw "GeForce comparison failed for $version" }
}
Write-Output 'Version checks passed'
$pipeline = $app.GetType('DriversGet.DriverPipeline')
$match = $pipeline.GetMethod('MatchInf',40)
$inf = "Class=Net" + [Environment]::NewLine + "DriverVer=01/01/2026,1.2.3.11" + [Environment]::NewLine + "%Name%=Install,PCI\TEST"
if (!$match.Invoke($null,@($inf,$device,$false))) { throw 'Newer INF rejected' }
if ($match.Invoke($null,@($inf,$device,$true))) { throw 'Snappy replacement allowed' }
$hardware.GetMethod('Add',36).Invoke($device,@('PCI\ABSENT','missing'))
$missing = $inf.Replace('TEST','ABSENT')
if (!$match.Invoke($null,@($missing,$device,$true))) { throw 'Missing driver fallback rejected' }
$mixed = $missing + [Environment]::NewLine + '%Name%=Install,PCI\TEST'
if ($match.Invoke($null,@($mixed,$device,$true))) { throw 'Mixed device fallback allowed' }
foreach ($rejected in @($inf.Replace('Net','Firmware'),$inf.Replace('TEST','UNRELATED'),$inf.Replace('3.11','3.9'))) {
    if ($match.Invoke($null,@($rejected,$device,$false))) { throw 'Ineligible INF accepted' }
}
$supports = $app.GetType('DriversGet.RealtekCatalog').GetMethod('Supports',40)
if ($supports.Invoke($null,@('Windows 11 Client, version 26H1 and later',26100))) { throw 'Future Windows release accepted' }
if (!$supports.Invoke($null,@('Windows 11 Client, version 24H2 and later',26100))) { throw 'Matching Windows release rejected' }
Write-Output 'INF and OS checks passed'
$framework = $app.GetCustomAttributes([System.Runtime.Versioning.TargetFrameworkAttribute],$false)[0]
if ($framework.FrameworkName -ne '.NETFramework,Version=v4.8') { throw 'Incorrect framework target' }
$target = $app.GetType('DriversGet.WindowsTarget')
$ctor = $target.GetConstructors(36)[0]
$checkOs = $target.GetMethod('CatalogMatches',36)
$section = $target.GetMethod('ExplicitServerSection',36)
foreach ($case in @(
    @(7601,1,'Windows 7','Windows Server 2008 R2'),
    @(7601,3,'Windows Server 2008 R2','Windows 7'),
    @(9200,3,'Windows Server 2012','Windows Server 2012 R2'),
    @(9600,2,'Windows Server 2012 R2','Windows Server 2012'),
    @(14393,1,'Windows 10, version 1607 and later','Windows Server 2016'),
    @(14393,3,'Windows Server 2016','Windows 10'),
    @(17763,3,'Windows Server 2019','Windows 10'),
    @(19045,1,'Windows 10, version 22H2 and later','Windows 11'),
    @(20348,3,'Windows Server 2022','Windows 11'),
    @(26100,3,'Windows Server 2025','Windows 11'),
    @(26100,1,'Windows 11 Client, version 24H2 and later','Windows Server 2025')
)) {
    $os = $ctor.Invoke(@($case[0],$case[1],'AMD64'))
    if (!$checkOs.Invoke($os,@($case[2])) -or $checkOs.Invoke($os,@($case[3]))) { throw "Product mismatch for $os" }
    if ($case[1] -ne 1) {
        if ($section.Invoke($os,@('Models.NTamd64.10.0...14393'))) { throw 'Generic Snappy INF accepted for server' }
        if (!$section.Invoke($os,@('Models.NTamd64.10.0.'+$case[1]))) { throw 'Server section rejected' }
    }
}
$packages = $app.GetType('DriversGet.Packages')
$entries = $packages.GetMethod('Entries',40)
$listing = " 25|./SDIO_Update/drivers/DP_Battery_1.7z" + [Environment]::NewLine + "245|./SDIO_Update/indexes/SDIO/DP_Battery_1.bin"
if ($entries.Invoke($null,@($listing,$true))['DP_Battery_1'] -ne 245 -or
    $entries.Invoke($null,@($listing,$false))['DP_Battery_1'] -ne 25) { throw 'Incorrect Snappy selection' }
$direct = $app.GetType('DriversGet.DirectDrivers')
$html = 'Windows 11 - 64-Bit Edition https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-11.exe Windows 10 - 64-Bit Edition https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-10.exe'
if (!$direct.GetMethod('RadeonLink',40).Invoke($null,@($html,$false)).EndsWith('-10.exe')) { throw 'Wrong Radeon OS' }
if (!$direct.GetMethod('IntelLink',40).Invoke($null,@('https://downloadmirror.intel.com/123/WiFi-24.90.0-Driver64-Win10-Win11.zip','^WiFi-.*Driver64.*Win1'))) { throw 'Intel link missing' }
if (!$direct.GetMethod('IntelLink',40).Invoke($null,@('https://downloadmirror.intel.com/935450/Release_31_4.zip','^Release_[\d_]+\.zip$'))) { throw 'Ethernet package missing' }
if ($direct.GetMethod('IntelLink',40).Invoke($null,@('https://downloadmirror.intel.com.invalid/123/Release_31_4.zip','.*'))) { throw 'Foreign mirror accepted' }
if (!$direct.GetMethod('IntelLink',40).Invoke($null,@('https://downloadmirror.intel.com/932829/BT-24.90.0-64UWD-Win10-Win11.exe','^BT-.*64.*Win1.*\.exe$'))) { throw 'Bluetooth package missing' }
Write-Output 'Framework, client/server, direct download and Snappy selection checks passed'
