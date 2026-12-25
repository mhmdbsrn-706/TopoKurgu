# TopoKurgu test raporu

## 1.5.1

25 Aralık 2026. Uygulamanın adı **TopoKurgu** oldu. Aşağıdaki sürümler önceki adları taşır.

- `test.ps1 -Release` içindeki tüm denetimler geçti.
- NetSim Studio 1.4.0 kurulumu TopoKurgu 1.5.1'e yükseltildi. Eski exe kaldırıldı, öğrenci dosyası korundu, kaldırma geçti.

## 1.5.0

25 Aralık 2026. Uygulamanın adı NetSim Studio'dan **Agtopya**'ya değişti. Aşağıdaki eski sürümler önceki adı taşır.

- `test.ps1 -Release` içindeki tüm denetimler geçti.
- NetSim Studio 1.4.0 kurulumu Agtopya 1.5.0'a yükseltildi. Eski exe kaldırıldı, öğrenci dosyası korundu, kaldırma geçti.
- Proje biçimi, veri klasörü ve SQL veritabanı adı değişmedi.

## 1.4.2

25 Aralık 2026. [test.ps1](../test.ps1) tüm denetimleri tek komutla çalıştırır. **177 çekirdek testi geçti.**

| Deneme | Sonuç |
|---|---|
| [Rastgele CLI oturumları](../tests/NetSim.Core.Tests/CliFuzzTests.cs) | Her komuttan sonra proje kaydedilebilmeli, `write` ve `reload` yapılandırmayı aynen geri getirmeli. Üç hata bulundu ve düzeltildi: boşluklu VLAN adları ilk kelimeye kısalıyordu; yönlendirmesi kapalı L3 anahtarda RIP, OSPF ve ACL ayarları siliniyordu; 1–99 numarayla açılan genişletilmiş ACL eksik kaydediliyordu. |
| [Bozuk dosyalar](../tests/NetSim.Core.Tests/CorruptFileTests.cs) | Tek alanı bozulan proje ya reddedildi ya da açıldıktan sonra değerlendirme ve kayıt hatasız çalıştı. |
| [Rastgele arayüz kullanımı](../tests/NetSim.UI.Checks/MonkeyChecks.cs) | Altı oturumda 2.200'den fazla adımda istisna veya kaydedilemeyen proje çıkmadı. |
| SQL Express ve PDF | Geçici tablo, erişilemeyen örnek ve PDF akışları geçti. |
| MSI | 1.4.0 kurulumu, 1.4.2'ye yükseltme ve kaldırma ayrı ürün kimliğiyle geçti. Öğrenci dosyası korundu. |

Dağıtım paketleri kod imzası taşımıyor. Temiz Windows kurulumu ve fiziksel %150 ekran ölçeği sınanmadı.

## 1.4.1

25 Aralık 2026 tarihinde **171 çekirdek testi geçti. Başarısız veya atlanan test yok.** Windows Forms akışları, dil ve ölçek denetimleri ayrıca geçti.

| Deneme | Sonuç |
|---|---|
| [Port menüsünden kablo çekme](../tests/NetSim.UI.Checks/CanvasChecks.cs) | Menü kapanırken yok edildiği için port seçimi `ObjectDisposedException` ile kayboluyordu. Hata menü öğesine tıklayan yeni denetimle üretildi, düzeltildi ve denetim geçti. |
| [CLI](../tests/NetSim.Core.Tests/Phase4Tests.cs) | `?`, `interface range`, `description`, `show interfaces`, `show vlan` ve trunk listesinde aralık, `add` ve `remove` eklendi. NVRAM sonrası korunma sınandı. |

SQL Express ve PDF akışları bu sürümde yeniden çalıştırılmadı. MSI paketi üretildi ancak kurulumu denenmedi.

## 1.4.0

21 Aralık 2026 tarihinde Release derlemesi 0 hata ve 0 uyarıyla tamamlandı. **166 çekirdek testi geçti. Başarısız veya atlanan test yok.** [TRX sonuçları](../tests/NetSim.Core.Tests/TestResults/release-1.4.trx) 92 cihaz ve 7.656 ping içeren ölçek testini de kapsıyor.

## 8. aşama

