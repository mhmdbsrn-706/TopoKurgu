# NetSim Studio geçmiş sürüm planı

> Güncel durum ve kabul ölçütleri [tam sürüm yol haritasında](TAM_SURUM_YOL_HARITASI.md). [MVP kabul kaydı](MVP_YOL_HARITASI.md) ve aşağıdaki plan geçmiş sürümlere aittir.

Durum (18.12.2026): Faz 0–6 tamam, tasarım uygulandı, Packet Tracer özellikleri (RIP/OSPF, router DHCP + relay, konsol/Terminal, İncele, otomatik kablo, not/alan, PDU yönetimi) eklendi, arayüz Türkçe. 83/83 test geçiyor, LAB-05 uçtan uca 100/100.

"Son hal" tanımı: başka bir bilgisayara kurulup, kılavuza bakarak tek başına kullanılabilen, 5+ lab'ı çözülebilen, çökmeyen sürüm (v1.0). Aşağıdaki sıra bu tanıma göredir.

## Faz A — Yayın öncesi zorunlular (önce bunlar)

| # | İş | Kim | Boyut |
| :--- | :--- | :--- | :--- |
| A1 | **Projeyi git'e al ve yedekle** (şu an git deposu değil; tek kopya masaüstünde) | Siz (GitHub hesabı) + ben (`git init`, `.gitignore`) | Küçük |
| A2 | **Elle test turu**: aşağıdaki kontrol listesini farenizle tek tek deneyin, aksayanı bana yazın | Siz | Orta |
| A3 | `.nsim` dosyasına çift tıklayınca açılması (şu an uygulama komut satırı argümanını okumuyor) + dosya ilişkilendirmesi | Ben | Küçük |
| A4 | Uygulama simgesi (.ico), sürüm/şirket bilgisi, pencere simgeleri | Siz (simge tasarımı/onayı) + ben | Küçük |
| A5 | **Kurulum paketi**: .NET gerektirmeyen tek klasör (self-contained) ya da kurulum sihirbazı (Inno Setup), masaüstü kısayolu | Ben; kurulum tipini siz seçin | Orta |
| A6 | Ekran ölçeği testi: Windows ayarlarında %125 ve %150 ölçekte tüm ekranlara bakın, kesilen yazıları bildirin | Siz | Küçük |

### A2 elle test kontrol listesi
1. Başlangıç Merkezi → her lab kartı açılıyor; Son Projeler listesi dolduruluyor.
2. Cihaz ekle / taşı / sil, kablo çek (elle ve Otomatik), Ctrl+Z / Ctrl+Y.
3. Router/switch'e çift tık: Yapılandırma, CLI, Çalışan Yapılandırma sekmeleri; NVRAM'e Kaydet → `reload`.
4. PC: IP Yapılandırması, Komut İstemi (`ping`, `tracert`, `ipconfig /renew`), Web Tarayıcı, Terminal (konsol kablosuyla).
5. Sunucu Servisler: HTTP, DHCP havuzu ekle/sil, DNS kaydı.
6. Simülasyon modu: Basit PDU, Yakala/İleri, Otomatik Oynat, olaya çift tık → PDU Bilgisi.
7. Sonuç Kontrolü (F8), PDF/CSV kaydı, "Cihaza Git".
8. IP ve VLAN Planlayıcı, VLSM Planlayıcı.
9. İncele aracı, bilgi balonu, not/alan ekle-düzenle-sil.
10. Kaydet → kapat → aç: her şey (notlar dahil) geri geliyor mu?

## Faz B — İşlevsel eksikler (Packet Tracer derslerinde sık kullanılanlar)

Öncelik sırasıyla; her biri tek başına eklenebilir.

| # | Özellik | Neden önemli | Boyut |
| :--- | :--- | :--- | :--- |
| B1 | **Yeni lab'lar**: LAB-06 RIP, LAB-07 OSPF, LAB-08 DHCP relay (+ otomatik değerlendirme kuralları) | Yeni eklenen özellikler şu an hiçbir lab'da puanlanmıyor | Orta |
| B2 | **NAT / PAT** (`ip nat inside/outside`, `overload`) | CCNA lab'larının çoğunda var | Büyük |
| B3 | **L3 switch SVI yönlendirme** (`interface vlan 10`, `ip routing`) | Şu an L3 switch, L2 gibi davranıyor | Orta |
| B4 | **ACL için grafik düzenleyici** (Yapılandırma sekmesinde) | ACL şu an yalnız CLI'dan yazılıyor | Orta |
| B5 | `passive-interface`, `default-information originate`, OSPF çoklu alan | RIP/OSPF lab'larını tamamlar | Küçük–Orta |
| B6 | STP (döngü engelleme, port durumları) | Switch lab'ları | Büyük |
| B7 | Telnet/SSH ile uzaktan CLI (`line vty`, `enable secret`) | Güvenlik lab'ları | Orta |
| B8 | TCP el sıkışması ve dinleyen port modeli | Simülasyonda gerçekçilik | Orta |

## Faz C — Cilalama (isteğe bağlı)

- Koyu tema, İngilizce dil seçeneği (metinlerin kaynak dosyaya taşınması).
- Physical Rack görünümü (tasarımda vardı; ayrı büyük iş).
- IPv6, kablosuz (Access Point), EIGRP.
- Otomatik kaydetme / çökme sonrası kurtarma.

## Önerilen sıra

1. **A1** (yedek) — kayıp riskini hemen kapatır.
2. **A2 + A6** (sizin elle testiniz) ve paralelde **A3–A5** (benim paketleme işlerim).
3. **B1** (yeni lab'lar) — eklenen özellikleri gerçekten kullanılır kılar.
4. Kalan Faz B maddeleri ihtiyaca göre; her biri ayrı sürüm (v1.1, v1.2…).
