# NetSim.UI.csproj içindeki sürüm için dist klasörünü, ZIP'i, MSI'ı ve SHA-256 özetlerini üretir.
# Aynı sürüm zaten varsa -Force olmadan üzerine yazmaz.
param([switch]$Force)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$root\src\NetSim.UI\NetSim.UI.csproj" -Raw)).SelectSingleNode('//Version').InnerText
$name = "TopoKurgu-$version-win-x64"
$target = "$root\dist\$name"
$old = @($target, "$target.zip", "$target.msi", "$target.sha256") | Where-Object { Test-Path -LiteralPath $_ }
if ($old -and !$Force) { throw "$name zaten var. Sürümü artırın veya -Force kullanın." }
$old | ForEach-Object { Remove-Item -LiteralPath $_ -Recurse -Force }

& dotnet publish "$root\src\NetSim.UI" -c Release -r win-x64 --self-contained true -o $target -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Yayın derlemesi başarısız.' }
# Sırayla: ZIP ve MSI aynı dosyaları kilitler.
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($target, "$target.zip", 'Optimal', $true)
$null = & "$PSScriptRoot\New-Installer.ps1" -Version $version
'msi', 'zip' | ForEach-Object { "$((Get-FileHash "$target.$_").Hash)  $name.$_" } | Set-Content "$target.sha256" -Encoding ascii
Get-Item "$target.*" | Select-Object Name, Length