| Deneme | Sonuç |
|---|---|
| Koyu tema | Başlangıç Merkezi ve çalışma alanından tema değişimi, açık cihaz pencerelerinin güncellenmesi, sonradan oluşturulan kontroller, menüler, tablolar, fiziksel kabin ve PDU katmanları sınandı. Dar pencerede araç çubuğu, kabin envanteri ve olay panelinin kaydırılması düzeltildi. |
| Türkçe ve İngilizce | [Dil kaynağı](../src/NetSim.UI/Theme/en.json) üzerinden başlıklar, menüler, seçim listeleri, alanlar ve uyarılar çevrildi. İngilizce şablon araması LAB-07'yi buldu. Dil geçişi sırasında kullanıcı tarafından girilen ACL adı değişmedi. Bazı motor mesajları, ders içerikleri ve dışa aktarımlar özgün dilini korur. Sistem pencereleri Windows temasını ve dilini kullanır. |
| Tercihler | Bozuk JSON ile başlatma, tema ve dili değiştirme, dosyayı yeniden okuma, açık temaya dönme ve yeni bir pencerede tercihi kullanma geçti. Testler ayrı bir tercih dosyası kullandı. |
| Boyutlandırma | [Görünüm testleri](../tests/NetSim.UI.Checks/AppearanceChecks.cs) 17 görünümü üç boyutta açtı. Pencere ve yazı boyutu, düğme yüksekliği, açık kalan zeminler, tablo renkleri ve dar pencere kontrolleri sınandı. Windows 96 DPI uyumluluk modunda aynı 17 görünüm ayrıca geçti. Fiziksel ekranın ölçeği değiştirilmedi. |
| Önceki akışlar | 120 DPI'daki 44 görüntülü [arayüz deneyi](../tests/NetSim.UI.Checks/Program.cs) geçti. SQL Express geçici tabloları, erişilemeyen SQL örneği, yerel dosya, PDF, otomatik kayıt, kurtarma, sürüm geçmişi, protokoller, hizmetler ve eğitmen araçları tekrar sınandı. |

### Görüntü kanıtları

%100 sütununda Windows'un 96 DPI uyumluluk modu, %125 sütununda sistemin 120 DPI oturumu kullanıldı. %150 sütununda uygulama ölçüleri ve yazı tipleri 144 DPI için hesaplandı. Windows'un gerçek %150 modunda ayrıca kontrol gerekiyor.

| Ekran | %100 | %125 | %150 benzetimi |
|---|---|---|---|
| Başlangıç Merkezi | [96 DPI](ekranlar/1.4-96-home.png) | [120 DPI](ekranlar/1.4-120-home.png) | [144 DPI](ekranlar/1.4-144-home.png) |
| Dar çalışma alanı | [96 DPI](ekranlar/1.4-96-workspace.png) | [120 DPI](ekranlar/1.4-120-workspace.png) | [144 DPI](ekranlar/1.4-144-workspace.png) |
| Fiziksel kabin | [96 DPI](ekranlar/1.4-96-rack.png) | [120 DPI](ekranlar/1.4-120-rack.png) | [144 DPI](ekranlar/1.4-144-rack.png) |
| Simülasyon | [96 DPI](ekranlar/1.4-96-sim.png) | [120 DPI](ekranlar/1.4-120-sim.png) | [144 DPI](ekranlar/1.4-144-sim.png) |
| ACL ve yönlendirici | [96 DPI](ekranlar/1.4-96-router.png) | [120 DPI](ekranlar/1.4-120-router.png) | [144 DPI](ekranlar/1.4-144-router.png) |
| PC masaüstü | [96 DPI](ekranlar/1.4-96-desktop.png) | [120 DPI](ekranlar/1.4-120-desktop.png) | [144 DPI](ekranlar/1.4-144-desktop.png) |
| Sunucu | [96 DPI](ekranlar/1.4-96-services.png) | [120 DPI](ekranlar/1.4-120-services.png) | [144 DPI](ekranlar/1.4-144-services.png) |
| Sonuç kontrolü | [96 DPI](ekranlar/1.4-96-report.png) | [120 DPI](ekranlar/1.4-120-report.png) | [144 DPI](ekranlar/1.4-144-report.png) |
| IP ve VLAN | [96 DPI](ekranlar/1.4-96-planner.png) | [120 DPI](ekranlar/1.4-120-planner.png) | [144 DPI](ekranlar/1.4-144-planner.png) |
| Ödev | [96 DPI](ekranlar/1.4-96-lesson.png) | [120 DPI](ekranlar/1.4-120-lesson.png) | [144 DPI](ekranlar/1.4-144-lesson.png) |
| İnceleme | [96 DPI](ekranlar/1.4-96-inspect.png) | [120 DPI](ekranlar/1.4-120-inspect.png) | [144 DPI](ekranlar/1.4-144-inspect.png) |
| PDU | [96 DPI](ekranlar/1.4-96-pdu.png) | [120 DPI](ekranlar/1.4-120-pdu.png) | [144 DPI](ekranlar/1.4-144-pdu.png) |
| VLSM | [96 DPI](ekranlar/1.4-96-vlsm.png) | [120 DPI](ekranlar/1.4-120-vlsm.png) | [144 DPI](ekranlar/1.4-144-vlsm.png) |
| Geçmiş | [96 DPI](ekranlar/1.4-96-history.png) | [120 DPI](ekranlar/1.4-120-history.png) | [144 DPI](ekranlar/1.4-144-history.png) |
| Kurtarma | [96 DPI](ekranlar/1.4-96-recovery.png) | [120 DPI](ekranlar/1.4-120-recovery.png) | [144 DPI](ekranlar/1.4-144-recovery.png) |
| SQL Express | [96 DPI](ekranlar/1.4-96-library.png) | [120 DPI](ekranlar/1.4-120-library.png) | [144 DPI](ekranlar/1.4-144-library.png) |
| Kümeleme | [96 DPI](ekranlar/1.4-96-clusters.png) | [120 DPI](ekranlar/1.4-120-clusters.png) | [144 DPI](ekranlar/1.4-144-clusters.png) |

