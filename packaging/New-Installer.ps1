param(
    [Parameter(Mandatory)][string]$Version,
    [string]$App = 'TopoKurgu', # Test-Installer eski adlı bir sürümü de paketler
    [string]$Dist = (Join-Path $PSScriptRoot '..\dist'),
    [guid]$TestId = [guid]::Empty
)
# Build with the Windows Installer COM API and MakeCab supplied by Windows.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Dist).Path
$source = Join-Path $root "$App-$Version-win-x64"
if ((Get-Item -LiteralPath "$source\$App.exe").VersionInfo.ProductVersion -ne $Version) { throw 'Version mismatch' }
$work = (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "NetSim-MSI-$([guid]::NewGuid().ToString('N'))")).FullName
$target = Join-Path $root "$App-$Version-win-x64.msi"
$isTest = $TestId -ne [guid]::Empty
if ($isTest) {
    $tag = "NetSimQA" + $TestId.ToString('N')
    $target = Join-Path $work "$tag.msi"
}
$package = Join-Path $work 'Studio.msi'
$wi = New-Object -ComObject WindowsInstaller.Installer
function Invoke-InstallerMember($obj, $name, [object[]]$values, $action = 'InvokeMethod') {
    for ($n = 0; $n -lt $values.Length; $n++) { $values[$n] = $values[$n].PSObject.BaseObject }
    $obj.GetType().InvokeMember($name, $action, $null, $obj, $values)
}
function New-PackageGuid {
    [guid]::NewGuid().ToString('B').ToUpperInvariant()
}
$db = Invoke-InstallerMember $wi OpenDatabase @([string]$package,3)
$summary = Invoke-InstallerMember $db SummaryInformation @(15) GetProperty
foreach ($entry in @{
    1=1252; 2='Installation Database'; 3='TopoKurgu'; 4='TopoKurgu';
    7='x64;1033'; 9=(New-PackageGuid); 14=500; 15=10; 18='TopoKurgu'; 19=2
}.GetEnumerator()) {
    Invoke-InstallerMember $summary Property @([int]$entry.Key,$entry.Value) SetProperty
}
Invoke-InstallerMember $summary Persist @()
function Import-InstallerTable([string]$name, [string]$columns, [string]$types, [string]$primary, [string[]]$rows) {
    # Exercise the same MSI actions with isolated product, registry, installation and shortcut paths.
    if ($isTest) {
        $rows = foreach ($line in $rows) {
            $line.Replace('ProductName|TopoKurgu',"ProductName|$tag").
                Replace('Software\',"Software\$tag\").
                Replace('INSTALLDIR|ProgramsDir|TopoKurgu',"INSTALLDIR|ProgramsDir|$tag").
                Replace('StartTopoKurgu|ProgramMenuFolder|','StartTopoKurgu|INSTALLDIR|')
        }
    }
    $lines = @($columns,$types,("$name|$primary")) + $rows
    $data = ($lines -join [Environment]::NewLine).Replace('|',[char]9) + [Environment]::NewLine
    [IO.File]::WriteAllText((Join-Path $work "$name.idt"),$data,[Text.Encoding]::ASCII)
    try { Invoke-InstallerMember $db Import @($work,"$name.idt") }
    catch {throw "Import of $name failed in $work • $_"}
}
$upgrade = '{5E373F84-8703-43DE-B772-26DA15769EE8}'
if ($isTest) { $upgrade = $TestId.ToString('B').ToUpperInvariant() }
$product = New-PackageGuid
Import-InstallerTable Property 'Property|Value' 's72|l0' Property @(
    "ProductCode|$product","UpgradeCode|$upgrade","ProductVersion|$Version",'ProductLanguage|1033',
    'ProductName|TopoKurgu','Manufacturer|TopoKurgu','INSTALLLEVEL|1',
    'SecureCustomProperties|OLDSTUDIO;NEWSTUDIO;ASSOCIATE','ARPINSTALLLOCATION|[INSTALLDIR]'
)
Import-InstallerTable Upgrade 'UpgradeCode|VersionMin|VersionMax|Language|Attributes|Remove|ActionProperty' 's38|S20|S20|S255|i4|S255|s72' 'UpgradeCode|VersionMin|VersionMax|Language|Attributes' @(
    "$upgrade|0.0.0|$Version||256||OLDSTUDIO", "$upgrade|$Version|||258||NEWSTUDIO"
)
Import-InstallerTable LaunchCondition 'Condition|Description' 's255|l255' Condition @(
    'VersionNT64|64-bit Windows is required.',
    'Installed OR NOT NEWSTUDIO|This or a later version of TopoKurgu is already installed.'
)
Import-InstallerTable Feature 'Feature|Feature_Parent|Title|Description|Display|Level|Directory_|Attributes' 's38|S38|L64|L255|I2|i2|S72|i2' Feature @(
    'Studio||TopoKurgu|Desktop simulator|1|1|INSTALLDIR|0'
)
$dirs = @('TARGETDIR||SourceDir','LocalAppDataFolder|TARGETDIR|.','ProgramMenuFolder|TARGETDIR|.','ProgramsDir|LocalAppDataFolder|Programs','INSTALLDIR|ProgramsDir|TopoKurgu')
$components = @()
$links = @()
$registry = @()
$remove = @()
$files = @()
$ddf = @('.OPTION EXPLICIT','.Set Cabinet=ON','.Set Compress=ON','.Set CompressionType=MSZIP','.Set MaxDiskSize=0','.Set CabinetNameTemplate=studio.cab','.Set DiskDirectoryTemplate=.')
$number = 0
$group = 0
# DLLs are published one level below the application directory for each satellite culture.
foreach ($folder in @((Get-Item -LiteralPath $source)) + @(Get-ChildItem -LiteralPath $source -Recurse -Directory | Sort-Object Name)) {
    $dir = 'INSTALLDIR'
    if ($folder.FullName -ne $source) {
        if ($folder.Parent.FullName -ne $source) {throw "Unexpected directory $folder"}
        $dir = "Lang$group"
        $dirs += "$dir|INSTALLDIR|$($folder.Name)"
    }
    $component = "Binaries$group"
    $components += "$component|$(New-PackageGuid)|$dir|260||Reg$group"
    $links += "Studio|$component"
    $registry += "Reg$group|1|Software\TopoKurgu\Install|$dir|[ProductVersion]|$component"
    $remove += "Empty$group|$component||$dir|2"
    foreach ($file in Get-ChildItem -LiteralPath $folder.FullName -File | Sort-Object Name) {
        $number++
        $id = "Payload$number"
        if ($file.Name -eq "$App.exe") { $id = 'StudioExe' }
        # The sample is a read-only reference from the installer's perspective.
        # MSI never wildcards user-created .nsim files during removal.
        $files += "$id|$component|$($file.Name)|$($file.Length)|||512|$number"
        $ddf += '"' + $file.FullName + '" ' + $id
    }
    $group++
}
$components += "FileType|$(New-PackageGuid)|INSTALLDIR|260|ASSOCIATE = 1|OpenWith"
$links += 'Studio|FileType'
$registry += @(
    'OpenWith|1|Software\Classes\.nsim\OpenWithProgids|TopoKurgu.Project||FileType',
    'Display|1|Software\Classes\TopoKurgu.Project||TopoKurgu project|FileType',
    'FileIcon|1|Software\Classes\TopoKurgu.Project\DefaultIcon||[#StudioExe],0|FileType',
    'Open|1|Software\Classes\TopoKurgu.Project\shell\open\command||"[#StudioExe]" "%1"|FileType'
)
Import-InstallerTable Directory 'Directory|Directory_Parent|DefaultDir' 's72|S72|l255' Directory $dirs
Import-InstallerTable Component 'Component|ComponentId|Directory_|Attributes|Condition|KeyPath' 's72|S38|s72|i2|S255|S72' Component $components
Import-InstallerTable FeatureComponents 'Feature_|Component_' 's38|s72' 'Feature_|Component_' $links
Import-InstallerTable Registry 'Registry|Root|Key|Name|Value|Component_' 's72|i2|l255|L255|L0|s72' Registry $registry
Import-InstallerTable RemoveFile 'FileKey|Component_|FileName|DirProperty|InstallMode' 's72|s72|L255|s72|i2' FileKey $remove
Import-InstallerTable File 'File|Component_|FileName|FileSize|Version|Language|Attributes|Sequence' 's72|s72|l255|i4|S72|S20|I2|i2' File $files
Import-InstallerTable Shortcut 'Shortcut|Directory_|Name|Component_|Target|Arguments|Description|Hotkey|Icon_|IconIndex|ShowCmd|WkDir' 's72|s72|l128|s72|s72|S255|L255|I2|S72|I2|I2|S72' Shortcut @(
    'StartTopoKurgu|ProgramMenuFolder|TopoKurgu|Binaries0|[#StudioExe]||TopoKurgu||||1|INSTALLDIR'
)
Import-InstallerTable Media 'DiskId|LastSequence|DiskPrompt|Cabinet|VolumeLabel|Source' 'i2|i2|L64|S255|S32|S72' DiskId @("1|$number||#studio.cab||")
$costing = @('CostInitialize||800','FileCost||900','CostFinalize||1000')
$check = @('FindRelatedProducts|NOT Installed|25','LaunchConditions||100','ValidateProductID||700') + $costing
$actions = $check + @(
    'InstallValidate||1400','InstallInitialize||1500','RemoveExistingProducts|OLDSTUDIO|1520',
    'ProcessComponents||1600','UnpublishFeatures||1800','RemoveRegistryValues||2600',
    'RemoveShortcuts||3200','RemoveFiles||3500','InstallFiles||4000','CreateShortcuts||4500',
    'WriteRegistryValues||5000','RegisterUser||6000','RegisterProduct||6100','PublishFeatures||6300',
    'PublishProduct||6400','InstallFinalize||6600'
)
$sequences = @{
    InstallExecuteSequence=$actions
    InstallUISequence=($check + @('ExecuteAction||1300'))
    AdminExecuteSequence=($costing + @('InstallValidate||1400','InstallInitialize||1500','InstallAdminPackage||3900','InstallFiles||4000','InstallFinalize||6600'))
    AdminUISequence=($costing + @('ExecuteAction||1300'))
}
foreach ($pair in $sequences.GetEnumerator()) {
    Import-InstallerTable $pair.Key 'Action|Condition|Sequence' 's72|S255|I2' Action $pair.Value
}
Push-Location -LiteralPath $work
try {
    [IO.File]::WriteAllLines("$work\studio.ddf",[string[]]$ddf,[Text.Encoding]::ASCII)
    & makecab.exe /F studio.ddf | Out-Null
    if ($LASTEXITCODE -ne 0) {throw "MakeCab error $LASTEXITCODE in $work"}
    $record = Invoke-InstallerMember $wi CreateRecord @(1)
    Invoke-InstallerMember $record SetStream @(1,"$work\studio.cab")
    $sql = "INSERT INTO `_Streams` (`Name`, `Data`) VALUES ('studio.cab', ?)"
    $view = Invoke-InstallerMember $db OpenView @($sql)
    Invoke-InstallerMember $view Execute @($record)
    Invoke-InstallerMember $view Close @()
    Invoke-InstallerMember $db Commit @()
} finally { Pop-Location }
Copy-Item -LiteralPath $package -Destination $target
[pscustomobject]@{ Path = $target; FileCount = $number; ProductCode = $product }
