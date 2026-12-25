# TopoKurgu 1.5.1 — Kullanım Kılavuzu

TopoKurgu; ağ topolojisi kurma, cihaz yapılandırma (GUI ve IOS benzeri CLI), paket simülasyonu ve otomatik değerlendirme yapan bir masaüstü eğitim uygulamasıdır.

## 1. Kurulum

1. Windows x64 üzerinde `TopoKurgu-1.5.1-win-x64` klasörünün tamamını kopyalayın ve `TopoKurgu.exe` dosyasını çalıştırın. .NET masaüstü çalışma zamanı klasöre dahildir.
2. `Ctrl+S` ile bir `.nsim` dosyası kaydedin. Kayıt geçici bir dosyaya yazılıp tamamlandığında hedef güncellenir. Bozuk bir proje açılırsa açık çalışma korunur.
3. Bir projeyi doğrudan açmak için PowerShell'de yayın klasöründen `.\TopoKurgu.exe ".\IPv6-Servisler.nsim"` komutunu çalıştırın. Dosya ilişkilendirmesi gerekmez.
4. Çalışma alanından şablonlara dönmek için **Dosya → Başlangıç Merkezi ve şablonlar** seçeneğini kullanın.

### Windows Installer ile kurulum

Taşınabilir klasör yerine `TopoKurgu-1.5.1-win-x64.msi` paketini açabilirsiniz. Windows Installer uygulamayı mevcut kullanıcı için `%LOCALAPPDATA%\Programs\TopoKurgu` dizinine kurar ve Başlat menüsüne kısayol ekler. Taşınabilir sürümünüz ayrı kalır. Paketteki örnek dosyayı kendi klasörünüze farklı adla kaydedin.

Windows'un **Birlikte aç** listesine TopoKurgu eklemek için ilk kurulumu paket klasöründe `msiexec.exe /i TopoKurgu-1.5.1-win-x64.msi ASSOCIATE=1` ile başlatın. Bu seçenek mevcut varsayılan uygulamayı değiştirmez. Yeni MSI sürümüne geçerken TopoKurgu'yu kapatın ve bu seçeneği istiyorsanız yine belirtin. Kaldırmak için Windows Ayarlar → Uygulamalar → Yüklü uygulamalar altında TopoKurgu'yu seçin. Projeler, tercihler, kurtarma kopyaları ve SQL kitaplığı kişisel verilerinizdir.

### İsteğe bağlı SQL Express kitaplığı

**Dosya → SQL Express kitaplığı** yerel `.\SQLEXPRESS` örneğine Windows hesabınızla bağlanır. Çalışma alanında **Yeni sürüm kaydet** projenin ayrı bir kopyasını ekler. İlk kayıtta `NetSimStudioDb` veritabanı ve `dbo.NetSimProjectVersions` tablosu oluşturulur. Bu işlem için oluşturma yetkisi gerekir. Kaydedilen her sürüm tüm topolojiyi içerir. Veritabanına erişebilen kişilerin okuyabileceği bu kopyalarda yalnızca eğitim verisi kullanın.

Başlangıç Merkezi veya çalışma alanından bir satır seçip **Seçili sürümü aç** düğmesine basın. `Ctrl+S` her zaman dosyaya kaydeder. Kitaplığa sürüm ekleseniz bile açık dosyadaki kaydedilmemiş değişiklikler için kapanışta uyarı alırsınız. SQL Express kurulu değilse veya erişilemiyorsa kitaplığı kapatıp `.nsim` ile çalışmaya devam edebilirsiniz.

## 2. Başlangıç Merkezi

- **Boş Topoloji:** boş tuval.
- **Proje Dosyası Aç:** mevcut bir `.nsim` dosyası.
- **Başlangıç Şablonları:** LAB-01 … LAB-09 (bkz. Bölüm 10); kartlarda topoloji önizlemesi, zorluk ve cihaz sayısı görünür. Her lab 100 puanlık otomatik değerlendirme kurallarıyla gelir.
- **Son Projeler:** son açılan/kaydedilen 8 proje (`%LOCALAPPDATA%\NetSimStudio\recent.txt`); **Projeyi Aç** ile doğrudan açılır.
- **Kampüs Örneği** merkez, DMZ ve şube olmak üzere üç alanda 18 cihaz açar. HQ-PC-01 üzerinden `ping 192.168.10.11` çalıştırın veya web tarayıcısına `http://portal.lab` yazın.
- **Yapılandırma Al** bir IOS metin dosyasını seçtiğiniz modele ait yeni bir cihaza aktarır. Uygulanamayan satırlar varsa uygulama uyarır. Topolojiyi saklamak için projeyi kaydedin.
- `Ctrl+K` ile şablonlarda ve son projelerde arama yapın. Örneğin `LAB-07` yazın. Tek şablon eşleşiyorsa `Enter` ile açın. `Esc` aramayı temizler. Çalışma alanında `F8` ile sonucu görüntüleyin. Sol menüdeki **Kılavuz** bu belgeyi açar.

### Otomatik kayıt, kurtarma ve önceki sürümler