## 9. aşama

- Windows Installer ve ZIP için 317 dosya karşılaştırıldı. MSI yönetim kopyası Windows Installer ile çıkarıldı. Her iki paketteki dosyaların SHA-256 özetleri yayın diziniyle eşleşti. Paket özetleri ayrı kaydedildi.
- [Kurulum deneyi](../packaging/Test-Installer.ps1) yeni bir ürün kimliği, ayrı kullanıcı klasörü, geçici kısayol ve ayrı kayıt defteri yolu kullandı. 1.3.0 taşınabilir içeriğinden oluşturulan deneme MSI'ı kuruldu. İlk kurulumda ilişkilendirme kapalıydı. 1.4.0'a yükseltmede açıldı ve dosya açma komutu denetlendi. Kaldırma sonrası uygulama, kısayol ve deneme kaydı kalktı. Örnek öğrenci belgesinin özeti yükseltme ve kaldırma sonrasında değişmedi. Test sonunda deneme belgesi temizlendi.
- 1.4.0 çalıştırıldı. Başlangıç Merkezi ve kurtarma penceresi açıldı. 1.3.0 örneğiyle IPv4 ve IPv6 için ayrı ayrı 9 uç ve 72 deneme doğrulandı.
- **Açık kontroller** arasında SQL Express yüklü ve yüklü olmayan iki temiz Windows ortamında gerçek Başlat menüsü, Birlikte aç seçimi, yükseltme ve kaldırma var. Mevcut makinedeki deneme bu iki ortamın doğrulamasını kapsamıyor. Dağıtım paketleri kod imzası taşımıyor.

### Yeniden çalıştırma

```powershell
dotnet build NetSim.sln -c Release
dotnet test tests/NetSim.Core.Tests -c Release --logger "trx;LogFileName=release-1.4.trx"
dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/matrix14 --appearance
dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/windows96 --appearance --windows96
dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/final14 --sql --pdf --recovery
```

Paketleme için [New-Installer.ps1](../packaging/New-Installer.ps1) yayın klasörünü kullanır. Test-Installer.ps1 geçici test ürünlerini Windows Installer'a kaydeder ve kaldırır. Bu deneyi yalnızca 1.3.0 ve 1.4.0 yayın klasörlerinin bulunduğu Windows test oturumunda çalıştırın.

## 1.3.0 test arşivi

21 Aralık 2026 tarihinde Release derlemesi 0 hata ve 0 uyarıyla tamamlandı. **166 çekirdek testi geçti. Başarısız veya atlanan test yok.** 1.2 sürümüne göre altı yönlendirme, üç uzak terminal ve dört eğitmen testi eklendi. Windows Forms kontrolleri ayrıca çalıştı ve 120 DPI'da 44 görüntü üretti.

