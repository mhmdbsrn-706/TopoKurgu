# NetSim Studio tam sürüm yol haritası

**21 Aralık 2026 · 1.4.0** — İlk yedi aşamanın kabul deneyleri geçti. 8. aşamanın uygulama geliştirmesi ve 9. aşamanın paketleri hazır. Gerçek %150 ekran ölçeği ve iki temiz Windows kurulumu için doğrulama açık. [Test raporu](TEST_RAPORU.md) · [Kullanım kılavuzu](KULLANIM_KILAVUZU.md)

## Teslim durumu

- **3. aşama tamamlandı.** Her 15 saniyede bir değişiklik denetimi, oturum başına iki kurtarma kopyası, açılışta kullanıcı seçimi ve proje başına 20 sürüm uygulandı. Kurtarma ve geçmişten açma bağımsız belge oluşturur.
- **4. aşama tamamlandı.** L3 anahtarda IPv4 ve IPv6 SVI, VLAN ve trunk bağlantılarına bağlı RIP/OSPF komşuluğu ve doğrudan anahtar bağlantılarında VLAN başına STP eklendi. Ağacın yeniden hesabı anlıktır.
- **5. aşamanın kabul deneyleri geçti.** TCP açılışı, dinleme, RST ve ACL ayrımı, IPv4 TCP/UDP PAT ve statik TCP port eşlemesi çalışıyor. NAT kapsamı dış arayüz adresiyle sınırlı. ICMP çevirisi, TLS ve TCP yeniden iletimi kapsam dışı.
- **6. aşamanın kabul deneyleri geçti.** Grafik IPv4 ACL editöründeki sıra ve arayüz bağlantıları CLI ve NVRAM ile tutarlı. RIP v2 özetleme, pasif arayüz, varsayılan rota, OSPF maliyetleri ve 1 → 0 → 2 alan geçişi denendi. Uzak terminal simülasyon içinde çalışıyor. İzleyici ve yönetici izinleri ayrı sınandı.
- **7. aşamanın kabul deneyleri geçti.** 100 puanlık ödev, bağımsız öğrenci dosyası, F8 rapor geçmişi ve SQL kaynak sürümü ilişkisi çalışıyor. Öğrenci kopyası mevcut cihaz ve hizmet ayarlarını taşır.
- **8. aşama** — Kümeleme, klavye erişimi, açık ve koyu tema, Türkçe ve İngilizce arayüz, tercihlerin saklanması, dinamik pencereler ve ekran ölçeğine göre boyutlandırma eklendi. 17 görünüm üç ölçekte sınandı. 96 DPI uyumluluk modu ve mevcut 120 DPI oturumu geçti. 144 DPI boyut ve yazı tipi benzetimi geçti. Fiziksel %150 doğrulaması bekliyor. Bazı motor iletileri, ders içerikleri ve dışa aktarılan raporlar özgün dilinde kalıyor.
- **9. aşama** — Kullanıcı başına MSI, isteğe bağlı Birlikte aç kaydı, uygulama simgesi ve taşınabilir ZIP hazır. Mevcut Windows üzerinde ayrı ürün kimliğiyle kurulum, yükseltme ve kaldırma denendi. Sırada SQL Express bulunan ve bulunmayan iki temiz Windows ortamında aynı akışın doğrulanması var.

## Başlangıç durumu

[Mimari plan](../netsim_studio_tam_kapsaml_proje_ve_mimari_plan.md), [eski iş listesi](YOL_HARITASI.md), [MVP kabul kaydı](MVP_YOL_HARITASI.md) ve uygulamanın 1.0.1 sürümü karşılaştırıldı. Mevcut 124 çekirdek testi geçti. IPv6, fiziksel kabin, ek ağ hizmetleri, SQL Express sürümleri, DPI 120 denemesi ve bağımsız Windows x64 paketi mevcut.

İki ek deney kullanıcıya gösterilen sonuçta hata ortaya çıkardı.

- LAB-02 üzerindeki seri hat açılıp iki yönlendiricide RIP kurulduğunda iki yönlü ping çalıştı. F8 dinamik rotaları görmediği için iki eksik rota bildirdi. Bu senaryoda eksik rota tanısı hatalıdır. Laboratuvarın statik rota öğrenme hedefi ayrıca denetlenmelidir.
- IPv6 ve Servisler örneğinde uç cihazların IPv4 adresleri kaldırıldı. HQ-PC-01 üzerinden 2001:db8:30::20 yanıt verdi. F8 sıfır uç cihaz gösterdi.