1. Projeyi değiştirdiğinizde başlıkta yıldız görünür. TopoKurgu her 15 saniyede bir değişiklikleri kontrol eder. İçerik değiştiyse ayrı bir kurtarma kopyası yazar. Durum çubuğunda son kayıt saati görünür. Asıl dosyayı güncellemek için `Ctrl+S` kullanın.
2. Beklenmedik kapanıştan sonra uygulamayı dosya seçmeden başlatın. Kurtarma penceresinde proje adına, kayıt zamanına ve cihaz sayısına bakın. **Kopya olarak aç** ile çalışmanızı geri alın. **Vazgeç** kopyayı korur. Sonradan **Dosya → Proje kurtar** ile de ulaşabilirsiniz.
3. Kurtarılan çalışma ayrı bir belge olarak açılır. `Ctrl+S` ile hedef dosyayı seçin. Mevcut dosyanın üzerine yazmak istiyorsanız aynı adı seçip değiştirmeyi onaylayın. Açılan kurtarma kaydı yeni oturumda güvenceye alındığında geçmişe taşınır.
4. **Dosya → Önceki sürümler** açık projenin eski kayıtlarını gösterir. Başlangıç Merkezi'ndeki **Önceki sürümler** tüm projeleri listeler. İstediğiniz satırı seçip **Kopya olarak aç** düğmesine basın. Aynı dosya değiştirildiğinde önceki içerik saklanır. Proje kimliği başına en fazla 20 geçmiş kaydı tutulur.

Kayıtlar Windows kullanıcı profilinde `%LOCALAPPDATA%\NetSimStudio\Recovery` ve `Versions` klasörlerindedir. Çalışan oturumlar kurtarma listesinde görünmez. En yeni kopya bozuksa önceki sağlam kopya sunulur. Elle kayıt veya kaydetmeden kapatmayı onaylama, o oturumun geçici kopyalarını temizler. Son başarılı otomatik kayıttan sonraki işlemler kesintide kaybolabilir. Önemli çalışmalarınızı ayrıca bir .nsim dosyasına kaydedin.

## 3. Çalışma Alanı ve Tuval

**Mantıksal** (`Ctrl+1`) ve **Fiziksel** (`Ctrl+2`) görünümleri aynı cihaz ve bağlantıları gösterir. `Ctrl+0` mantıksal topolojiyi ekrana sığdırır. `Ctrl+Shift+P` geçerli görünümün baskı önizlemesini açar.

- Mantıksal tuvale `F6` ile odaklanın. Ok tuşlarıyla cihazlar arasında gezinin. `Enter` seçilen cihazı açar. `Shift` ve ok tuşları seçimi 10 piksel taşır.
- **Düzen → Cihaz kümeleri** (`Ctrl+G`) içinde bir ad girin, henüz bir kümeye ait olmayan en az iki cihazı işaretleyin ve **Kümeyi uygula** düğmesine basın. Mevcut kümeyi seçerek üyelerini değiştirebilir veya **Kümeyi çöz** ile ayırabilirsiniz. Bir üyeyi sürüklediğinizde veya klavyeyle taşıdığınızda küme birlikte hareket eder. `Ctrl+Z` ve `Ctrl+Y` ile işlemi geri alın veya yineleyin. Kümeler projeyle kaydedilir.
- **Görünüm → Koyu tema** (`Ctrl+Shift+D`) açık pencerelerin ve sonradan açılan ekranların temasını değiştirir. **Görünüm → Dil** altından Türkçe veya English seçin. İngilizce görünümden dönmek için **View → Language → Türkçe** kullanın. Tercihler `%LOCALAPPDATA%\NetSimStudio\preferences.json` dosyasına kaydedilir. Windows sistem iletişim kutuları işletim sisteminin ayarlarını kullanır.
- Uygulama başlangıçtaki Windows ölçeğine göre yerleşir. Ölçeği değiştirdiğinizde uygulamayı yeniden açın. Dar pencerede olay listesi için simülasyon panelini aşağı kaydırın. İngilizce görünümde F1 hızlı başlangıç kılavuzunu açar. F8 sonuçları, rapor geçmişi, PDF ve CSV çıktıları seçilen dili kullanır. Proje ve cihaz adları, kullanıcı notları, komutlar ve bazı simülasyon iletileri özgün dilinde kalır.

Fiziksel görünümde soldaki envanterden modele tıklayarak cihaz ekleyin. Cihazlar 42U kabinlere otomatik yerleşir. Üstteki oklar kabinler arasında geçiş yapar. Portun üzerine geldiğinizde sol altta port adı ve varsa bağlı cihaz görünür. Envanterde bir dağıtım paneli veya güç birimi seçerek kabindeki konumunu görebilirsiniz. Kablo türünü seçip iki cihazın boş portlarını sırayla seçin. Sağ tık kablo aracını bırakır. Seçilen cihazın güç durumunu **Güç** düğmesiyle değiştirebilirsiniz.

| İşlem | Nasıl |
| :--- | :--- |
| Cihaz ekle | Alt paletteki **Ağ Cihazları** / **Uç Cihazlar** sekmesinden cihazı mantıksal tuvale sürükleyin veya önce cihaza, sonra tuvale tıklayın |
| Kablo çek | **Bağlantılar** sekmesinden kablo tipi → ilk cihaz → port menüsü → ikinci cihaz → port menüsü |
| Otomatik kablo | **Bağlantılar → Otomatik** (şimşek) → iki cihaza tıklayın; kablo tipi (düz/çapraz, fiber, seri) ve ilk boş portlar kendiliğinden seçilir |
| Bilgi balonu | **Seç** ya da **İncele** aracındayken fareyi cihazın üzerinde bekletin: portlar, IP'ler, bağlı uçlar, bağlantı durumu, rota sayısı |
| Inspect | Sol şeritteki büyüteç → cihaza tıklayın: yönlendirme, ARP, MAC, VLAN, CDP, DHCP tabloları (CLI `show` çıktılarıyla aynı) |
| Not / Alan | Sol şeritteki not aracı → tuvale tıklayıp metni yazın. Alan aracı → dikdörtgeni sürükleyip etiket verin (ör. `HQ LAN 10.10.1.0/24`). Çift tıklayınca düzenlenir, **Sil** aracıyla silinir, projeyle kaydedilir |
| Taşı | Sol araç şeridindeki **Seç** (ok) aracıyla sürükleyin |
| Sil | Sol şeritteki **Sil** (çöp kutusu) aracı ya da cihazı seçip `Delete` (bağlı kablolar da silinir) |
| Zoom / kaydırma | Fare tekerleği ya da üst araç çubuğundaki **Yakınlaştır / Uzaklaştır / %100**; kaydırma için orta tuş ya da boş alanda sürükleme |
| Aracı bırak | Sağ tık |
| Cihazı yapılandır | Cihaza çift tıklayın |
| Geri al / Yinele | `Ctrl+Z` / `Ctrl+Y` (en fazla 50 adım) |