| Deneme | Gözlenen sonuç |
|---|---|
| [Grafik ACL](ekranlar/1.3-acl.png) | LAB-03'te TCP 80 bağlantısı izin kuralı ilk sıradayken açıldı. Engelleme kuralı yukarı taşınınca erişim kesildi. CLI çıktısı ve yeniden başlatma sonrası sıra doğrulandı. Arayüzden ayırınca erişim geri geldi. |
| [RIP v2](ekranlar/1.3-rip.png) | Pasif arayüz güncelleme aldı ve duyuru göndermedi. Sınıf sınırında /24 ağ /8 olarak duyuruldu. Özetlemeyi kapatınca /24 geri geldi. Etkin varsayılan çıkış kapandığında duyurusu kalktı. |
| [OSPF](ekranlar/1.3-ospf.png) | Referans hızı ve elle belirlenen arayüz maliyetiyle rota metrikleri sırasıyla 501 ve 13 oldu. Hatalı Router ID kaydedilmedi. Çakışan kimlik ve pasif seri arayüz komşuluğu engelledi. Koşullu ve sürekli varsayılan rota duyuruları ayrı denendi. |
| [Çok alanlı OSPF](../tests/NetSim.Core.Tests/AdvancedRoutingTests.cs) | Dört yönlendiriciyle 1 → 0 → 2 yolunda çift yönlü ping ve alanlar arası rota doğrulandı. Omurga bağlantısı kesilince komşu ve erişim kayboldu. İki yönlendiricili deneyde CLI üzerinde O IA görüldü. Alan 0 yerine 3 kullanıldığında geçiş oluşmadı. |
| [Uzak terminal ayarları](ekranlar/1.3-terminal-settings.png) ve [oturum](ekranlar/1.3-remote.png) | Kapalı erişim, yanlış parola ve izleyicinin yapılandırma girişimi reddedildi. Yönetici değişikliği yeniden yükleme ve dosyadan açma sonrasında korundu. Yetki iptalinde, ACL engelinde ve kopan bağlantıda sonraki komut çalışmadı. Deneyler simülatör içindeki IPv4 cihazlarında yapıldı. |
| [Ödev](ekranlar/1.3-assignment.png) ve [puanlama](ekranlar/1.3-graded.png) | 40 puanlık eksik ödev reddedildi. 60 puan eklenince 100 puanlık çalışma uygulandı. Öğrenci kopyası yeni kimlikle açıldı. İpuçları, geçmiş ve uzak terminal hesabı kopyaya geçmedi. |
| [Rapor geçmişi](ekranlar/1.3-history.png) | F8 sonucunu geçmişe ekleme ve eski sonucu koruma geçti. SQL Express'te geçici tabloya iki sürüm kaydedildi. Eski sürümden açılan çalışmanın raporu kaynak sürümle eşleşti. SQL erişilemediğinde dosya işlemleri sürdü. |
| [Klavye](ekranlar/1.3-keyboard.png), [küme](ekranlar/1.3-cluster.png) ve [koyu tuval](ekranlar/1.3-dark.png) | Arama, çoklu sonuç, Esc, LAB-07 açılışı ve F8 doğrulandı. [1140 × 670 pencerede](ekranlar/1.3-compact-workspace.png) cihaz seçimi, küme taşıma, geri alma, yineleme, çözme ve kalıcılık denendi. |
| Önceki işlevler | 92 cihaz ve 7.656 ping içeren ölçek testi geçti. Süreç kesintisi, kurtarma, sürüm geçmişi, IPv4 ve IPv6 PDF çıktısı, hizmetler ve dokuz laboratuvar yeniden sınandı. |
| Windows x64 dağıtımı | 1.3.0 uygulaması çalıştırıldı. Başlangıç Merkezi ve kurtarma penceresi açıldı. ZIP içindeki 316 dosyanın boyutu ve SHA-256 özeti yayın klasörüyle eşleşti. 1.2.0 paketindeki IPv6-Servisler.nsim ile her iki protokolde 9 uç ve 72 deneme elde edildi. |

Önceki LAB-07 testinde birbirinden kopuk iki alan 0 ağına alan 1 üzerinden geçiş bekleniyordu. [Güncellenen test](../tests/NetSim.Core.Tests/ExtendedLabTests.cs) bu geçişin engellendiğini, tüm ağlar alan 1'e alınınca erişimin geri geldiğini ve tek alan 0 dersinin tam puan vermediğini denetliyor.

### 1.3 deneylerini tekrarlama

```powershell
dotnet build NetSim.sln -c Release
dotnet test tests/NetSim.Core.Tests -c Release --logger "trx;LogFileName=release-1.3.trx"
dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/final13 --sql --pdf --recovery
```

[Arayüz kontrolleri](../tests/NetSim.UI.Checks/AdvancedChecks.cs), [tuval denemeleri](../tests/NetSim.UI.Checks/CanvasChecks.cs), [uzak terminal testleri](../tests/NetSim.Core.Tests/RemoteTerminalTests.cs) ve [ödev testleri](../tests/NetSim.Core.Tests/AssignmentTests.cs) kaynak kodda yer alıyor. Son komutun tüm seçenekleri için Windows, SQL Express ve Microsoft Print to PDF kullanıldı.

Bu çalışmada NuGet çevrim içi güvenlik duyurularına erişilemedi. Son derlemede yerel paket önbelleği kullanıldı. Yüzde 100 ve 150 ekran ölçeği, bütün uygulamada koyu tema, çok dil desteği ve temiz Windows kurulumu henüz doğrulanmadı.

## 1.2.0 test arşivi

20 Aralık 2026 tarihinde Release derlemesi 0 hata ve 0 uyarıyla tamamlandı. **153 çekirdek testi geçti. Başarısız veya atlanan test yok.** 1.1.0 sürümündeki 131 denemeye 8 kayıt, 5 anahtarlama, 6 TCP ve 3 NAT denemesi eklendi. Windows Forms kontrolleri ayrı çalıştırıldı.

