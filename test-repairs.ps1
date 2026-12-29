# Read-only regression tests. No network, installation, removal, or display writes.
param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$app = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $OutDir 'DriversGet.exe')))
function Get-RepairSnapshot {
    $drivers = Get-CimInstance Win32_PnPSignedDriver | Select-Object DeviceID, DriverVersion, InfName | Sort-Object DeviceID, InfName
    $displays = Get-CimInstance Win32_VideoController | Select-Object Name,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate
    $oem = Get-ChildItem -LiteralPath "$env:SystemRoot\INF" -Filter 'oem*.inf' | Select-Object Name, Length, LastWriteTimeUtc
    $files = foreach ($dir in 'System32','SysWOW64') {
        if (Test-Path "$env:SystemRoot\$dir") {
            Get-ChildItem -LiteralPath "$env:SystemRoot\$dir" -Filter '*.dll' | Where-Object Name -Match '^(msvcp140|vcruntime140|concrt140|opencl|d3dx|d3dcompiler|xinput|xactengine|xaudio|x3daudio|xapofx)' | Select-Object FullName,Length,LastWriteTimeUtc
        }
    }
    return (@($drivers)+@($displays)+@($oem)+@($files) | ConvertTo-Json -Compress)
}
$before = Get-RepairSnapshot
$display = $app.GetType('DriversGet.DisplayRepair')
function New-TestMode([int]$width,[int]$height,[int]$rate,[int]$flags=0) {
    $mode = [byte[]]::new(220)
    [BitConverter]::GetBytes(32).CopyTo($mode,168)
    [BitConverter]::GetBytes($width).CopyTo($mode,172)
    [BitConverter]::GetBytes($height).CopyTo($mode,176)
    [BitConverter]::GetBytes($flags).CopyTo($mode,180)
    [BitConverter]::GetBytes($rate).CopyTo($mode,184)
    return ,$mode
}
$modes = [Collections.Generic.List[byte[]]]::new()
$modes.Add((New-TestMode 1920 1080 60))
$modes.Add((New-TestMode 1920 1080 144))
$modes.Add((New-TestMode 1080 1920 60))
$modes.Add((New-TestMode 2560 1440 60 2))
$original = (New-TestMode 1280 720 60).psobject.BaseObject
$choose = $display.GetMethod('Choose',40)
$next = $choose.Invoke($null,@($original,1920,1080,1,$modes))
if ([BitConverter]::ToInt32($next,172) -ne 1920 -or [BitConverter]::ToInt32($next,184) -ne 60) { throw 'Incorrect resolution or refresh' }
if ([BitConverter]::ToInt32($original,172) -ne 1280) { throw 'Original mode overwritten' }
if ($choose.Invoke($null,@($next,1920,1080,1,$modes))) { throw 'Changed preferred mode' }
if ($choose.Invoke($null,@($original,2560,1440,1,$modes))) { throw 'Interlaced mode accepted' }
if ($choose.Invoke($null,@($original,3840,2160,1,$modes))) { throw 'Unsupported mode accepted' }
$portrait = $choose.Invoke($null,@($original,1920,1080,2,$modes))
if ([BitConverter]::ToInt32($portrait,172) -ne 1080) { throw 'Rotation ignored' }
$driver = $app.GetType('DriversGet.ObsoleteDriver')
$list = [Array]::CreateInstance($driver,7)
for ($i=0; $i -lt $list.Length; $i++) {
    $d = [Activator]::CreateInstance($driver)
    $driver.GetField('Published',36).SetValue($d,"oem$i.inf")
    $driver.GetField('Family',36).SetValue($d,'same')
    $driver.GetField('Version',36).SetValue($d,[version]::new(1,0,0,$i))
    $driver.GetField('Date',36).SetValue($d,[datetime]::new(2020,1,$i+1))
    $list[$i] = $d
}
$driver.GetField('Family',36).SetValue($list[0],'different')
$driver.GetField('Bound',36).SetValue($list[1],$true)
$driver.GetField('Active',36).SetValue($list[5],$true)
$driver.GetField('Date',36).SetValue($list[3],[datetime]::new(2025,1,1))
$old = $driver.GetMethod('SelectOld',40).Invoke($null,(,$list))
if ($old.Count -ne 1 -or $driver.GetField('Published',36).GetValue($old[0]) -ne 'oem2.inf') { throw 'Driver eligibility or rollback protection failed' }
$driver.GetField('Active',36).SetValue($list[5],$false)
if ($driver.GetMethod('SelectOld',40).Invoke($null,(,$list)).Count) { throw 'No active replacement' }
$runtime = $app.GetType('DriversGet.RuntimeRepair')
$valid = $runtime.GetMethod('ValidImage',40)
if ($valid.Invoke($null,@("$PSScriptRoot\README.md",0x8664))) { throw 'Invalid binary accepted' }
if ($valid.Invoke($null,@("$PSScriptRoot\bin\DriversGet.exe",0x14c))) { throw 'EXE accepted as DLL' }
if ($env:PROCESSOR_ARCHITECTURE -eq 'AMD64') {
    if (!$valid.Invoke($null,@("$env:SystemRoot\System32\kernel32.dll",0x8664))) { throw 'Native DLL rejected' }
    if ($valid.Invoke($null,@("$env:SystemRoot\System32\kernel32.dll",0x14c))) { throw 'Wrong architecture accepted' }
}
$preview = $app.GetType('DriversGet.RepairForm').GetMethod('Inspect',40).Invoke($null,@())
if (!$preview.StartsWith('DRY RUN')) { throw 'Dry run missing' }
if ($before -cne (Get-RepairSnapshot)) { throw 'Driver, runtime or display snapshot changed' }
Write-Output 'Dry-run tests passed. Driver, runtime and display snapshots match.'
Write-Output $preview