Üst araç çubuğunda dosya işlemleri, geri al/yinele, yakınlaştırma, **Doğrula**, **Sonuç Kontrolü**, **IP Planner** ve **VLSM** düğmeleri bulunur; sağ üstteki **Gerçek Zamanlı / Simülasyon** anahtarı modu değiştirir. Alt durum çubuğu cihaz/bağlantı sayısını, modu ve yakınlaştırma oranını gösterir.

Kablo üzerindeki port noktalarının rengi bağlantı durumunu gösterir: yeşil = Up, turuncu = uyarı (ör. Native VLAN uyuşmazlığı), kırmızı = Down (yanlış kablo, kapalı port, eksik clock rate…).

**PDU Listesi:** Her Basit PDU senaryosu listede kalır. Listeyi `Ctrl+3` ile gizleyip açabilirsiniz. **İşlemler** menüsüne veya bir satıra sağ tıklayarak komutlara ulaşabilirsiniz. **Gönder** (ya da satıra çift tıklama) seçili senaryoyu yeniden gönderir; **Tümünü Gönder** tüm senaryoları en eskiden başlayarak tekrar çalıştırır (yapılandırmayı değiştirdikten sonra hızlı kontrol için). **Sil** / **Temizle** senaryoları kaldırır.

**Kısayollar:** `Ctrl+N/O/S` (Yeni/Aç/Kaydet), `Ctrl+Shift+S` (Farklı Kaydet), `Ctrl+P` (IP ve VLAN Planlayıcı), `Ctrl+L` (VLSM Planlayıcı), `F7` (Topolojiyi Doğrula), `F8` (Sonuç Kontrolü).

## 4. Router / Switch / Firewall Yapılandırması

Cihaza çift tıklayınca yapılandırma penceresi açılır.

- **Fiziksel** sekmesinde cihaz adı, güç ve port bağlantıları görünür. **Öznitelikler** sekmesi arayüz adreslerini listeler.

- **Yapılandırma:** Solda GLOBAL / ROUTING / SWITCHING / INTERFACE ağacı bulunur. Yaptığınız her değişikliğin IOS karşılığı alttaki "Eşdeğer IOS Komutları" konsolunda görünür.
- **CLI:** IOS benzeri komut satırı. Komutlar kısaltılabilir (`conf t`, `int g0/0`, `sh ip int br`); yukarı/aşağı ok tuşlarıyla komut geçmişinde gezinebilirsiniz. `?` yazıp `Enter` tuşuna basınca bulunduğunuz moddaki komutlar, `show ?` ile cihazın `show` komutları listelenir.
- **Çalışan Yapılandırma:** Cihazın güncel yapılandırması.

GUI ile CLI aynı modeli değiştirir; bir taraftaki değişiklik diğerinde de görünür.

**Sıfırla** onaydan sonra cihazı yeniden başlatır.

**NVRAM kuralı:** **NVRAM'e Kaydet** butonu ya da `copy running-config startup-config` (`write`) yapılandırmayı kaydeder. `reload` komutu kaydedilmemiş değişiklikleri siler ve startup-config'i geri yükler.

### L3 anahtar ve yedek yollar

L3 anahtarda **Yapılandırma → Genel → VLAN arayüzleri** bölümünden yönlendirmeyi açın. VLAN numarasını yazıp **Arayüzü aç** düğmesine basın. Port durumunu etkinleştirip ağ geçidi IP adresini ve maskeyi girin. Her VLAN için bu adımları tekrarlayın. İstemcilerin ağ geçidi olarak kendi VLAN arayüzlerini kullanın. VLAN veritabanında kayıt ve trafiği taşıyan etkin bir üye port gerekir.

CLI'da `ip routing`, `interface vlan 10`, `ip address 10.0.1.1 255.255.255.0` ve `no shutdown` kullanabilirsiniz. **İncele → STP** veya `show spanning-tree vlan 10` ile kökü ve port rollerini izleyin. Halkada iletim yapan bağlantıyı kapatınca yedek portun durumunu tekrar kontrol edin.

### IPv4 NAT ve PAT denemesi

LAB-03 üzerinde R1'e aşağıdaki komutları girin. DHCP'yi yapılandırıp PC1 ve PC2'ye adres verin. İki bilgisayardan da `http://192.168.20.20` sayfasını açın. R1 üzerinde `show ip nat translations` ile aynı dış IP adresindeki farklı portları karşılaştırın.

```text
enable
configure terminal
interface g0/0
 ip nat inside
 exit
interface g0/1
 ip nat outside
 exit
access-list 10 permit 192.168.10.0 0.0.0.255
ip nat inside source list 10 interface g0/1 overload
ip nat inside source static tcp 192.168.10.10 80 interface g0/1 8080
end
show ip nat translations
```