| Deneme | Sonuç |
|---|---|
| [Otomatik kayıt](../tests/NetSim.Core.Tests/RecoveryTests.cs) | Ayrı süreçte LAB-01'e dizüstü bilgisayar eklendi. 15 saniyelik zamanlayıcı çalıştı. Aynı içerik tekrar yazılmadı. Dosya kilitliyken bir önceki kopya korundu. Kilit kalkınca kayıt sürdü. Üçüncü kayıttan sonra son iki kopya kaldı. |
| [Çökme sonrası kurtarma](ekranlar/1.2-recovery.png) | Test süreci 18. saniyede normal form kapanışını çalıştırmadan sonlandırıldı. Başlangıçta kopya önerildi. Vazgeçme kaydı korudu. Yeniden açılan projede altı cihaz ve eklenen dizüstü bulundu. İki etkin oturum, temiz çıkış ve bozuk son kopyadan yedeğe dönüş ayrıca geçti. |
| [Eski sürüme dönüş](ekranlar/1.2-versions.png) | LAB-08'in önceki hali ayrı açıldı. Ana dosya yeni adını korudu. Eski sürümü aynı hedefe açıkça kaydetme denemesinde yeni hal geçmişte kaldı. Proje kimliği filtresi ve 20 kayıt sınırı geçti. |
| [SVI](ekranlar/1.2-svi.png) ve [STP](ekranlar/1.2-stp.png) | [Anahtarlama testleri](../tests/NetSim.Core.Tests/SwitchingTests.cs) yönlendirme anahtarını, etkin VLAN üyeliğini, IPv6 ve NVRAM'i doğruladı. RIP ve OSPF komşuluğu VLAN ve trunk izinlerini izledi. Halkadaki yol kopunca yedek port iletime geçti. |
| [TCP](ekranlar/1.2-tcp.png) | [Bağlantı testlerinde](../tests/NetSim.Core.Tests/TcpTests.cs) açık portta SYN, SYN-ACK, ACK görüldü. Kapalı port RST gönderdi. ACL düşürmesinde RST gelmedi. HTTP IPv4 ve IPv6 üzerinde son ACK'ten sonra başladı. FTP, UDP ve eski LAB-05 kaydı doğrulandı. |
| [IPv4 NAT ve PAT](../tests/NetSim.Core.Tests/NatTests.cs) | İki istemcinin aynı dış adreste farklı portlar kullandığı ve doğru yanıtı aldığı doğrulandı. DNS geçişi, dinamik tablo temizliği ve 8080 → 80 yönlendirmesi geçti. İlk denemede yeniden başlatma sırasında atlanan NAT komutu düzeltildi. NVRAM ve dosyadan geri yükleme tekrar geçti. |
| [Windows arayüzü](../tests/NetSim.UI.Checks/Program.cs) | 120 DPI'da 32 görüntü kaydedildi. SQL Express geçici tablo, çevrimdışı kayıt, F8, CSV, PDF, IPv6 ve servis kontrolleri geçti. [Başlangıç Merkezi](ekranlar/1.2-home.png) dokuz şablon gösterdi. |
| Windows x64 paketi | Bağımsız 1.2.0 çalıştırıldı. ZIP içindeki 316 dosyanın uzunluğu ve SHA-256 özeti yayın klasörüyle eşleşti. 1.1.0 paketindeki IPv6-Servisler.nsim açıldı. F8 her iki protokol için 9 uç ve 72 deneme üretti. |

### Denemeleri tekrarlama

İlk iki komut .NET 10 SDK gerektirir. Üçüncü komut için Windows, SQL Express ve Microsoft Print to PDF kullanıldı. Yalnızca kurtarma akışını çalıştırmak için son satırdaki `--sql --pdf` yerine `--only-recovery` yazın.

```powershell
dotnet build NetSim.sln -c Release
dotnet test tests/NetSim.Core.Tests -c Release
dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/release12 --recovery --sql --pdf
```

Kesinti denemesi ayrı test sürecinde yapıldı. Fiziksel güç kaybı ve temiz makineye kurulum sınanmadı. [Kılavuz](KULLANIM_KILAVUZU.md) model sınırlarını, [yol haritası](TAM_SURUM_YOL_HARITASI.md) kalan aşamaları açıklar.

## 1.1.0 test arşivi

20 Aralık 2026 tarihinde Release derlemesi 0 hata ve 0 uyarıyla tamamlandı. **131 test geçti, başarısız veya atlanan test yok.** Başlangıçtaki 124 teste [yedi yeni deneme](../tests/NetSim.Core.Tests/ExtendedLabTests.cs) eklendi.

