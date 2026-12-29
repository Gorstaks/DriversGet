param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$app = [Reflection.Assembly]::LoadFile((Resolve-Path (Join-Path $OutDir 'DriversGet.exe')).Path)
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
Add-Type -AssemblyName System.Drawing
$fit = $app.GetType('DriversGet.MainForm').GetMethod('FitBounds',40)
$scale = $app.GetType('DriversGet.Stage').GetMethod('LayoutScale',40)
$preferred = [Drawing.Size]::new(1040,740)
foreach ($case in @(@(0,0,3840,2080,192),@(-1280,0,1280,680,144),@(0,0,800,560,192),@(0,-1080,1920,1040,96),@(0,0,3840,2080,192))) {
    $work = [Drawing.Rectangle]::new($case[0],$case[1],$case[2],$case[3])
    $origin = [Drawing.Point]::new(3500,1800)
    $frame = [Drawing.Size]::new(16,40)
    $bounds = $fit.Invoke($null,@($work,$origin,$preferred,$frame,$case[4]))
    if (!$work.Contains($bounds)) { throw "Window outside desktop $bounds on $work" }
    if ($case[2] -eq 3840 -and ($bounds.Width -ne 2096 -or $bounds.Height -ne 1520)) { throw 'Logical window size lost after resolution change' }
    $w = $bounds.Width - $frame.Width
    $h = $bounds.Height - $frame.Height
    $factor = $scale.Invoke($null,@($w,$h,$case[4]))
    if ($factor -le 0 -or $w/$factor -lt 859.9 -or $h/$factor -lt 579.9) { throw 'Scaled window clips controls' }
}
Write-Output 'Resolution, DPI and multi-monitor bounds checks passed'
$recordType = $app.GetType('DriversGet.DeviceRecord')
function New-TestDriverRecord([string]$instance, [string]$inf, [string]$version) {
    $record = [Activator]::CreateInstance($recordType)
    $recordType.GetField('InstanceId',36).SetValue($record,$instance)
    $recordType.GetField('InfName',36).SetValue($record,$inf)
    $recordType.GetField('Version',36).SetValue($record,$version)
    $recordType.GetField('HardwareIds',36).SetValue($record,[string[]]@($instance))
    return $record
}
$old = New-TestDriverRecord 'PCI\TEST' 'oem123.inf' '1.2.3.10'
$new = New-TestDriverRecord 'PCI\TEST' 'oem124.inf' '1.2.3.11'
$other = New-TestDriverRecord 'PCI\OTHER' 'oem123.inf' '1.2.3.10'
$hardware.GetField('Records',36).GetValue($device).Add($old)
$candidates = $app.GetType('DriversGet.UpdateCatalog').GetMethod('Candidates',40)
if ($candidates.Invoke($null,@($device)).Count -ne 1) { throw 'Installed OEM device omitted' }
$cleanup = $app.GetType('DriversGet.DriverCleanup').GetMethod('Superseded',40)
function Get-TestCleanup($beforeRecord,$afterRecord,$extra) {
    $before = [Array]::CreateInstance($recordType,1)
    $before[0] = $beforeRecord
    $after = [Array]::CreateInstance($recordType,1)
    $after[0] = $afterRecord
    $all = [Array]::CreateInstance($recordType,2)
    $all[0] = $afterRecord
    $all[1] = $extra
    foreach ($inf in $cleanup.Invoke($null,@($before,$after,$all))) { $inf }
}
if ((Get-TestCleanup $old $new $new) -ne 'oem123.inf') { throw 'Old package not selected' }
if (Get-TestCleanup $old $new $other) { throw 'Shared package selected' }
if (Get-TestCleanup $new $old $old) { throw 'Downgrade selected' }
if (Get-TestCleanup $old $other $other) { throw 'Missing device selected' }
$recordType.GetField('Problem',36).SetValue($new,28)
if (Get-TestCleanup $old $new $new) { throw 'Broken replacement selected' }
$hardware.GetMethod('Add',36).Invoke($device,@('HDAUDIO\TEST','Windows basic 10.0.26100.1'))
$suitable = $hardware.GetMethod('Suitable',36)
if (!$suitable.Invoke($device,@('HDAUDIO\TEST',[version]'6.0.9888.1',$false))) { throw 'OEM replacement suppressed by Windows version' }
if ($suitable.Invoke($device,@('HDAUDIO\TEST',[version]'6.0.9888.1',$true))) { throw 'Basic driver treated as missing' }
Write-Output 'Installed driver, fallback and cleanup checks passed'
$gpu = $app.GetType('DriversGet.Gpu')
$graphics = $app.GetType('DriversGet.GpuDrivers')
$detect = $gpu.GetMethod('Detect',40)
$active = $graphics.GetMethod('Active',40)
$id = 'PCI\VEN_10DE&DEV_2F04&SUBSYS_53231462&REV_A1'
$basic = New-TestDriverRecord $id 'display.inf' '10.0.26100.1'
$recordType.GetField('Class',36).SetValue($basic,'Display')
$recordType.GetField('Provider',36).SetValue($basic,'Microsoft')
$detected = $detect.Invoke($null,@($basic))
if ($gpu.GetProperty('Id',36).GetValue($detected,$null) -ne '10DE:2F04') { throw 'Basic display PCI identification failed' }
$audio = New-TestDriverRecord 'PCI\VEN_10DE&DEV_22E9' 'oem2.inf' '1.4.6.3'
$recordType.GetField('Class',36).SetValue($audio,'MEDIA')
if ($detect.Invoke($null,@($audio))) { throw 'Audio identified as a GPU' }
foreach ($unchanged in $basic,$audio) {
    if ($active.Invoke($null,@($basic,$unchanged,$null))) { throw 'Audio or unchanged display counted as graphics installation' }
}
$display = New-TestDriverRecord $id 'oem3.inf' '32.0.16.2147'
$recordType.GetField('Provider',36).SetValue($display,'NVIDIA')
$recordType.GetField('Class',36).SetValue($display,'Display')
if (!$active.Invoke($null,@($basic,$display,[version]'32.0.16.2147'))) { throw 'Active NVIDIA driver missed' }
if ($active.Invoke($null,@($display,$display,$null))) { throw 'Unchanged NVIDIA driver accepted' }
$table = '<tr id="devid28A0"><td>Desktop</td></tr><tr id="devid28A0_1028_1234"><td>Notebook</td></tr>'
if ($graphics.GetMethod('NvidiaModel',40).Invoke($null,@($table,'28A0','12341028')) -ne 'Notebook') { throw 'Notebook subsystem priority lost' }
$mobile = New-TestDriverRecord 'PCI\VEN_1002&DEV_73F0' '' ''
$recordType.GetField('CompatibleIds',36).SetValue($mobile,[string[]]@('PCI\CC_030200'))
if (!$detect.Invoke($null,@($mobile))) { throw 'Unclassified 3D controller missed' }
if (!$graphics.GetMethod('AmdPage',40).Invoke($null,@('73F0','')).EndsWith('7600m-xt.html')) { throw 'Radeon mobile match failed' }
foreach ($pair in @(@('56A0','785597/'),@('9A49','864990/'),@('5917','776137/'))) {
    if (!$graphics.GetMethod('IntelPage',40).Invoke($null,@($pair[0])).StartsWith($pair[1])) { throw 'Wrong Intel GPU family' }
}
if ($graphics.GetMethod('IntelPage',40).Invoke($null,@('FFFF'))) { throw 'Unknown ID guessed' }
$asus = $app.GetType('DriversGet.AsusCatalog')
$list = [Activator]::CreateInstance($hardware.GetField('Records',36).FieldType)
$list.Add($basic)
$list.Add($mobile)
$list.Add((New-TestDriverRecord 'PCI\VEN_10EC&DEV_8125' 'oem4.inf' '1125.31.50.603'))
$title = 'RTL 8125 LAN driver 1125.31.50.603'
$lan = $asus.GetMethod('Targets',40).Invoke($null,@($title,$list))
if ($lan.Count -ne 1 -or !$asus.GetMethod('Current',40).Invoke($null,@($title,$lan))) { throw 'Installed LAN driver reoffered' }
if ($asus.GetMethod('Current',40).Invoke($null,@('RTL 8125 LAN driver 1125.31.50.604',$lan))) { throw 'New LAN update hidden' }
if ($asus.GetMethod('Targets',40).Invoke($null,@('Intel Graphics Accelerator Driver',$list)).Count) { throw 'Absent Intel GPU offered' }
if ([DriversGet.AppSettings]::new().UsePublicCatalog) { throw 'Public catalog must be opt-in' }
Write-Output 'PCI GPU, display activation, repeat-offer and catalog default checks passed'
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
$supports = $app.GetType('DriversGet.UpdateCatalog').GetMethod('Supports',40)
if ($supports.Invoke($null,@('Windows 11 Client, version 26H1 and later',26100))) { throw 'Future Windows release accepted' }
if (!$supports.Invoke($null,@('Windows 11 Client, version 24H2 and later',26100))) { throw 'Matching Windows release rejected' }
Write-Output 'INF and OS checks passed'
$framework = $app.GetCustomAttributes([System.Runtime.Versioning.TargetFrameworkAttribute],$false)[0]
if ($framework.FrameworkName -ne '.NETFramework,Version=v4.8') { throw 'Incorrect framework target' }
$target = $app.GetType('DriversGet.WindowsTarget')
$ctor = $target.GetConstructors(36)[0]
$checkOs = $target.GetMethod('CatalogMatches',36)
$parse = $app.GetType('DriversGet.UpdateCatalog').GetMethod('Parse',40)
$client = $ctor.Invoke(@(26100,1,'AMD64'))
if ($parse.Invoke($null,@('We did not find any results for "PCI\TEST"',$client)).Count) { throw 'Empty catalog search returned packages' }
foreach ($invalid in 'Too many search requests. Please wait a few minutes and try again.','Service unavailable') {
    $rejected = $false
    try { $null = $parse.Invoke($null,@($invalid,$client)) } catch { $rejected = $true }
    if (!$rejected) { throw 'Catalog error treated as a successful search' }
}
$row = '<a onclick=''goToDetails("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee")''>Example SCSIAdapter Driver Update</a><td id="id_C2_R0">Windows 11 Client, version 22H2 and later</td><td id="id_C3_R0">Drivers (Other Hardware)</td><td id="id_C5_R0">1.2.3.11</td></tr>'
$offers = $parse.Invoke($null,@(($row.Replace('1.2.3.11','1.2.3.10')+$row),$client))
if ($offers.Count -ne 2 -or $offers[0].GetType().GetField('Version',36).GetValue($offers[0]).ToString() -ne '1.2.3.11') { throw 'Newest package not first' }
if (!$offers[0].GetType().GetProperty('DownloadOnly',36).GetValue($offers[0],$null)) { throw 'Storage package marked for install' }
Write-Output 'Catalog response and ranking checks passed'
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
$warnings = New-Object 'System.Collections.Generic.List[string]'
$report = [Delegate]::CreateDelegate([Action[string]],$warnings,'Add')
$workspace = $packages.GetConstructors(36)[0].Invoke(@($report))
$root = $packages.GetField('root',36).GetValue($workspace)
$extracted = [IO.Path]::Combine($root,'Display.Driver')
$null = [IO.Directory]::CreateDirectory($extracted)
$locked = [IO.File]::Open((Join-Path $extracted 'NVI2.dll'),'CreateNew','Write','None')
try {
    $packages.GetMethod('Cleanup',36).Invoke($workspace,@($extracted))
    $workspace.Dispose()
    if ($warnings.Count -ne 1 -or $warnings[0] -notlike 'Temporary cleanup warning*') { throw 'Locked DLL should only produce a cleanup warning' }
} finally {
    $locked.Dispose()
    $workspace.Dispose()
}
if (Test-Path -LiteralPath $root) { throw 'Unlocked temporary directory was not removed' }
Write-Output 'Locked graphics DLL cleanup checks passed'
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