Son kuralı denemek için SRV-CORE üzerinde HTTP'yi açın. SRV-WEB tarayıcısında `http://192.168.20.1:8080` adresi SRV-CORE üzerindeki 80 portuna gider. `clear ip nat translation *` geçici eşlemeleri temizler. Statik kuralı kaldırmak için genel yapılandırma modunda aynı komutun başına `no` ekleyin.

### CLI komut özeti

| Mod | Komutlar |
| :--- | :--- |
| `>` / `#` | `enable`, `disable`, `configure terminal`, `show running-config`, `show startup-config`, `show ip interface brief`, `show ip route`, `show interfaces [<ad>]`, `show interfaces trunk`, `show vlan [brief]`, `show arp`, `show access-lists`, `show ip protocols`, `show ip dhcp binding`, `show ip dhcp pool`, `show mac address-table`, `show cdp neighbors`, `ping`, `traceroute`, `copy running-config startup-config`, `write`, `reload` |
| `(config)#` | `hostname`, `interface <ad>` (alt arayüz: `int g0/0.10`), `interface range fa0/1-3,fa0/5`, `ip route <ağ> <maske> <next-hop \| çıkış-arayüzü> [AD]`, `no ip route …`, `vlan <id>`, `no vlan <id>`, `access-list <1-199> permit\|deny …`, `ip access-list extended <ad>`, `router rip`, `router ospf <id>`, `no router rip\|ospf <id>`, `ip dhcp pool <ad>`, `ip dhcp excluded-address <ilk> [son]`, `do <exec komutu>` |
| `(config-if)#` | `description <metin>`, `ip address <ip> <maske>`, `no ip address`, `shutdown`, `no shutdown`, `clock rate <bps>`, `encapsulation dot1Q <vlan>`, `speed auto\|10\|100\|1000`, `duplex full\|half\|auto`, `switchport mode access\|trunk`, `switchport access vlan <id>`, `switchport trunk native vlan <id>`, `switchport trunk allowed vlan <liste\|all>` (ör. `10,20-30`), `switchport trunk allowed vlan add\|remove <liste>`, `no switchport …`, `ip access-group <ad> in\|out`, `ip helper-address <dhcp-sunucusu>` |
| `(config-router)#` | RIP: `version 2`, `network <ağ>` (sınıflı ağa çevrilir), `no auto-summary`. OSPF: `network <ağ> <wildcard> area <no>`. İkisinde de `no network …` |
| `(dhcp-config)#` | `network <ağ> <maske>`, `default-router <ip>`, `dns-server <ip>` |
| `(config-vlan)#` | `name <ad>` |
| `(config-ext-nacl)#` | `permit\|deny <ip\|tcp\|udp\|icmp> <kaynak> <hedef> [eq <port>]`, `no permit …` |

### Gelişmiş RIP ve OSPF

**Yapılandırma → Yönlendirme** bölümünde RIP veya OSPF seçin. Ağları satır satır girip **Uygula** düğmesine basın. Tüm satırları silip uygulamak ilgili süreci kapatır. `show ip protocols` ayarları, `show ip route` öğrenilen yolları gösterir. Değişikliklerin cihaz yeniden başlatıldığında korunması için **NVRAM'e Kaydet** veya `write` kullanın.

| Ayar | Deneme |
|---|---|
| RIP v2 | `network 10.0.0.0` sınıflı ağdaki arayüzleri seçer. `auto-summary` sınıf sınırını geçen duyuruyu özetler. `no auto-summary` özgün öneki korur. En fazla 15 atlama desteklenir. |
| Pasif arayüzler | `passive-interface g0/0` ile RIP duyurusunu durdurun. Güncellemeler alınmaya devam eder. OSPF bu arayüzde komşu kurmaz, bağlı ağı diğer arayüzlerden duyurur. Tüm mevcut arayüzler için `passive-interface default`, bir istisna için `no passive-interface s0/0/0` kullanın. |
| Varsayılan rota | `default-information originate` etkin bir çıkışa bağlı statik varsayılan rotayı duyurur. OSPF için `default-information originate always` seçeneği varsayılan rota olmadan da duyurur. |
| OSPF kimliği ve maliyeti | Her yönlendiriciye farklı bir `router-id` verin. Örneğin `router-id 1.1.1.1` ve `auto-cost reference-bandwidth 1000` girin. Maliyet referans hızının arayüz hızına oranından hesaplanır. Arayüz modundaki `ip ospf cost 12` bu değeri ezer. `no ip ospf cost` veya formda 0 ile otomatiğe dönün. |

**Çok alanlı OSPF denemesi** için LAB-07'de R1 ve R2 üzerinde `router ospf 1` girin. İki tarafta da seri hattı `network 172.16.0.0 0.0.0.3 area 0` ile omurgaya bağlayın. R1'de `network 10.10.1.0 0.0.0.255 area 1`, R2'de `network 10.10.2.0 0.0.0.255 area 2` kullanın. `show ip ospf neighbor` ile komşuyu, `show ip route` ile `O IA` satırlarını bulun. PC1'den PC2'ye ping çalışır. LAB-07 tek alanı puanladığı için bu deneyde iki LAN alanı puan getirmez.

### Grafik ACL editörü