| Akış | Doğrulama |
|---|---|
| [Başlangıç Merkezi](ekranlar/1.1-home.png) | Dokuz laboratuvarın her biri koduyla bulundu. Başlangıç puanları 50'nin altındaydı. Her çözümde JSON dönüşü öncesi ve sonrası 100 puan alındı. |
| Rota seçimi | RIP ve OSPF ile öğrenilen yollarda yanlış eksik rota tanısı kalktı. Hat kesildiğinde uyarı geri geldi. Statik rotayla ping çalışsa bile RIP ve OSPF rota puanları verilmedi. |
| OSPF alanı | Farklı alanlardaki seri uçlar komşu olmadı. İki uç da alan 1 olunca erişim sağlandı fakat alan 0 hedefi nedeniyle toplam puan 90 oldu. |
| DHCP relay | Yardımcı adresi olmadan IP alınamadı. Doğru ayarlarda R2 kira kaydı ve PC1 bağlantısı doğrulandı. Elle atama veya eksik kayıt tam puan getirmedi. |
| [F8 ve IPv6](ekranlar/1.1-dual.png) | IPv6 tek başına çalıştı. Dönüş ağ geçidi kaldırıldığında ping başarısız oldu. İki protokollü örnekte IPv4 ile IPv6 birbirinden bağımsız sonuç verdi. |
| Windows Forms ve dışa aktarım | 120 DPI ayarında 27 görünüm alındı. SQL geçici tablo ve erişim hatası senaryoları geçti. [CSV](1.1-ornek.csv) iki matrisi içeriyor. [PDF](1.1-ornek.pdf) Windows PDF yazıcısıyla üretildi ve dosya başlığı denetlendi. |

Çekirdek testleri için `dotnet test tests/NetSim.Core.Tests -c Release` çalıştırın. SQL Express ve Microsoft Print to PDF bulunan bir Windows makinesinde arayüz denemeleri için `dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/release11 --sql --pdf` kullanın.

**Kapsam sınırı** — OSPF komşuluğu aynı alanı gerektirir. Çok alanlı OSPF, dinamik komşuluğun VLAN üzerinden doğrulanması ve çökme sonrası kurtarma [sonraki aşamalarda](TAM_SURUM_YOL_HARITASI.md) yer alır. Windows denemesi tek makinede yapıldı.

---

## 1.0.1 MVP test arşivi

**124 çekirdek testi geçti.** Başarısız veya atlanan test yok. İlk çalıştırmadaki 107 teste [17 MVP testi](../tests/NetSim.Core.Tests/MvpTests.cs) eklendi. Windows Forms denemeleri bu sayıya dahil değildir.

## MVP kabul denemeleri

| Deneme | Sonuç |
|---|---|
| [Beş laboratuvar](ekranlar/lab.png) | Her çözümde puan 100 oldu. JSON belgesine kaydedip geri yükleyince aynı puan alındı. |
| Dosya koruması | Eksik veya yinelenen alanlar, hatalı portlar ve IPv6 öneki reddedildi. Hatalı kayıt mevcut sürümü ve ayrı `.tmp` dosyasını korudu. Başarısız taşıma geçici dosyayı temizledi. |
| [SQL Express](ekranlar/library.png) | Yerel Express üzerinde geçici tablo açıldı. Windows Forms ile Türkçe isimli 18 cihazlık projenin iki sürümü kaydedildi. Eski sürüm seçilip açılınca JSON birebir aynıydı. Test kalıcı veritabanı oluşturmadı. |
| [SQL erişim hatası](ekranlar/offline.png) | Var olmayan yerel örnekle bağlantı hatası üretildi. Uyarıdan sonra `.nsim` kaydı ve geri yükleme başarılı oldu. Çalışan sistem hizmeti durdurulmadı. |
| [F8](ekranlar/report.png) | Şablon, değişiklik, yeniden çalıştırma ve pencereyi işlem sırasında kapatma denendi. Eski sonuç temizlendi. |
| Cihaz yerleştirme | Tuvalin sürükleme ve bırakma olaylarıyla laptop, tıklamayla PC eklendi. Yayımlanan LAB-01 ekranında fareyle yönlendirici bırakılınca R1 oluştu ve cihaz sayısı 5'ten 6'ya çıktı. |
| Düzenlemeler ve şablonlar | Boş geçmiş, geri alma, yineleme, kaydedilmiş içeriğe dönüş ve cihaz ayarının değişmesi ayrı ayrı denendi. Şablon seçimini iptal etmek mevcut projeyi korudu. Yeni proje geçmişi temizledi. |
| Windows x64 yayını | Release derlemesi 0 hata ve 0 uyarıyla bitti. Uygulama açıldı. ZIP içindeki 316 dosyanın boyutu ve SHA-256 özeti yayın klasöründeki karşılığıyla eşleşti. |

