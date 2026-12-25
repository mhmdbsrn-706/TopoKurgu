# Integration test for a local Windows test session. Only the newly built, uniquely named QA products are installed.
$ErrorActionPreference = 'Stop'
$id = [guid]::NewGuid()
$tag = "NetSimQA" + $id.ToString('N')
$root = Join-Path $env:LOCALAPPDATA "Programs\$tag"
$reg = "HKCU:\Software\$tag\Classes\.nsim\OpenWithProgids"
if ((Test-Path -LiteralPath $root) -or (Test-Path -LiteralPath "HKCU:\Software\$tag")) {throw 'Test path already exists'}
$script:active = $null
function Invoke-SetupTrial($msi, $action, $name, $options='') {
    $log = Join-Path (Split-Path $msi.Path) "$name.log"
    $package = if ($action -eq '/x') { $msi.ProductCode } else { $msi.Path }
    $arguments = @($action,('"'+$package+'"'),'/qn','/norestart','/L*V',('"'+$log+'"'))
    if ($options) { $arguments += $options }
    $process = Start-Process -FilePath msiexec.exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        Get-Content -LiteralPath $log | Select-String 'Return value 3|Error [0-9]{4}' -Context 3,0 | Select-Object -First 4
        throw "$name failed ($($process.ExitCode)) • $log"
    }
    if ($action -eq '/i') { $script:active = $msi } else { $script:active = $null }
    Write-Output "OK $name • $log"
}
$version = ([xml](Get-Content (Join-Path $PSScriptRoot '..\src\NetSim.UI\NetSim.UI.csproj') -Raw)).SelectSingleNode('//Version').InnerText
$build = Join-Path $PSScriptRoot 'New-Installer.ps1'
# The 1.4.0 baseline is the current code with the old version and executable name, so no old release has to be kept.
$baseline = Join-Path ([IO.Path]::GetTempPath()) "$tag-baseline"
$old = "$baseline\NetSimStudio-1.4.0-win-x64"
try {
    & dotnet publish (Join-Path $PSScriptRoot '..\src\NetSim.UI') -c Release -r win-x64 --self-contained true -p:Version=1.4.0 --artifacts-path "$baseline\build" -o $old -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Baseline build failed' }
    Rename-Item -LiteralPath "$old\TopoKurgu.exe" -NewName NetSimStudio.exe
    $previous = & $build -Version 1.4.0 -App NetSimStudio -Dist $baseline -TestId $id
} finally { if (Test-Path -LiteralPath $baseline) { Remove-Item -LiteralPath $baseline -Recurse -Force } }
$current = & $build -Version $version -TestId $id
Write-Output "Test $tag"
try {
    Invoke-SetupTrial $previous '/i' 'Install-1.4.0'
    if ((Get-Item -LiteralPath "$root\NetSimStudio.exe").VersionInfo.ProductVersion -ne '1.4.0') { throw '1.4.0 missing' }
    if (Test-Path -LiteralPath $reg) {throw 'File association must be optional'}
    if (!(Test-Path -LiteralPath "$root\TopoKurgu.lnk")) {throw 'Shortcut missing'}
    $document = Join-Path $root 'student.nsim'
    Copy-Item -LiteralPath "$root\IPv6-Servisler.nsim" -Destination $document
    $hash = (Get-FileHash -LiteralPath $document).Hash
    Invoke-SetupTrial $current '/i' "Upgrade-$version" 'ASSOCIATE=1'
    if ((Get-Item -LiteralPath "$root\TopoKurgu.exe").VersionInfo.ProductVersion -ne $version) { throw "$version missing" }
    if ((Get-FileHash -LiteralPath $document).Hash -ne $hash) {throw 'Project changed during upgrade'}
    if (Test-Path -LiteralPath "$root\NetSimStudio.exe") {throw 'Old executable left behind'}
    if (!(Test-Path -LiteralPath $reg)) {throw 'OpenWith missing'}
    $opener = (Get-Item -LiteralPath "HKCU:\Software\$tag\Classes\TopoKurgu.Project\shell\open\command").GetValue('')
    if ($opener -ne ('"'+$root+'\TopoKurgu.exe" "%1"')) {throw "Wrong open command $opener"}
    Write-Output 'OK association off/on, program shortcut, project retained'
    Invoke-SetupTrial $current '/x' 'Uninstall'
    if ((Test-Path -LiteralPath "$root\TopoKurgu.exe") -or (Test-Path -LiteralPath "$root\TopoKurgu.lnk") -or (Test-Path -LiteralPath $reg)) {throw 'Uninstall incomplete'}
    if ((Get-FileHash -LiteralPath $document).Hash -ne $hash) {throw 'Project changed during uninstall'}
    Write-Output 'OK uninstall retained the sample student file'
    # Remove only the known temporary test copy and its now-empty unique directory.
    [IO.File]::Delete($document)
    if (!(Get-ChildItem -LiteralPath $root -Force)) {[IO.Directory]::Delete($root,$false)}
} finally {
    if ($script:active) { Invoke-SetupTrial $script:active '/x' 'Cleanup' }
}