1. LAB-03 üzerinde R1'i açın. **Yapılandırma → Erişim listeleri** altında `WEB` adını yazın ve **Liste oluştur** düğmesine basın. 1–99 numaralı listeler yalnız kaynak adresiyle çalışır. 100–199 ve adlandırılmış listeler genişletilmiştir.
2. `permit ip any any` kuralını **Ekle** ile oluşturun. Kararı `deny`, protokolü `tcp`, portu `80` yapıp yeniden **Ekle** düğmesine basın. İki kuralı da tabloda göreceksiniz.
3. GigabitEthernet0/0 ve `in` seçip **Bağla** düğmesine basın. SRV-CORE üzerinden SRV-WEB'in 192.168.20.20 adresine HTTP erişimini deneyin. Engelleme kuralını **Yukarı** ile ilk sıraya taşıyın ve tekrar deneyin. **Ayır** bağlantıyı kaldırır. **Güncelle** seçili kuralı değiştirir.
4. `show access-lists` ile sıra ve içeriği karşılaştırın. Bir yönde tek liste geçerlidir. **Bağla** o yöndeki önceki listeyi değiştirir.

**Router DHCP ve relay:** `ip dhcp pool` ile router da DHCP sunucusu olur. İstemci başka bir ağdaysa, istemci tarafındaki router arayüzüne `ip helper-address <sunucu-ip>` yazın; DHCP yayını sunucuya iletilir ve havuz istemcinin ağına göre seçilir (sunucu veya router olabilir).

ACL adresleri `any`, `host A.B.C.D` ya da `ağ wildcard` (ör. `10.30.1.0 0.0.0.255`) biçiminde yazılır. Port olarak sayı ya da `www`, `https`, `domain`, `telnet` kullanılabilir. Satırlar sırayla değerlendirilir ve ilk eşleşen satır karar verir; hiçbir satır eşleşmezse paket düşürülür (*implicit deny*). Out-ACL yalnızca router'dan geçen trafiğe uygulanır.

## 5. Bilgisayar, dizüstü, yazıcı ve sunucu

Ağ yazıcısı IP adresi atanabilen ve ping ile sınanabilen bir uç cihazdır. Ağ Servisleri bölümünde Yazıcı ile iş gönderin. Yazıcının aynı ekranında Sıradakini işle düğmesi ilk işi tamamlar.

- **IP Yapılandırması:** Statik ya da DHCP. Ayar kartının yanında Komut İstemi açık durur; komutları aynı ekrandan deneyebilirsiniz. **DHCP**'ye her tıklayışta adres yeniden istenir (DHCP'nin dört adımı: Discover → Offer → Request → Ack).
- **Komut İstemi:** `ipconfig`, `ipconfig /all`, `ipconfig /renew`, `ping <ip|ad>`, `tracert <ip|ad>`, `arp -a`, `nslookup <ad>`, `telnet <ip|ad> [port]` (TCP portu açık mı/ACL engelliyor mu), `help`.
- **Terminal → Konsol kablosu** için PC'nin RS232 portunu cihazın Console portuna bağlayın. Ağ adresi gerekmez.
- **Terminal → Uzak terminal** ile proje içindeki IPv4 adresine oturum açın. Aşağıdaki adımlar erişim ve rol ayarlarını gösterir.
- **Web Tarayıcı:** Adresi ya da alan adını yazıp **Git**'ya basın. Önce DNS çözümlenir, ardından HTTP GET gönderilir.
- **Paket Oluştur** ile ICMP isteği gönderebilirsiniz. **Metin Editörü** pencere açıkken not tutar. **Programlama** sekmesi PC komutlarını satır satır çalıştırır.
- **Servisler** sunucularda DHCP sayfasıyla açılır.
  - **HTTP:** sayfa içeriği.
  - **DHCP:** havuz ekle/kaydet/sil ve kiralanan adresler tablosu. Start IP + Max Users alt ağın dışına taşamaz.
  - **DNS:** A ve CNAME kayıtları.

### Uzak terminal denemesi

LAB-03 içinde R1'de **Yapılandırma → Uzak terminal** sayfasına gidin. Bir deneme kullanıcısı ve yalnız bu proje için bir parola girin. **Erişimi uygula** ile açın. Varsayılan izleyici yalnız `show` ve `sh` komutlarını çalıştırabilir. **Yapılandırmaya izin ver** seçilirse yönetici oturumu açılır. Parolayı değiştirmeden aynı kullanıcıyı güncellemek için parola alanını boş bırakın.

SRV-CORE üzerinde **Masaüstü → Terminal → Uzak terminal** açın. Hedefe `192.168.10.1` girin, deneme hesabıyla bağlanın ve `show ip interface brief` çalıştırın. `logout` ile çıkın. R1 üzerinde `show terminal` erişim durumunu verir. **Erişimi kapat** veya genel yapılandırmada `no remote-terminal` hesabı kaldırır. `write` kullanıcı ayarlarını da NVRAM'e kaydeder.

Bu özellik TCP 23 üzerinden proje içi erişimi ve yetkileri modeller. Her komutta bağlantı yeniden sınanır. Yönlendirici, güvenlik duvarı ve yönlendirmesi açık L3 anahtar hedef olabilir. Gerçek ağ bağlantısı açılmaz. Gerçek parolanızı kullanmayın.

### TCP bağlantılarını sınama

**Sunucu → Servisler → HTTP → Ek TCP portları** alanına örneğin `1433, 8080` yazıp **Portları uygula** düğmesine basın. Alanı boş kaydetmek ek dinleyicileri kaldırır. Bu portlar yalnız bağlantı denemesine yanıt verir. HTTP 80 ve 443, FTP 21, e-posta 25 ve 110 portlarını ilgili servis anahtarları yönetir. Yazıcı 9100 portunu kullanır.

İstemcide `telnet 192.168.20.20 8080` komutunu çalıştırın. Simülasyonda açık port için SYN, SYN-ACK ve ACK görünür. Kapalı port RST ile reddeder. ACL düşürmesinde zaman aşımı ve ilgili kural adı gösterilir. HTTP, FTP, posta ve yazdırma işlemlerinde TCP bağlantısı kurulunca uygulama verisi gönderilir.