Windows Forms test programı gerçek mesaj döngüsünde ve denetimler arası iş parçacığı erişimi kontrolü açıkken çalıştırıldı. 120 DPI ayarında 26 görünüm kaydedildi. SQL dahil tekrarlamak için proje dizininde `dotnet run --project tests/NetSim.UI.Checks -c Release -- tests/NetSim.UI.Checks/bin/screens --sql` komutunu kullanın. SQL'siz çalıştırmak için sondaki `--sql` seçeneğini kaldırın.

## IPv6 ve servis kontrolleri

Yeni [motor testleri](../tests/NetSim.Core.Tests/ActiveFeatureTests.cs) ile [Windows Forms kontrolleri](../tests/NetSim.UI.Checks/Program.cs) ayrı çalıştırıldı. Arayüz kontrolleri 124 testin sayısına dahil değildir.

| Özellik | Doğrulanan sonuç |
|---|---|
| [IPv6](ekranlar/ipv6.png) | Statik adres ve SLAAC çalıştı. Yinelenen adres, yanlış önek, VLAN ayrımı, kopuk bağlantı ve eksik dönüş rotası sınandı. |
| Yönlendirme | Seri bağlantıda ICMPv6 ve atlama sınırı doğrulandı. NVRAM yüklenince kaydedilmiş adresler ve rota geri geldi. |
| DHCP, DNS ve HTTP | Yönlendirici DORA ile adres aldı. AAAA kaydı çözüldü ve IPv6 ile HTTP sayfası açıldı. |
| [FTP](ekranlar/svc-FTP.png) | İndirme, yükleme, listeleme ve salt okunur hesap denetimi geçti. |
| [TFTP](ekranlar/svc-TFTP.png) | Metin dosyası yüklendi ve geri alındı. Olmayan dosya reddedildi. |
| [SYSLOG](ekranlar/svc-SYSLOG.png) | İstemci mesajı sunucu günlüğüne yazıldı. |
| [AAA](ekranlar/svc-AAA.png) | Doğru parola kabul edildi. Yanlış parola reddedildi. |
| [NTP](ekranlar/svc-NTP.png) | İstemcinin simülasyon saati sunucuyla eşitlendi. |
| [SMTP ve POP3](ekranlar/mail.png) | İleti alıcının kutusuna ulaştı ve yeniden yüklenen projede okundu. Hatalı alıcı ve parola reddedildi. |
| [Çevirmeli ağ](ekranlar/dial.png) | PPP bağlantısı açıldı, paket ve HTTP aktarımı sınandı. Bağlantı kesilince erişim durdu. |
| [Kablosuz bağlantı](ekranlar/wifi.png) | Hatalı anahtar reddedildi, doğru anahtarla erişim sağlandı. Bağlantı kesilip yeniden kuruldu. |
| Yazıcı | İş kuyruğa girdi. Kapalı yazıcıya erişilemedi. |
| Kabin | Şebeke kesildiğinde akü yükü devraldı. Akü boşalınca, UPS veya PDU kapanınca ve Cat6 paneli ayrılınca erişim kesildi. Güç ve bağlantı geri geldiğinde ping çalıştı. |

Her yeni sunucu servisi ayrıca kapalıyken, açıkken ve yönlendirici kapatıldığında sınandı. Denemeler proje içinde gerçekleşti. Harici ağlara veya gerçek posta kutularına trafik gönderilmedi.

Arayüz kontrollerini Windows üzerinde `dotnet run --project tests/NetSim.UI.Checks -c Release` ile tekrarlayabilirsiniz.

**Ortam:** .NET 10, Windows 11, xUnit (`tests/NetSim.Core.Tests`).
**Çalıştırma:** `dotnet test tests/NetSim.Core.Tests`

## 1. Faz 6 Kabul Kriteri

| Kriter | Durum | Kanıt |
| :--- | :--- | :--- |
| 5 laboratuvar senaryosu geçer | ✔ | `LabScenarioTests.FiveLabs_UnsolvedScoreLow_SolvedScore100`: her lab başlangıçta %50'nin altında; çözüldükten sonra %100 puan alıyor ve High/Critical tanılama bırakmıyor. LAB-02/04/05 yalnızca CLI komutlarıyla çözülüyor. |
| Kritik çökme yok | ✔ | `EdgeCaseTests.Cli_GarbageInputInEveryModeNeverThrows`: 5 şablondaki her cihazda, her CLI modunda 60'tan fazla bozuk girdi istisnasız işleniyor. Ayrıca arayüzde yakalanmayan bir hata kaydediliyor ve uygulama açık kalıyor. |