## Önerilen teslim sırası

Her aşamada önceki testler korunur. İlk iki aşama 1.1 sürümünü oluşturur. Tam sürüm için hedef tek bilgisayarda kesintisiz ders hazırlama, uygulama, ölçme ve kurtarma akışıdır. Sıra hatalı notlandırma ve çalışma kaybı riskini önceleyecek şekilde seçildi.

| Sıra | Eksik ve yapılacak iş | Kabul deneyi |
|---|---|---|
| 1 · Değerlendirme | F8 yönlendirme tanısını RIP ve OSPF ile uyumlu yap. IPv4 ile IPv6 sonuçlarını ekranda ve dışa aktarımda ayır. | Çalışan dinamik yol eksik görünmez. Kopan yolda uyarı geri gelir. IPv6 tek başına ve IPv4 ile birlikte sınanır. |
| 2 · Ders içeriği | RIP, tek alan OSPF ve DHCP relay motoru var. Bunları puanlayan şablonlar ve IPv6 alıştırması eksik. LAB-06–09 ekle. | Her ders başlangıçta 50 puanın altında kalır. Çözüm ve yeniden yükleme 100 puandır. Yanlış protokol ve elle verilmiş adres tam puan getirmez. |
| 3 · Çalışmayı koruma | Otomatik kayıt, çökme sonrasında kurtarma ve önceki sürüme dönme. | Ayrı kurtarma dosyasından kullanıcı onayıyla geri dönülür. İptal, iki açık proje, bozuk kopya ve temiz kapanış denenir. Asıl belge değişmez. |
| 4 · Ağ davranışı | L3 anahtarda SVI, VLAN üzerinden dinamik komşuluk ve STP port durumları. | Farklı VLAN'larda gerekli SVI olmadan geçiş olmaz. Ayrı L2 ağlarda komşuluk kurulmaz. Halkada yedek yol devreye girer. |
| 5 · Paket ve servis modeli | Dinleme durumu, TCP bağlantı kurulumu, NAT/PAT ve port eşlemesi. | Açık, kapalı ve ACL ile filtrelenen portlar farklı sonuç verir. İki istemci aynı dış IP üzerinden ayırt edilir. Olay listesi adımları gösterir. |
| 6 · Yapılandırma | Grafik ACL editörü, RIP ve OSPF gelişmiş seçenekleri, çok alanlı OSPF ve eğitim amaçlı uzak terminal. | CLI ve form aynı yapılandırmayı gösterir. Kural sırası, yeniden başlatma ve yetkisiz erişim testleri geçer. Tüm trafik simülatör içinde kalır. |
| 7 · Eğitmen araçları | Kural düzenleyici, ödev oluşturma, öğrenci kopyası, geçmiş raporlar ve SQL sürüm bağlantısı. | Eğitmen kod yazmadan 100 puanlık çalışma oluşturur. Öğrenci dosyası bağımsız açılır. Eski .nsim ve SQL belgeleri okunur. |
| 8 · Arayüz ve erişilebilirlik | Kümeleme, koyu tema, dil kaynakları, klavye erişimi ve ekran ölçekleri. | Ana akışlar yüzde 100, 125 ve 150 ölçekte ve dar pencerede anlaşılır. Klavyeyle laboratuvar açılıp sonuç alınır. |
| 9 · Dağıtım | Kurulum ve kaldırma, isteğe bağlı .nsim ilişkilendirmesi, uygulama simgesi, temiz makine ve yükseltme testleri. | SQL olan ve olmayan iki temiz Windows ortamında kurulum, yükseltme ve kaldırma denenir. Belgeler korunur. Sürüm arşivi ve test kanıtları yayıma hazır olur. |

## Sürüm kontrolü

Her teslimde Release derlemesi, çekirdek testleri, Windows Forms akışları, önceki sürümden örnek belge ve 100 cihaz sınırına yakın ölçek testi tekrarlanır. Gerçek SQL testinde kullanıcı verisine dokunmadan geçici tablo kullanılır. Kurulum aşamasında kalıcı SQL kurulumu ve yetki kısıtları ayrı test ortamında doğrulanır.

EIGRP, DHCPv6, IPv6 ACL, ortak çevrim içi düzenleme, radyo yayılımı ve gelişmiş donanım modülleri ayrı genişletme adaylarıdır. Bunların önceliği hedef ders programına göre belirlenebilir.