## 6. Gerçek Zamanlı ve Simülasyon Modu

- **Gerçek Zamanlı:** PDU aracıyla (kaynak → hedef) gönderilen ping anında sonuçlanır.
- **Simülasyon:** Ping, Komut İstemi, Web Tarayıcı ve DHCP trafiği sağ paneldeki Olay Listesi'e yüklenir ve şu kontrollerle izlenir:
  - **Yakala / İleri:** bir adım ileri.
  - **Geri:** bir adım geri.
  - **Oynat:** otomatik oynatma; hız sürgüsüyle ayarlanır.
  - **Sıfırla:** başa dön.
- **Filtreler:** ARP, ICMP, DHCP, DNS, HTTP, TCP.
- **PDU Bilgisi:** Olay Listesi'te bir olaya çift tıklayın. Giriş ve çıkış katmanları L7'den L1'e kadar gösterilir; cihazın çalışmadığı katmanlar gridir (switch L2'ye, router L3'e kadar çalışır). Katman kartına veya **Önceki Katman** ve **Sonraki Katman** düğmelerine tıklayarak ilgili katmanı iki sütunda vurgulayın. Üstteki oklarla olaylar arasında geçebilirsiniz. Altta cihazın aldığı kararlar sıralanır. Gelen ve giden PDU sekmelerinde olay ve katman ayrıntıları bulunur. HEX alanı modellenen Ethernet başlığını gösterir. Giden olay, cihazın girişteki çerçeve veya paketle eşleşen ilk gönderimidir.

## 7. IP ve VLAN Planlayıcı (`Ctrl+P`)

Tabloda CIDR, cihaz, alt ağ adı veya VLAN arayın. Üye sayısının üzerinde bekleyerek cihaz adlarını görebilirsiniz. Durum filtresiyle çakışmaları inceleyin. **Alt Ağ Ekle** boş bir yönlendirici portuna yeni bloğun ilk kullanılabilir adresini önerir. **Otomatik IP Ata** adresi olmayan uç cihazlar için öneri oluşturur.

**Çakışmaları Bul** yinelenen IP adreslerini ve kesişen ağ bloklarını gösterir. **Düzeltme önerilerini hazırla** sabit IP kullanan PC ve dizüstü cihazlar için boş adresler seçer. Kesişen blokları VLSM ile yeniden planlayabilirsiniz. Değişiklikleri **Önerilen Atamalar** sekmesinde inceleyip **Topolojiye Uygula** ile onaylayın. **CSV** mevcut ağ tablosunu dışa aktarır.

## 8. VLSM Planlayıcı (`Ctrl+L`, bonus)

Ana ağı (ör. `192.168.10.0/24`) ve her alt ağın ad ile host sayısını girin, **Hesapla**'ya basın. Alt ağlar büyükten küçüğe, adres sınırlarına hizalı olarak ayrılır. Ağ, maske, ilk/son host ve broadcast adresleri listelenir. Sonuç CSV olarak dışa aktarılabilir.

## 9. Sonuç Kontrolü (`F8`)

- Değerlendirme arka planda çalışır. Proje değişince önceki rapor ve dışa aktarma seçenekleri temizlenir. Güncel sonuçlar için yeniden `F8` tuşuna basın.
- Üstte tamamlanma yüzdesi, puan ile **Tüm Testleri Çalıştır**, **CSV** ve **PDF** butonları vardır.
- **Assessment Checklist:** kategorilere ayrılmış kurallar (✔ geçti / ✘ kaldı). Bir kurala tıklayınca detay ve çözüm önerisi görünür; çift tıklayınca hedef cihaz açılır.
- **Ping matrisi** aynı adres ailesindeki uç cihazları iki yönde sınar. İki protokol de varsa sağ alttaki listeden IPv4 ve IPv6 arasında geçiş yapın. CSV ve PDF her iki matrisi içerir. Bir cihazda her aileden ilk geçerli adres hedef alınır.
- **Rota puanları** için F8 en uzun öneki ve yönetim mesafesini dikkate alır. Bağlantı çalışsa da dersin istediği rota kaynağı seçilmediyse o kural puan getirmez. Mevcut dosyalardaki kurallar korunur. Güncel kuralları almak için Başlangıç Merkezi’nden yeni bir laboratuvar açın.
- **Tanılama:** Yanlış kablo, kapalı port, eksik clock rate, eksik rota, VLAN ve native VLAN uyuşmazlığı, eksik gateway ve IP çakışması otomatik tespit edilir. **Jump to Device →** ilgili cihazın penceresini açar.
- **PDF**, Windows'un "Microsoft Print to PDF" yazıcısıyla üretilir. Bu yazıcı yoksa Windows Özellikleri'nden etkinleştirin ya da CSV kullanın.

### Eğitmen araçları ve ödevler