## 2. Kapsam (test sınıfı → adet)

| Alan | Sınıf | Adet |
| :--- | :--- | ---: |
| IPv4 matematiği (maske, rezerve aralık, çakışma) | `IpMathTests` | 13 |
| Simülasyon: ARP, L2 flood/VLAN, LPM, TTL, ICMP hataları, switch döngüsü, serial clock | `SimulationTests` | 10 |
| Doğrulayıcı ve `.nsim` (gidiş-dönüş, bozuk dosya) | `ValidationAndDataTests` | 5 |
| Running-config üretimi | `ConfigRendererTests` | 2 |
| IP Planner, arayüz IP kuralları, VLAN listesi | `IpPlannerTests` | 7 |
| Simülasyon oynatma (adım, geri, filtre) | `SimulationPlaybackTests` | 3 |
| DHCP DORA, DNS (CNAME, NXDOMAIN, önbellek), HTTP, havuz kuralı | `ServicesTests` | 7 |
| IOS CLI, reload/NVRAM, PC Command Prompt | `CliTests` | 5 |
| OSI / PDU Information katmanları ve kararlar | `OsiTests` | 1 |
| Değerlendirme: eksik rota/VLAN tespiti, puanlama, CSV, kalıcılık | `AssessmentTests` | 6 |
| 5 lab, native VLAN/trunk hataları, ACL kararları, ACL CLI/reload, wildcard eşleştirme | `LabScenarioTests` | 10 |
| VLSM ayırma ve hata durumları | `VlsmTests` | 5 |
| Uç senaryolar: rota döngüsü, DHCP havuzu tükenmesi, bozuk girdi, kaydet/aç sonrası puan | `EdgeCaseTests` | 4 |
| IPv6, kabin ve ağ hizmetleri | `ActiveFeatureTests` | 20 |
| Dinamik yönlendirme | `DynamicRoutingTests` | 4 |
| Çalışma alanı | `WorkspaceTests` | 4 |
| Dosya koruması ve değerlendirme | `MvpTests` | 17 |
| Ölçek: 92 cihaz, 7.656 ping | `ScaleTests` | 1 |

## 3. Performans

Ölçüm `ScaleTests` ile yapıldı: 4 switch zinciri × 22 PC = 92 cihaz (sınır 100). Tam test paketi 88 × 87 = 7.656 ping çalıştırıyor.

| Sürüm | Süre |
| :--- | ---: |
| İyileştirme öncesi | 7.474 ms |
| İyileştirme sonrası | 1.684 ms (**4,4× hızlı**) |

İyileştirme: Simülasyon motoru her çerçeve iletiminde bağlantıları ve portları lineer olarak tarıyordu. Artık her işlem başında port → bağlantı ve port → cihaz indeksi kuruluyor; bağlantıların durumu da işlem boyunca önbellekte tutuluyor. Test 15 saniyelik bir üst sınırla korunuyor.

## 4. Arayüz Doğrulaması

Arayüz, formları gerçek WinForms kontrolleriyle süren bir test programıyla uçtan uca denendi. Ekran görüntüleri incelendi.

- **Faz 2:** Config ağacının tüm düğümleri açıldı; Serial clock rate ve port değişiklikleri IOS konsoluna yansıdı; Save NVRAM çalıştı.
- **Faz 3:** Simulation modunda ileri/geri adımlar, filtre ve Play denendi; zarflar tuvalde çizildi.
- **Faz 4:** Services ekranından DHCP havuzu ve DNS kaydı eklendi → PC DHCP ile adres aldı → `ping portal.lab` ve nslookup çalıştı → Web Browser **HTTP 200** döndü → PDU Information açıldı → R1 CLI'da hostname değiştirildi.
- **Faz 5:** Check Results ekranı açıldı; `Jump to Device` R2 penceresini açtı; PDF (`%PDF-1.7`) üretildi ve içeriği kontrol edildi.
- **Faz 6:** Yayınlanan `NetSimStudio.exe` başlatıldı ve Başlangıç Merkezi penceresi açıldı.

## 5. Test Edilmeyenler / Riskler

- SQL deneyinde yerel geçici tablo kullanıldı. Kalıcı veritabanının ilk kurulum yetkileri ve farklı kullanıcı hesapları ayrı bir ortamda denenmedi.
- Arayüz denemeleri tek Windows 11 makinesinde yapıldı. Farklı DPI ve ekran ölçüleri ek doğrulama gerektirir.
- PDF dışa aktarma, "Microsoft Print to PDF" yazıcısına bağımlı.
- Bilinen model sınırlamaları için kullanım kılavuzunun 11. bölümüne bakın.
