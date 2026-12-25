# TopoKurgu'nun tüm denetimleri. Biri başarısız olursa çıkış kodu 1 olur.
#   powershell -ExecutionPolicy Bypass -File test.ps1              kod, arayüz ve güvenlik denetimleri
#   powershell -ExecutionPolicy Bypass -File test.ps1 -Release     ayrıca dist içindeki yayın paketi
#   powershell -ExecutionPolicy Bypass -File test.ps1 -Installer   ayrıca geçici ürün kimliğiyle kur, yükselt, kaldır
param([switch]$Release, [switch]$Installer)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path ([IO.Path]::GetTempPath()) "NetSim-test-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory $out
$script:failed = @()
function Write-Result([string]$name, [bool]$ok, [string]$detail) {
    if (!$ok) { $script:failed += $name }
    Write-Host ("{0}  {1,-26} {2}" -f $(if ($ok) { 'GEÇTİ' } else { 'KALDI' }), $name, $detail) -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
}

# UI.Checks çözüm dosyasında değildir; ayrıca derlenmezse eski kod sınanır.
# --no-incremental: yedekten eski tarihiyle geri yüklenen dosyalar da derlensin.
foreach ($project in 'NetSim.sln', 'tests\NetSim.UI.Checks') {
    $log = & dotnet build (Join-Path $root $project) -c Release -v q --nologo -warnaserror --no-incremental
    Write-Result "Derleme $project" ($LASTEXITCODE -eq 0) ''
    if ($LASTEXITCODE -ne 0) { $log | Select-String 'error' | Select-Object -First 20; exit 1 }
}

# Birbirinden bağımsız denetimler aynı anda çalışır.
$ui = Join-Path $root 'tests\NetSim.UI.Checks\bin\Release\net10.0-windows\NetSim.UI.Checks.exe'
$flows = @("`"$out\akislar`"", '--recovery')
$sql = Get-Service 'MSSQL$SQLEXPRESS' -ErrorAction SilentlyContinue
if ($sql -and $sql.Status -eq 'Running') { $flows += '--sql' } else { Write-Host 'ATLANDI  SQL Express çalışmıyor' -ForegroundColor Yellow }
$pdf = @(Get-CimInstance Win32_Printer -Filter "Name='Microsoft Print to PDF'" -ErrorAction SilentlyContinue).Count -gt 0
if ($pdf) { $flows += '--pdf' } else { Write-Host 'ATLANDI  Microsoft Print to PDF yok' -ForegroundColor Yellow }
$jobs = @(
    @{ Name = 'Çekirdek testleri'; File = 'dotnet'; Args = @('test', "`"$root\tests\NetSim.Core.Tests`"", '-c', 'Release', '--no-build', '--nologo') }
    @{ Name = 'Arayüz akışları'; File = $ui; Args = $flows }
    @{ Name = 'Dil'; File = $ui; Args = @("`"$out\dil`"", '--language') }
    @{ Name = 'Görünüm'; File = $ui; Args = @("`"$out\gorunum`"", '--appearance') }
    @{ Name = 'Görünüm 96 DPI'; File = $ui; Args = @("`"$out\gorunum96`"", '--appearance', '--windows96') }
    @{ Name = 'Rastgele kullanım'; File = $ui; Args = @("`"$out\rastgele`"", '--monkey', (Get-Random -Maximum 100000), 40) }
    @{ Name = 'Güvenlik açığı taraması'; File = 'dotnet'; Args = @('list', "`"$root\NetSim.sln`"", 'package', '--vulnerable', '--include-transitive', '--format', 'json') }
)
for ($n = 0; $n -lt $jobs.Count; $n++) {
    $job = $jobs[$n]
    $job.Log = "$out\$n.log"
    $job.Process = Start-Process $job.File -ArgumentList $job.Args -PassThru -WindowStyle Hidden -RedirectStandardOutput $job.Log -RedirectStandardError "$out\$n.err"
    $null = $job.Process.Handle # tutulmazsa ExitCode okunamaz
}
foreach ($job in $jobs) {
    if (!$job.Process.WaitForExit(300000)) { $job.Process.Kill(); Write-Result $job.Name $false '5 dakikada bitmedi'; continue }
    $job.Process.WaitForExit()
    $text = Get-Content -LiteralPath $job.Log -Raw -Encoding UTF8
    $ok = $job.Process.ExitCode -eq 0
    if ($job.Name -like 'Güvenlik*' -and $ok) { $ok = $text -notmatch '"vulnerabilities"' }
    Write-Result $job.Name $ok ("{0:0} sn" -f ($job.Process.ExitTime - $job.Process.StartTime).TotalSeconds)
    if (!$ok) { ($text -split "`r?`n") + (Get-Content -LiteralPath ($job.Log -replace 'log$', 'err') -Encoding UTF8) | Where-Object { $_ } | Select-Object -Last 25 }
}

if ($Release) {
    $version = ([xml](Get-Content "$root\src\NetSim.UI\NetSim.UI.csproj" -Raw)).SelectSingleNode('//Version').InnerText
    $name = "TopoKurgu-$version-win-x64"
    $dist = Join-Path $root 'dist'
    $exe = "$dist\$name\TopoKurgu.exe"
    $newest = Get-ChildItem "$root\src" -Recurse -File | Where-Object FullName -notmatch '\\(bin|obj)\\' | Sort-Object LastWriteTime | Select-Object -Last 1
    $fresh = (Test-Path $exe) -and (Get-Item "$dist\$name\TopoKurgu.dll").LastWriteTime -ge $newest.LastWriteTime
    Write-Result 'Paket güncel' $fresh $(if ($fresh) { $version } else { "$($newest.Name) paketten yeni; packaging\New-Release.ps1 çalıştırın" })
    if ($fresh) {
        $bad = @(Get-Content "$dist\$name.sha256" | Where-Object { $hash, $file = $_ -split '  '; (Get-FileHash "$dist\$file").Hash -ne $hash })
        Write-Result 'Paket özetleri' ($bad.Count -eq 0) ($bad -join ', ')
        $app = Start-Process $exe -ArgumentList "`"$dist\$name\IPv6-Servisler.nsim`"" -PassThru
        $null = $app.Handle
        for ($n = 0; $n -lt 120 -and !$app.HasExited -and $app.MainWindowTitle -notlike '*.nsim*'; $n++) { Start-Sleep -Milliseconds 250; $app.Refresh() }
        $title = $app.MainWindowTitle
        $null = $app.CloseMainWindow()
        $closed = $app.WaitForExit(10000)
        if (!$closed) { $app.Kill() }
        Write-Result 'Paket açılıp kapanıyor' ($closed -and $app.ExitCode -eq 0 -and $title -like '*IPv6-Servisler.nsim*') $title
    }
}

if ($Installer) {
    $log = & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\packaging\Test-Installer.ps1" 2>&1
    Write-Result 'Kur, yükselt, kaldır' ($LASTEXITCODE -eq 0) ''
    if ($LASTEXITCODE -ne 0) { $log | Select-Object -Last 25 }
}

if ($script:failed) { Write-Host "`nBaşarısız: $($script:failed -join ', ')`nGünlükler: $out" -ForegroundColor Red; exit 1 }
Remove-Item -LiteralPath $out -Recurse -Force
Write-Host "`nTüm denetimler geçti." -ForegroundColor Green