1. Öğrenciye vermek istediğiniz başlangıç topolojisini açın. **Eğitmen → Ödev ve kurallar** veya `Ctrl+Shift+E` ile ödeve ad verin.
2. Açıklama, cihaz, denetim ve puan girin. Etkin alanlara arayüz, hedef ve beklenen sonucu yazın. Örneğin LAB-03'te R1'in GigabitEthernet0/0 bağlantısına 40, SRV-CORE'dan SRV-WEB'e TCP 80 erişimine 60 puan verebilirsiniz.
3. **Kural ekle** yeni satır oluşturur. **Güncelle** seçili satırı değiştirir. **Kuralı sil** yalnız düzenleme taslağını etkiler. Toplam 100 puan olunca **Ödevi uygula** ile projeye aktarın. Öğretmen dosyanızı `Ctrl+S` ile kaydedin.
4. **Öğrenci kopyası** için kullanılmayan bir .nsim dosya adı seçin. Yeni proje kimliği oluşturulur. Eski raporlar, çözüm ipuçları ve uzak terminal hesapları çıkarılır. Topoloji, mevcut cihaz ayarları, servis verileri ve puanlama kuralları korunur. Paylaşmadan önce içeriği gözden geçirin. Bu dosya bir sınav güvenliği sistemi değildir.
5. **F8 → Geçmişe ekle** ile sonuçları ve tanılamayı saklayın. **Eğitmen → Geçmiş raporlar** ile eski puanları ve kural ayrıntılarını açın. Geçmiş projeyle kaydedilir. SQL'den açtığınız bir proje için kaynak sürüm kimliği de rapora alınır. Raporu içeren yeni bir SQL sürümü veya .nsim kaydı oluşturun.

## 10. Laboratuvarlar

| Lab | Görev | Doğrulama |
| :--- | :--- | :--- |
| **LAB-01** Temel Yıldız LAN | PC2'nin çapraz kablosunu düz kabloyla değiştirin; PC3 = `192.168.1.12`, SRV1 = `192.168.1.50` | Link Up, IP'ler, PC1→SRV1 ve PC3→PC2 ping |
| **LAB-02** Statik Yönlendirme | R1 `Se0/0/0`: `no shutdown`, `clock rate 64000`; her iki router'a karşı LAN'a statik rota | Serial Up, iki rota, PC1→PC2 ping TTL=62 |
| **LAB-03** DHCP ve DNS | SRV-CORE: DHCP havuzu (Start `.50`, 50 kullanıcı, gateway `.1`, DNS `.10`), DNS `portal.lab → 192.168.20.20`; PC'lerde DHCP | Servisler, PC adresleri, DNS çözümleme, PC1→portal.lab |
| **LAB-04** VLAN ve Router-on-a-Stick | VLAN 10/20/99; Fa0/1 → 10, Fa0/2 → 20; trunk'lar native 99, izinli `10,20,99`; R1 `g0/0.10` ve `g0/0.20` (`encapsulation dot1Q` + `.1` adresleri) | Port VLAN'ları, trunk'lar, PC1→PC3, PC1→PC4 TTL=63 |
| **LAB-05** Şube, DMZ, ACL | R-BR: `ip route 0.0.0.0 0.0.0.0 10.30.0.1`; FW1'de ACL: Web (80/443) herkese, DB (1433) yalnız `10.30.1.0/24`'e; `int g1/2` → `ip access-group <ad> out` | Varsayılan rota, TCP erişimleri, Branch→DB'nin ACL ile engellenmesi |
| **LAB-06** RIP v2 | R1 ve R2 üzerinde `router rip`, `version 2`, `network 10.0.0.0` ve `network 172.16.0.0` komutlarını uygulayın. | Her RIP rotası 30, her ping yönü 20 puan |
| **LAB-07** OSPF | Her iki yönlendiricide `router ospf 1` altında seri hattı `network 172.16.0.0 0.0.0.3 area 0` ile duyurun. Yerel ağ için R1'de `network 10.10.1.0 0.0.0.255 area 0`, R2'de `network 10.10.2.0 0.0.0.255 area 0` kullanın. | Her arayüzün alanı 5, her OSPF rotası 20, her ping yönü 20 puan |
| **LAB-08** DHCP relay | R2 üzerinde `ip dhcp pool LAN1`, `network 10.10.1.0 255.255.255.0` ve `default-router 10.10.1.1` uygulayın. R1'in `g0/0` arayüzüne `ip helper-address 172.16.0.2` girin. PC1'de `ipconfig /renew` çalıştırın. | Havuz 20, yardımcı adresi 25, R2 kira kaydı 30, ping 25 puan |
| **LAB-09** IPv6 | PC1'e `2001:db8:1::10/64` ve ağ geçidi `2001:db8:1::1` atayın. PC2'de `2001:db8:2::10/64` ve ağ geçidi `2001:db8:2::1` kullanın. | Her uçta doğru adres, önek ve ağ geçidi 25, her ICMPv6 yönü 25 puan |

LAB-06, LAB-07 ve LAB-08 aynı hazır seri hattı kullanır. Önceki denemelerin ayarları yeni şablona taşınmaz. Yönlendiricide yapılandırmaya geçmek için `enable` ve `conf t` kullanın. Sonuçları görmek için `end` ve `show ip route` veya `show ip dhcp binding` çalıştırın.

## IPv6 ve Servisler örneği

Başlangıç merkezinde **IPv6 ve Servisler** seçeneğini açın. HQ-PC-01 cihazının masaüstünden aşağıdaki işlemleri deneyin. Sunucu DNS-Server-01 için adres olarak `172.16.10.20`, `servis.lab` veya `2001:db8:30::20` kullanılabilir. Deneme hesapları `demo` ve `ogrenci` için parola `netsim`. Yalnızca deneme verileri kullanın. Dosyalar, iletiler ve günlükler proje dosyasında saklanır.

