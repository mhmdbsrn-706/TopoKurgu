# NetSim Studio MVP yol haritası

## Hedef

Öğrenci boş bir topoloji veya hazır laboratuvar açabilir, cihazları yerleştirip yapılandırabilir, paketlerin izini sürebilir, F8 ile sonucu ölçebilir ve çalışmasını kayıpsız sürdürebilir. Kapsamın dayanağı [mimari planın](../netsim_studio_tam_kapsaml_proje_ve_mimari_plan.md) 3. bölümündeki çekirdek modüller ve 10. bölümdeki kabul ölçütleridir. Çalışan IPv6, kablosuz ağ ve servisler korunacak.

## Değişiklik öncesi inceleme

- Release sürümünde 107 çekirdek testi geçti. Beş laboratuvarın çözümleri 100 puan aldı. Windows Forms denemeleri 120 DPI ortamında temel ekranları, PPP, Wi-Fi, dosya aktarımı, IPv6, posta ve güç durumunu doğruladı.
- Ek dosya deneyinde 18 cihazlık kampüs kaydedilip açıldı. Aynı hedefin yanında bırakılan bağımsız `.tmp` dosyası kayboldu. Boş cihaz listesi yerine null, null cihaz veya null arayüz listesi verildiğinde beklenmeyen istisna oluştu. Geçersiz cihaz türü, bozuk IPv6 öneki ve yinelenen cihaz adı kabul edildi.
- SQL Express çalışıyor ve yerel paylaşımlı bellek bağlantısı doğrulandı. Veri katmanında yalnız JSON kayıt var.
- Kod incelemesinde başlangıçta dosya yolu okunmadığı, çalışma alanından şablonlara dönüş olmadığı, cihaz paletinin sadece tıklayarak yerleştirdiği ve F8 matrisinin arayüz iş parçacığında hesaplandığı görüldü. Değerlendirme penceresi Windows Forms testlerinde eksik.
- Yayın paketi kurulu .NET masaüstü çalışma zamanına bağımlı. Eski yol haritasındaki IPv6 ve fiziksel görünüm görevleri tamamlanmış.

## Uygulama sırası ve kabul koşulları

| Öncelik | İş | Geçiş koşulu |
|---|---|---|
| P0 | Güvenli proje okuma ve yazma | Bozuk yapı kontrollü hata verir. Mevcut dosya, ilgisiz geçici dosya ve açık proje korunur. Kasıtlı hatalı laboratuvar ağları açılır. |
| P0 | Çalışmayı sürdürme | Komut satırından proje açılır. Dosya menüsünden şablonlara dönülür. Kaydedilmemiş değişiklikler korunur. Boş geri alma işlemi projeyi değiştirmez. |
| P1 | Yerel SQL Express kitaplığı | Windows oturumuyla proje kaydetme, listeleme ve geri yükleme sınanır. SQL kapalıyken dosya akışı çalışır. Her kayıt ayrı sürümdür. |
| P1 | Topoloji ve değerlendirme | Sürükle bırak ve mevcut tıklama akışları aynı geri alma geçmişini kullanır. F8 hesaplaması arka planda yapılır. Kapanışta ve değişiklikte eski sonuç sunulmaz. |
| P1 | Dağıtım ve son test | Beş laboratuvarda kayıt sonrası aynı puan, gerçek SQL üzerinde gidiş dönüş, çalışan arayüz ve bağımsız Windows x64 paketi doğrulanır. |

## 1.0.1 kabul sonuçları

20 Aralık 2026 tarihli Release derlemesinde hata ve uyarı yok. [Test raporunda](TEST_RAPORU.md) 124 çekirdek testi ve Windows Forms akışlarının sonuçları yer alıyor.

- **Proje dosyaları** için yapısal doğrulama, benzersiz geçici dosya, başarısız kayıt sonrası temizlik ve eski sürümü koruma testleri geçti.
- **Çalışmayı sürdürme** için dosya argümanını okuma, açık projeden şablonlara geçiş, iptal ve yeni projede geçmiş temizliği doğrulandı. Geri alma son kayıtla aynı içeriğe dönünce değişiklik işareti kalkıyor.
- **SQL Express** denemesinde gerçek sunucuda geçici tablo ile iki sürüm kaydedildi ve ilk sürüm değişmeden açıldı. Erişilemeyen örnekle dosyadan çalışma doğrulandı. Kalıcı veritabanı oluşturma, kullanıcının ilk sürümü kaydettiği anda gerçekleşir. Testte kalıcı veritabanı kurulmadı.
- **Topoloji ve F8** denemesinde tıklama, sürükleme, geri alma, yineleme, arka planda değerlendirme, geçersiz sonuç temizliği ve pencere kapanışı geçti. Beş laboratuvarın çözümü yeniden açıldığında 100 puanı korudu.
- **Dağıtım** için Windows x64 ZIP paketindeki 316 dosyanın her biri yayın klasörüyle karşılaştırıldı. Paket .NET 10.0.16 masaüstü çalışma zamanını içeriyor. Yayımlanan uygulamada Başlangıç Merkezi açıldı.

## Sonraki sürüm

SQL kaydında her sürüm projenin bütününü içeren bir JSON belgesidir. Kabin, servis ve IPv6 durumları böylece dosya ve kitaplık arasında korunur. Mimari plandaki ayrıntılı ilişkisel raporlama tabloları, sistem çapında dosya ilişkilendirme, kurulum sihirbazı, yeni protokoller ve çok kullanıcılı düzenleme sonraki sürüm kapsamındadır.
