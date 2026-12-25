# TopoKurgu

> Önceki adları: NetSim Studio (1.4.2 ve öncesi) ve Agtopya (1.5.0). `.nsim` projeleri, `%LOCALAPPDATA%\NetSimStudio` veri klasörü ve `NetSimStudioDb` kitaplığı uyumluluk için aynı kaldı. MSI, kurulu eski sürümü yükseltir.

Packet Tracer tarzı ağ modelleme, simülasyon ve otomatik değerlendirme uygulaması (C# WinForms, .NET 10).

- Windows x64 için [TopoKurgu 1.5.1](dist/TopoKurgu-1.5.1-win-x64/TopoKurgu.exe) dosyasını yayın klasörünün içinden çalıştırın. .NET dahildir.
- Kurulum için [Windows Installer paketini](dist/TopoKurgu-1.5.1-win-x64.msi) kullanın. [Dosya özetleri](dist/TopoKurgu-1.5.1-win-x64.sha256) ve [kurulum seçenekleri](docs/KULLANIM_KILAVUZU.md) hazır.
- **Görünüm → Koyu tema** tüm uygulamanın temasını değiştirir. **Görünüm → Dil** ile Türkçe ve İngilizce arasında geçiş yapın. [English quick start](docs/QUICK_START.md)
- Başka bir bilgisayarda kullanmak için [taşınabilir ZIP paketinin](dist/TopoKurgu-1.5.1-win-x64.zip) tamamını bir klasöre çıkarın ve içindeki `TopoKurgu.exe` dosyasını açın.
- [Tam sürüm yol haritası](docs/TAM_SURUM_YOL_HARITASI.md) ve [1.5.1 test sonuçları](docs/TEST_RAPORU.md)
- Yönlendiriciden **Yapılandırma → Erişim listeleri**, **RIP**, **OSPF** ve **Uzak terminal** sayfalarına ulaşabilirsiniz. [Kılavuzdaki adımlarla](docs/KULLANIM_KILAVUZU.md) LAB-03 üzerinde ACL ve terminali, LAB-07 üzerinde çok alanlı OSPF'yi deneyin.
- `Ctrl+Shift+E` ile ödev hazırlayın. `F8` ile puanlayın ve raporu geçmişe ekleyin. `Ctrl+G` cihazları kümeler, `Ctrl+Shift+D` koyu temayı açar.
- Uygulama her 15 saniyede bir değişen projeyi kurtarma klasörüne yazar. **Dosya → Proje kurtar** ve **Dosya → Önceki sürümler** ile bağımsız kopya açabilirsiniz.
- L3 anahtar, VLAN başına STP, TCP bağlantı kurulumu ve IPv4 NAT/PAT için [kılavuzdaki denemeleri](docs/KULLANIM_KILAVUZU.md) kullanın.
- Başlangıç Merkezi'nde dokuz laboratuvar var. LAB-06–09 şablonlarında RIP, OSPF, DHCP relay ve IPv6 çalışın. F8 ile puanı ve protokole göre erişim matrislerini inceleyin.
- Projeleri `.nsim` dosyasına veya **Dosya → SQL Express kitaplığı** ile yerel sürüm arşivine kaydedin. SQL Express isteğe bağlıdır.
- **IPv6 ve Servisler** örneğinde HQ-PC-01 ile `ping 2001:db8:30::20` deneyin. [Yeni özellikleri kullanma](docs/KULLANIM_KILAVUZU.md)
- **Örnek ağ** için başlangıç ekranında **Kampüs Örneği** seçin. `Ctrl+1` mantıksal tuvali, `Ctrl+2` fiziksel kabinleri açar.
- Arayüz kontrollerini çalıştırmak için `dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/final141 --recovery` kullanın.
- **Derleme:** `dotnet build NetSim.sln`
- **Test:** `powershell -ExecutionPolicy Bypass -File test.ps1` derler, tüm çekirdek ve arayüz denetimlerini çalıştırır, bağımlılıkları bilinen güvenlik açıklarına karşı tarar. `-Release` yayın paketini, `-Installer` kurma, yükseltme ve kaldırmayı da sınar. Yalnız çekirdek için `dotnet test tests/NetSim.Core.Tests`
- **Sürüm paketi:** `powershell -ExecutionPolicy Bypass -File packaging/New-Release.ps1` klasörü, ZIP, MSI ve özet dosyasını `NetSim.UI.csproj` içindeki sürümle üretir.

| Proje | İçerik |
| :--- | :--- |
| `src/NetSim.Core` | Model, doğrulama, simülasyon motoru (ARP/L2/L3/ICMP/DHCP/DNS/HTTP/TCP/ACL), IOS CLI, değerlendirme, VLSM |
| `src/NetSim.Data` | `.nsim` JSON kaydetme/yükleme ve yerel SQL Express kitaplığı |
| `src/NetSim.UI` | WinForms arayüzü |
| `packaging` | Uygulama simgesi, MSI üretimi ve ayrı test kimliğiyle kurulum deneyi |
| `tests/NetSim.UI.Checks` | Windows Forms akışları ve isteğe bağlı SQL Express deneyi |
| `tests/NetSim.Core.Tests` | Çekirdek ve ağ hizmetleri için xUnit testleri |

Belgeler: [Kullanım Kılavuzu](docs/KULLANIM_KILAVUZU.md) · [Test Raporu](docs/TEST_RAPORU.md)