| Özellik | Deneme |
|---|---|
| IPv6 | Komut İstemi'nde `ping 2001:db8:30::20` ve `tracert 2001:db8:50::13` çalıştırın. |
| DNS ve HTTP | `nslookup -type=AAAA servis.lab` ile adresi sorgulayın. Web Tarayıcı'da `http://[2001:db8:30::10]/` açın. |
| FTP ve TFTP | **Ağ Servisleri** menüsünden protokolü seçin. `ornek.txt` indirin. FTP yazma yetkisi demo hesabında açık. TFTP aynı sanal depoya kimlik doğrulaması olmadan erişir. |
| E-posta | demo hesabından `ogrenci@lab.local` adresine gönderin. Kullanıcıyı ogrenci olarak değiştirip **Gelen kutusu** düğmesine basın. |
| AAA | **Ağ Servisleri** altında kullanıcı ve parolayı doğrulayın. Sunucuda AAA ekranındaki kayıtları yenileyin. |
| SYSLOG | Günlük metni gönderin. Sunucuda SYSLOG bölümünde **Yenile** seçin. |
| NTP | Sunucuda UTC farkını saniye cinsinden belirleyin. İstemcide **Saati eşitle** ve ardından Komut İstemi'nde `time` kullanın. |
| Çevirmeli Ağ | `555` numarası ve demo hesabıyla bağlanın. Verilen PPP sunucu adresini ping ile sınayın. Bağlantıyı kesince sanal portlar kaldırılır. |
| Kablosuz ağ | Branch-Laptop üzerinde **Ağ Servisleri → Kablosuz** seçin. Ağı kesip `TopoKurgu-Lab` ağına `netsim` anahtarıyla bağlanın. Erişim noktasında SSID ayarları **Genel → Ayarlar** altındadır. |
| Yazıcı | **Ağ Servisleri → Yazıcı** ile `192.168.10.12` adresine bir iş gönderin. Branch-Printer üzerinde kuyruğu açın. |

**Yeni ağlarda** sunucu servislerini Servisler sekmesinde ayrı ayrı açın. FTP, EMAIL, PPP ve AAA hesapları sunucuda ortaktır. TFTP ve FTP yalnızca sanal metin dosyalarıyla çalışır.

**IPv6 yapılandırması** için Statik seçip örneğin `2001:db8:10::1/64` girin ve **IPv6 Uygula** düğmesine basın. Aynı VLAN'da otomatik adresleme için /64 duyuran yönlendirici gerekir. İstemcide Otomatik seçin veya `ipconfig /renew6` kullanın. Atanmamış seçimi adresi kaldırır. Yönlendiricide IPv6 Rotaları bölümü ve `ipv6 route ::/0 2001:db8:10::1`, `show ipv6 route`, `show ipv6 interface brief` komutları kullanılabilir. IPv4 için yönlendirici arayüzünde DHCP seçin veya `ip address dhcp` çalıştırın.

**Kabin** ekranında Şebeke elektrik kesintisini başlatır veya sonlandırır. +5 dk akü doluluğunu yüke göre ilerletir. UPS, Kabin PDU, Cat6 veya fiber paneli seçip Güç düğmesine basarak durumunu değiştirin. Panel kesintisi yalnız ilgili türdeki kabinler arası bağlantıları etkiler. Modelde UPS kapasitesi 3000 VA ve 30000 VA-dakikadır.

## 11. Bilinen Sınırlamalar

- STP, anahtarlar arasındaki doğrudan bağlantılarda VLAN başına ağacı anında hesaplar. BPDU paketleri ve geçiş süreleri modellenmez. RIP ve OSPF komşuları aynı L2 ağı paylaşmalıdır. OSPF cihaz başına bir süreç ve sayısal alan kimlikleri kullanır. Alanlar arası yollar alan 0 üzerinden hesaplanır. Sanal bağlantılar ve ayrıntılı LSA alışverişi modellenmez. EIGRP ve protokol zamanlayıcıları yoktur.
- TCP bağlantı kurulumu ve port yanıtları modellenir. Akış kontrolü, yeniden iletim, TLS ve oturum kapatma adımları yoktur. 443 yalnızca bağlantı testi sunar.
- NAT modeli IPv4 TCP ve UDP için dış arayüzde PAT ve statik TCP port eşlemesi sağlar. ICMP, DHCP ve IPv6 çevrilmez. Dinamik tablo bellekte en fazla 4096 kayıt tutar ve topoloji sıfırlanınca temizlenir.
- `enable secret`, `line`, `banner`, `interface loopback`, adlandırılmış standart ACL ve VTP komutları yoktur. Uzak erişim **Uzak terminal** sayfasından ayarlanır.
- Web Tarayıcı HTML'i biçimlendirmeden, düz metin olarak gösterir.
- IPv6 statik yönlendirme ve SLAAC kullanır. DHCPv6, IPv6 ACL ve dinamik IPv6 rotaları yoktur. AAAA kayıtları IPv4 DNS üzerinden sorgulanır. Servislerde IPv6 için doğrudan adres girin.
- Kablosuz model SSID, anahtar ve VLAN denetler. Radyo yayılımını hesaplamaz. PPP bağlantısı aranan sunucuya noktadan noktaya erişim sağlar.
- AAA yerel deneme hesapları ile yetki ve oturum kaydı tutar. E-posta aynı sunucudaki hesaplar arasında taşınır. Tüm işlemler proje içinde kalır.
- "Tümünü Gönder" Simülasyon modunda yalnızca son senaryoyu adım adım oynatır; diğerlerinin sonucu doğrudan listeye yazılır.

## 12. Sorun Giderme

- Beklenmeyen bir hata oluşursa uygulama kapanmaz; ayrıntılar `%LOCALAPPDATA%\NetSimStudio\crash.log` dosyasına yazılır.
- Topoloji değiştikten sonra ARP/MAC tabloları otomatik temizlenir. Elle temizlemek için: Araçlar → **ARP/MAC Tablolarını Temizle**.
