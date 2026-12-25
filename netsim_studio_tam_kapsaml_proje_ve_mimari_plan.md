# NetSim Studio — Bilgisayar Ağ Modelleme Simülatörü Proje Planı

Bu belge, **NetSim Studio** masaüstü ağ modelleme ve simülasyon uygulamasının uçtan uca iş akışını, Packet Tracer formatında modernize edilmiş UI ekranlarını, sistem/içerik kurallarını, teknik mimarisini, veri/veritabanı şemalarını, simülasyon motoru sınıflarını, 5 örnek laboratuvar senaryosunu ve 12 haftalık geliştirme takvimini tek kaynakta toplar.

## 1. Proje Özeti ve Uçtan Uca İş Akışı (6 Aşama)

Bir kullanıcının uygulamayı açtığı andan otomatik test raporunu dışa aktardığı ana kadar izlediği temel akış:

| Aşama | Amaç | İlgili Ekran / Alt Alan | Temel Girdi | Çıktı / Sonraki Adım Geçişi | 
| ----- | ----- | ----- | ----- | ----- | 
| **1. Başlangıç** | Proje oluşturma, şablon seçme veya kayıtlı topoloji açma | **Alt Alan 1:** Başlangıç Merkezi (`Start Hub`) | Yeni proje / `.pkt`, `.nsim` dosyası / şablon | Boş veya hazır topoloji tuvaline geçiş | 
| **2. Topoloji & Planlama** | Cihaz ekleme, kablolama, VLAN ve alt ağ adresleme planı | Ana Tuval (`Logical` / `Physical`) + **Alt Alan 2:** `IP & VLAN Planner` | Cihaz türleri, kablo tipleri, CIDR blokları | Çakışmasız adreslenmiş ağ şeması | 
| **3. Yapılandırma** | Router/Switch arayüzleri, yönlendirme, uç cihaz IP ve sunucu servisleri | **Alt Alan 3:** `Config` Penceresi + **Alt Alan 4:** `Desktop` + **Alt Alan 5:** `Services` + `CLI` | IP/Mask/Gateway, Static/RIP/OSPF, DHCP/DNS/HTTP | Çalışmaya hazır yapılandırma (`running-config` / NVRAM) | 
| **4. Test & Simülasyon** | `ping`/`tracert` çalıştırma, paket gönderme ve trafik izleme | `Realtime` / `Simulation` Modu & Olay Listesi (`Event List`) | Kaynak-hedef PDU zarfları, CLI komutları | Anlık olay kayıtları ve paket akışı | 
| **5. Paket Analizi** | Paketin her cihazdaki OSI katman değişimini ve başlıklarını inceleme | **Alt Alan 6:** `PDU Information` | Olay listesinden veya tuvalden seçilen paket | Katman bazlı kapsülleme/çözme teşhisi | 
| **6. Doğrulama & Rapor** | Otomatik bağlantı matrisi, kural kontrolü ve sonuç raporu | **Alt Alan 7:** `Verification & Check Results` | Değerlendirme kuralları ve ping matrisi | Hata listesi, cihaza gitme ve PDF/CSV rapor | 

## 2. UI/UX Tasarım ve Alt Alan Spesifikasyonları

Tasarım dili **Packet Tracer**'ın klasik yerleşimini (üst menü/araç çubuğu, `Logical / Physical` geçişi, sağ dikey araç şeridi, alt-sol cihaz ve kablo paleti, alt-sağ `Realtime / Simulation` ve PDU senaryo paneli) modern düz (Flat UI) bileşenlerle günceller. Hem açık hem koyu tema desteklenir (MVP'de açık tema).

### 2.1 Ana Ekranlar

1. **Mantıksal Çalışma Alanı (`Logical Workspace`):** HQ LAN, WAN Cloud, DMZ ve Branch Office bölgeleri; port etiketleri, yeşil/turuncu üçgen bağlantı göstergeleri, seri DCE hatları, alt dock'ta cihaz/kablo kategorileri ve PDU senaryo tablosu.

2. **Simülasyon Modu (`Simulation Panel`):** Ağ üzerinde ilerleyen renkli PDU zarfları (`HTTP`, `DNS`, `TCP`, `ARP`, `ICMP`) ile sağ panelde `Back`, `Capture / Forward`, `Auto Capture / Play`, hız kaydırıcısı, `Event List` ve protokol filtre onay kutuları.

3. **Fiziksel Kabin Görünümü (`Physical Rack` — Bonus):** Kabin/kablolama düzeni ve ön planda `Physical`, `Config`, `CLI`, `Attributes` sekmelerine sahip yüzen cihaz yapılandırma penceresi.

### 2.2 Alt Alanlar (7 Modül)

| Alt Alan | Akış Konumu | Ana Bileşenler | Temel İş Kuralı | 
| ----- | ----- | ----- | ----- | 
| **1. `Start Hub`** | Aşama 1 | Sol menü (`Home`, `Recent`, `Templates`, `Saved Configs`, `Docs`, `Settings`), 3 hızlı işlem kartı, şablon ızgarası, son projeler tablosu | Bozuk veya uyumsuz sürüm dosyası açıldığında şema hatası ön kontrolü yapılır | 
| **2. `IP & VLAN Planner`** | Aşama 2 | `Auto-Assign IPs`, `Detect Conflicts`, `Export CSV`, `Apply to Topology`, 4 özet KPI kartı, VLSM/VLAN tablosu, doluluk çubukları, `IP Conflict Alert Inspector` | Çakışma varsa *Apply to Topology* onay isteyerek engeller | 
| **3. `Config` Sekmesi** | Aşama 3 | `Physical/Config/CLI/Attributes` sekmeleri, sol ağaç (`GLOBAL`, `ROUTING`, `SWITCHING`, `INTERFACE`), `Port Status`, `Bandwidth/Duplex`, `MAC`, `IPv4/IPv6`, eşdeğer IOS komut önizlemesi, `Save NVRAM` | Formdaki her değişiklik anlık olarak alt konsolda IOS CLI karşılığını üretir | 
| **4. `Desktop` (Uç Cihaz)** | Aşama 3–4 | Uygulama başlatıcı şeridi (`IP Config`, `Terminal`, `Command Prompt`, `Web Browser` aktif; diğerleri Faz 2), sol IP yapılandırma kartı, sağ koyu terminal, alt link durum çubuğu | `Link Up`, hız (`1000 Mbps`) ve `Full Duplex` durumu alt çubukta canlı izlenir | 
| **5. `Services` (Sunucu)** | Aşama 3 | Sol servis listesi (`HTTP`, `DHCP`, `DNS`, `TFTP`, `SYSLOG`, `AAA`, `NTP`, `EMAIL`, `FTP`), `Service ON/OFF`, DHCP havuz formu, DNS `A` kayıt özeti, aktif kira tablosu | `Start IP + Max Users` alt ağ sınırını aşamaz; gateway/sunucu IP'leri dışlanır | 
| **6. `PDU Information`** | Aşama 5 | `OSI Model`, `Inbound PDU Details`, `Outbound PDU Details` sekmeleri, `In Layers` vs `Out Layers` L7–L1 kartları, `Packet Processing Decisions`, `Hex Dump` | Router üzerinde çalışmayan üst katmanlar (L4–L7) pasif gri görünür | 
| **7. `Check Results`** | Aşama 6 | Tamamlanma yüzdesi, toplam puan, `Run Full Test Suite`, `Export PDF/CSV`, sol kontrol ağacı (`Assessment Checklist`), sağ üst ping matrisi, sağ alt tanılama tablosu + `Jump to Device ->` | Tıklanan hata doğrudan ilgili cihazın yapılandırma penceresini açar | 

## 3. Kapsam Yönetimi: Çekirdek (MVP) ve Bonus Modüller

| Kategori | Çekirdek / MVP Modüller (Öncelik 1) | İleri / Bonus Modüller (Öncelik 2) | 
| ----- | ----- | ----- | 
| **Çalışma Alanı** | `Start Hub` (yeni/aç/kaydet + 3 temel şablon), `Logical` tuval, Zoom/Pan/Sil/Seç | `Physical` Rack görünümü, Özel kümeleme (`Cluster`), Koyu tema geçişi | 
| **Cihaz & Kablo** | Router, L2 Switch, PC, Server; Düz/Çapraz Ethernet ve Serial DCE kabloları | L3 Switch, Firewall, Access Point, Laptop, Yazıcı, Fiber ve Kablosuz sinyal alanı | 
| **Yapılandırma** | `Config` sekmesi (`Port Status`, IPv4, Static Route, VLAN), Temel `CLI`, PC `IP Config` + `Command Prompt` | Modüler kart ekleme/çıkarma (`Physical` sekmesi), `Web Browser` (geniş), `Email`, `Programming` | 
| **Planlama & Servis** | Basit IP çakışma kontrolü, Statik yönlendirme, Temel `DHCP` & `DNS` | Tam VLSM Planlayıcı sihirbazı, `HTTP`, `FTP`, `TFTP`, `NTP`, `SYSLOG`, `AAA` | 
| **Simülasyon & Analiz** | `Realtime` / `Simulation`, ARP/ICMP/DNS paket animasyonu, `Event List`, `OSI Model` özeti | TCP el sıkışma (SYN/SYN-ACK/ACK), `Inbound/Outbound PDU Details`, `Hex Dump` | 
| **Doğrulama & Çıktı** | Otomatik Ping Matrisi, kural tabanlı kontrol listesi, SQL Express + `.nsim` JSON kayıt | `Activity Wizard` (sınav üretici), PDF/CSV rapor dışa aktarma, çok kullanıcılı senaryo | 

## 4. Sistem ve İçerik Kuralları Denetimi

### 4.1 Eksik/Tutarsız Alanlar ve Çözümleri

| Denetlenen Alan | Önceki Eksik / Tutarsızlık | Eklenen / Düzeltilen Kural | Kapsam | 
| ----- | ----- | ----- | ----- | 
| **IPv6 Alanları** | Mockup'larda vardı; modelde/motorda kuralı yoktu | Nullable `Ipv6Address` eklendi; MVP UI'da `Disabled` + "Faz 2" etiketiyle gösterilir | Bonus (Faz 2) | 
| **Uç Cihaz Uygulamaları** | `Dial-up`, `Email`, `Text Editor`, `Programming`, `Packet Builder` tanımsızdı | MVP'de yalnızca `IP Configuration`, `Command Prompt`, `Terminal` ve basit `Web Browser` aktiftir | Çekirdek / Bonus | 
| **Kablo–Cihaz Kuralları** | `PC↔Router`, `Server↔Router`, `Hub`, `Console`, `Fiber`, `Wi-Fi` eksikti | Genişletilmiş uyumluluk matrisi eklendi (Bölüm 4.2) | Çekirdek | 
| **Güvenlik / ACL** | `Firewall` vardı ama filtreleme kuralı yoktu | Sıralı ACL (`Permit/Deny`, kaynak/hedef alt ağ, protokol/port, sonda `implicit deny`) | Orta / İleri | 
| **Güç & Modül Durumu** | Kapalı cihaz davranışı tanımsızdı | `PowerOn = false` ise tüm portlar `Down`, paketler düşer, CLI uyarı verir | Çekirdek | 
| **PDU Detay Yapısı** | Tek düz metin dizisi vardı | `PduLayerSnapshot` içine `InboundFields`, `OutboundFields` ve `RawHex` eklendi | Çekirdek / Bonus | 
| **Otomatik Değerlendirme** | Operatörler ve puan formülü tanımsızdı | `LinkUp`, `IpEquals`, `InSubnet`, `HasRoute`, `ServiceEnabled`, `PingReachable`, `DnsResolves`, `AclBlocks`, `VlanAssigned` + 100 puan | Çekirdek | 
| **GUI ↔ CLI Senkronu** | Tutarlılık kuralı belirsizdi | **Single Source of Truth:** İkisi de aynı `Device` metodlarını çağırır | Çekirdek | 
| **Depolama & Güvenlik** | SQL/JSON/XML/`.pkt` karışıktı | Yerel DB = **SQL Express**, taşınabilir dosya = **JSON (`.nsim`)**; `enable secret` hash'lenir | Çekirdek | 
| **Ticari Marka Adları** | Mockup'larda tescilli model adları vardı | Üründe jenerik kodlar kullanılır (`NS-R100`, `NS-SW24`, `NS-L3-3600`, `NS-FW100`) | İçerik standardı | 
| **Performans Limitleri** | Üst sınırlar tanımsızdı | `MaxDevices = 100`, `MaxEventsPerSimulation = 5000`, `MaxUndoSteps = 50`, `DefaultTtl = 64` | Çekirdek | 

### 4.2 Genişletilmiş Kablo–Cihaz ve Port Uyumluluk Matrisi

| Cihaz Çifti | Geçerli Kablo | Port / Fiziksel Kısıt | Hata / Uyuşmazlık Davranışı | 
| ----- | ----- | ----- | ----- | 
| Router ↔ Switch, Switch ↔ PC/Server/AP | `CopperStraightThrough` | Bir porta tek kablo takılabilir | Dolu port uyarısı; Auto-MDIX kapalıysa link `Down` (kırmızı üçgen) | 
| Router ↔ Router, Switch ↔ Switch, PC ↔ PC, Router ↔ PC/Server | `CopperCrossOver` | Aynı cihaz katmanı (DTE–DTE) | Yanlış kabloda link `Down` | 
| Hub ↔ PC/Server | `CopperStraightThrough` | Yarı-çift yönlü (Half Duplex), tek çarpışma alanı | Gelen çerçeve geldiği port hariç tüm portlara iletilir | 
| Hub ↔ Switch / Hub ↔ Hub | `CopperCrossOver` | Aynı sınıf bağlantı | Yanlış kabloda link `Down` | 
| Router ↔ Router (WAN) | `SerialDCE` / `SerialDTE` | Yalnızca `Serial` portlar; DCE'de `clock rate` zorunlu | `clock rate` yoksa `LineProtocol Down` | 
| Core Switch ↔ Distribution / Server | `Fiber` | Yalnızca SFP/Fiber portlar; hız uyuşmalı (`1G`/`10G`) | Farklı hız/medyada `MediaMismatch` uyarısı | 
| PC (`RS-232`) ↔ Router/Switch (`Console`) | `Console` | Veri iletmez; yalnızca `Terminal` CLI erişimi | Ping/veri trafiği bu kablodan akmaz | 
| Kablosuz İstemci ↔ Access Point | `Wireless` | Aynı `SSID` ve güvenlik anahtarı eşleşmeli | Anahtar uyuşmazlığında `Association Failed` | 

### 4.3 Ağ Doğrulama ve İş Kuralları (Katı Kısıtlar)

* **IPv4 Adres ve Maske Kuralları:**

  * Alt ağ maskesi bit düzeyinde kesintisiz 1'ler ve 0'lardan oluşmalıdır (`(~mask & (~mask + 1)) == 0`).

  * Standart alt ağlarda ($p < 31$) kullanılabilir host sayısı $2^{32-p} - 2$'dir; **Network ID** ve **Broadcast IP** host/gateway olarak atanamaz. (`/31` ve `/32` özel istisnalardır.)

  * Rezerve aralıklar (`0.0.0.0/8`, `127.0.0.0/8`, `169.254.0.0/16`, `224.0.0.0/4`, `240.0.0.0/4`) normal arayüz IP'si olamaz.

  * Aynı Router üzerindeki yönlendirilmiş arayüzlerin alt ağları çakışamaz.

  * Uç cihazın `Default Gateway` adresi kendi `(IP & Mask)` alt ağı içinde olmalıdır; aksi halde `Off-Subnet Gateway` uyarısı verilir.

* **L2 Anahtarlama ve VLAN Kuralları:**

  * Geçerli VLAN aralığı `1–4094` (`1002–1005` klasik rezerve).

  * `Trunk` uçlarında `NativeVlanId` eşleşmezse `Native VLAN Mismatch` uyarısı üretilir.

  * Bilinmeyen unicast/broadcast çerçeveler yalnızca **aynı VLAN** içinde (geldiği port hariç) `Flood` edilir.

  * L2 döngülerini önlemek için MVP'de `SeenL2Visits` kesicisi, bonus fazda basit `STP Blocking` kullanılır.

* **L3 Yönlendirme, ARP, ICMP, DHCP ve DNS Kuralları:**

  * Rota seçimi: **Longest Prefix Match (LPM)** → **Administrative Distance** (`Connected = 0`, `Static = 1`, `EIGRP = 90`, `OSPF = 110`, `RIP = 120`) → en düşük **Metric**.

  * `ping` başarısı için iki yönlü yol (dönüş rotası) zorunludur.

  * `ARP Request` broadcast gider ve Router sınırını geçmez.

  * ICMP hataları: Rota yoksa `Destination Host Unreachable` (Type 3, Code 1), `TTL == 0` ise `TTL Expired` (Type 11, Code 0), dönüş yoksa `Request Timed Out`.

  * DHCP **DORA** akışı: `Discover` → `Offer` → `Request` → `Ack` (farklı alt ağdaysa `ip helper-address`).

  * DNS çözümleme: Yerel önbellek → DNS sunucu `A`/`CNAME` → `NXDOMAIN`.

* **UI, Durum ve Kayıt Kuralları:**

  * Aynı projede `Hostname` benzersiz olmalıdır.

  * `Save NVRAM` (`copy run start`) yapılmadan cihaz yeniden başlatılırsa değişiklikler kaybolur; çıkışta `IsDirty` uyarısı gösterilir.

  * Tuval ve form işlemleri Command Pattern ile en fazla `50` adım geri alınabilir (`Undo / Redo`).

  * Cihaz silindiğinde bağlı `Links`, ilgili `Routes` ve `AssessmentRules` güvenli şekilde temizlenir veya uyarılır.

### 4.4 Temel CLI Komut Kapsamı (Çekirdek)

* **Router / Switch:** `enable`, `configure terminal`, `hostname`, `interface <ad>`, `ip address <ip> <mask>`, `no shutdown`, `shutdown`, `ip route <ağ> <mask> <next-hop>`, `vlan <id>`, `switchport mode access/trunk`, `switchport access vlan <id>`, `show ip interface brief`, `show ip route`, `show vlan brief`, `show running-config`, `copy running-config startup-config`.

* **PC Komut İstemi:** `ipconfig`, `ipconfig /all`, `ipconfig /renew`, `ping <ip/host>`, `tracert <ip>`, `arp -a`, `nslookup <domain>`.

## 5. Masaüstü Mimari: C# WinForms (.NET 8) + SQL Server Express

### 5.1 Form Ölçüleri ve Açılış Standartları

| Form Sınıfı | Boyut (`Size`) | Min. Boyut | Açılış Konumu | Açılış Türü & Kapsam | 
| ----- | ----- | ----- | ----- | ----- | 
| `StartHubForm` | `1280 × 760` | `1024 × 640` | `CenterScreen` | Ana giriş formu (Çekirdek) | 
| `MainWorkspaceForm` | `1440 × 860` | `1180 × 700` | `CenterScreen` / `Maximized` | Ana çalışma kabuğu (Çekirdek) | 
| `DeviceConfigForm` | `940 × 640` | `820 × 560` | `CenterParent` | Modeless (`Show()`, cihaz başına tekil) | 
| `PcDesktopForm` | `920 × 620` | `800 × 540` | `CenterParent` | Modeless (`Show()`, cihaz başına tekil) | 
| `ServerServicesForm` | `960 × 640` | `840 × 560` | `CenterParent` | Modeless (`Show()`, cihaz başına tekil) | 
| `PduInspectorForm` | `880 × 600` | `780 × 520` | `CenterParent` | Modeless (`Show()`, olay satırı değişince yenilenir) | 
| `IpVlanPlannerForm` | `1200 × 720` | `980 × 600` | `CenterParent` | Modal (`ShowDialog()`, uygula/iptal) | 
| `CheckResultsForm` | `1180 × 720` | `980 × 600` | `CenterParent` | Modal veya yan pencere (`Jump to Device` event'li) | 
| `PhysicalRackForm` | `1280 × 760` | `1024 × 640` | `CenterParent` | Sekme / ayrı pencere (Bonus) | 
| `SettingsForm` | `700 × 520` | `640 × 460` | `CenterParent` | Modal (`ShowDialog()`) | 

### 5.2 WinForms Toolbox Bileşen Eşleme Listesi

| Ekran / Alan | Ana Konteyner | Kullanılan Toolbox Bileşenleri | Teknik Not | 
| ----- | ----- | ----- | ----- | 
| **Ana Tuval (`Logical`)** | `Panel` → `TopologyCanvasControl` | `Control` (`OnPaint`), `ContextMenuStrip`, `ToolTip`, `HScrollBar`/`VScrollBar` | `DoubleBuffered = true` + `SmoothingMode.AntiAlias` | 
| **Üst Menü & Araç Çubuğu** | `Panel` (`Dock = Top`, `h = 72`) | `MenuStrip`, `ToolStrip`, `ToolStripButton`, `ToolStripComboBox` | `Logical / Physical` flat `Button` çiftiyle | 
| **Sağ Dikey Araç Şeridi** | `FlowLayoutPanel` (`Dock = Right`, `w = 48`) | `Button` (`FlatStyle.Flat`), `ToolTip` | `Select`, `Inspect`, `Delete`, `Note`, `Simple PDU` | 
| **Alt Dock (Cihaz + PDU)** | `SplitContainer` (`Dock = Bottom`, `h = 190`) | `TabControl`, `FlowLayoutPanel`, `DataGridView`, `TrackBar` | Sol: cihaz/kablo ikonları; Sağ: `Realtime/Simulation` + PDU tablosu | 
| **Simülasyon Paneli** | `Panel` (`Dock = Right`, `w = 360`) | `Button`, `TrackBar`, `DataGridView`, `CheckBox`, `Label` | `Play/Pause/Step`, `Event List`, protokol filtreleri | 
| **Cihaz `Config` Formu** | `SplitContainer` (`220px` + kalan) | `TabControl`, `TreeView`, `ToggleSwitch`, `TextBox`, `ComboBox`, `RichTextBox`, `ErrorProvider` | `ErrorProvider` anlık IP/maske hatasını gösterir | 
| **Uç Cihaz `Desktop` / `CLI`** | `TableLayoutPanel` | `FlowLayoutPanel`, `TextBox`, `RichTextBox` (`Cascadia Mono`), `StatusStrip` | `Up/Down` ok tuşlarıyla komut geçmişi | 
| **`ServerServicesForm`** | `SplitContainer` (`190px` + kalan) | `ListBox`, `NumericUpDown`, `TextBox`, `DataGridView` | Her servis ayrı `UserControl` | 
| **`IpVlanPlannerForm`** | `TableLayoutPanel` (3 satır) | 4 KPI `Panel`, `DataGridView`, `ProgressBar`, uyarı `Panel` | Çakışma seçilince sağ altta çözüm önerisi güncellenir | 
| **`CheckResultsForm`** | `SplitContainer` (2 sütun) | `ProgressBar`, `TreeView`, `DataGridView`, `Button` | `CellFormatting` ile `PASS` yeşil / `FAIL` kırmızı | 

### 5.3 Çözüm ve Klasör Mimarisi

```
NetSim.sln
├── src/
│   ├── NetSim.Core/                    # UI ve DB'den bağımsız çekirdek kütüphane
│   │   ├── Models/                     # Project, Device, NetworkInterface, Link, Vlan, RouteEntry, PduPacket
│   │   ├── Enums/                      # DeviceType, CableType, ProtocolType, RuleOperator, Severity
│   │   ├── Validation/                 # IpMath, SubnetValidator, CableCompatibility, TopologyValidator
│   │   ├── Simulation/                 # SimulationEngine, EventQueue, ArpProcessor, SwitchForwarder, RouterForwarder
│   │   ├── Services/                   # DhcpService, DnsService, HttpService, AclEvaluator
│   │   ├── Cli/                        # CommandParser, ConfigRenderer, TerminalSession
│   │   ├── Assessment/                 # AssessmentEngine, LabSeedFactory
│   │   └── Commands/                   # IUndoableCommand, UndoRedoManager (Move, Add, Delete, Link)
│   ├── NetSim.Data/                    # Kalıcı veri katmanı
│   │   ├── SqlExpress/                 # DbConnectionFactory, ProjectRepository, CatalogRepository, Migrations.sql
│   │   └── Serialization/              # NsimJsonSerializer (.nsim import/export + schema version check)
│   └── NetSim.UI/                      # C# WinForms Modern Flat UI
│       ├── Theme/                      # ThemePalette, FlatButton, ToggleSwitch, ModernDataGridHelper
│       ├── Controls/                   # TopologyCanvasControl, DhcpServiceControl, DnsServiceControl
│       ├── Forms/                      # StartHubForm, MainWorkspaceForm, DeviceConfigForm, PcDesktopForm,
│       │                               # ServerServicesForm, PduInspectorForm, IpVlanPlannerForm, CheckResultsForm
│       └── Infrastructure/             # WindowManager, WorkspaceContext
└── tests/
    └── NetSim.Core.Tests/              # xUnit/NUnit: IpMath, LPM routing, ARP/ICMP, VLAN, Assessment testleri

```

### 5.4 Formlar Arası Bağlantı Deseni (`IWorkspaceContext` + `WindowManager`)

```
public interface IWorkspaceContext
{
    Project CurrentProject { get; }
    SimulationEngine Engine { get; }
    UndoRedoManager History { get; }
    void MarkDirty();
    void RefreshCanvas();
    event Action<Guid>? DeviceUpdated;
    event Action<PduPacket>? PacketSelected;
}

public sealed class WindowManager
{
    private readonly Dictionary<string, Form> _openWindows = new();

    public void OpenDeviceWindow(Device device, IWorkspaceContext ctx, Form owner)
    {
        string key = $"dev:{device.DeviceId}";
        if (_openWindows.TryGetValue(key, out var existing) && !existing.IsDisposed)
        {
            existing.BringToFront();
            existing.Focus();
            return;
        }

        Form form = device.Type switch
        {
            DeviceType.Pc or DeviceType.Laptop => new PcDesktopForm(device, ctx),
            DeviceType.Server => new ServerServicesForm(device, ctx),
            _ => new DeviceConfigForm(device, ctx)
        };

        form.FormClosed += (_, _) => _openWindows.Remove(key);
        _openWindows[key] = form;
        form.Show(owner);
    }
}

```

## 6. Simülasyon Motoru Çekirdek Sınıfları ve Yönlendirme Mantığı

```
namespace NetSim.Core.Enums
{
    public enum DeviceType { Router, SwitchL2, SwitchL3, Hub, Firewall, AccessPoint, Pc, Laptop, Server }
    public enum CableType { CopperStraightThrough, CopperCrossOver, Fiber, SerialDCE, SerialDTE, Console, Wireless }
    public enum ProtocolType { Arp, Icmp, Dns, Dhcp, Tcp, Udp, Http }
    public enum LinkState { Down, Up, MediaMismatch, NativeVlanMismatch }
    public enum RouteSource { Connected = 0, Static = 1, Eigrp = 90, Ospf = 110, Rip = 120 }
    public enum SwitchPortMode { Routed, Access, Trunk }
}

```

```
// IP matematiği ve doğrulama yardımcıları
public static class IpMath
{
    public static bool TryParseIpv4(string? text, out uint result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('.');
        if (parts.Length != 4) return false;
        foreach (var p in parts)
        {
            if (!byte.TryParse(p, out byte octet)) return false;
            result = (result << 8) | octet;
        }
        return true;
    }

    public static string FormatIpv4(uint ip) =>
        $"{(ip >> 24) & 0xFF}.{(ip >> 16) & 0xFF}.{(ip >> 8) & 0xFF}.{ip & 0xFF}";

    public static bool IsContiguousMask(uint mask, bool allowZero = false) =>
        mask == 0 ? allowZero : ((~mask) & (~mask + 1)) == 0;

    public static int GetPrefixLength(uint mask)
    {
        int bits = 0;
        while ((mask & 0x80000000u) != 0) { bits++; mask <<= 1; }
        return bits;
    }

    public static bool IsReservedHostAddress(uint ip)
    {
        byte first = (byte)(ip >> 24);
        byte second = (byte)((ip >> 16) & 0xFF);
        return first == 0 || first == 127 || first >= 224 || (first == 169 && second == 254);
    }

    public static bool IsUsableHostIp(uint ip, uint mask)
    {
        if (!IsContiguousMask(mask) || IsReservedHostAddress(ip)) return false;
        if (GetPrefixLength(mask) >= 31) return true;
        uint network = ip & mask;
        uint broadcast = network | ~mask;
        return ip != network && ip != broadcast;
    }

    public static bool SameSubnet(uint ipA, uint ipB, uint mask) => (ipA & mask) == (ipB & mask);

    public static bool SubnetsOverlap(uint netA, uint maskA, uint netB, uint maskB)
    {
        uint startA = netA & maskA, endA = startA | ~maskA;
        uint startB = netB & maskB, endB = startB | ~maskB;
        return startA <= endB && startB <= endA;
    }
}

```

> **Simülasyon Döngüsü Notu:** `SimulationEngine`, `PriorityQueue<SimulationEvent, SimulationEvent>` kullanır (`_queue.Enqueue(newEv, newEv);`). `MaxEventsPerRun = 5000` ve her L3 cihaz geçişinde `Ttl -= 1` kontrolüyle sonsuz döngüler engellenir.

## 7. Kalıcı Depolama: SQL Express DDL ve `.nsim` JSON Şeması

### 7.1 SQL Server Express Tabloları

> **SQL Server Kısıt Notu (Hata 1785):** `Links` tablosunda hem `SourceInterfaceId` hem `TargetInterfaceId` aynı `DeviceInterfaces` tablosuna referans verdiğinden `ON DELETE NO ACTION` bırakılır; silme işlemi uygulama katmanındaki `Transaction` ile önce bağlı kayıtları temizleyerek yapılır.

```
CREATE DATABASE NetSimStudioDb;
GO
USE NetSimStudioDb;
GO

CREATE TABLE Projects (
    ProjectId         UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    ProjectName       NVARCHAR(120)    NOT NULL,
    SchemaVersion     NVARCHAR(20)     NOT NULL DEFAULT '1.0',
    TopologyType      NVARCHAR(60)     NOT NULL DEFAULT 'Custom',
    IsTemplate        BIT              NOT NULL DEFAULT 0,
    Difficulty        NVARCHAR(20)     NULL CHECK (Difficulty IN ('Beginner','Intermediate','Advanced')),
    SimulationMode    NVARCHAR(20)     NOT NULL DEFAULT 'Realtime' CHECK (SimulationMode IN ('Realtime','Simulation')),
    CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE DeviceCatalog (
    ModelCode         NVARCHAR(40)     NOT NULL PRIMARY KEY,
    DeviceType        NVARCHAR(20)     NOT NULL,
    DisplayName       NVARCHAR(80)     NOT NULL,
    DefaultPortSpec   NVARCHAR(MAX)    NOT NULL,
    MaxRackUnits      INT              NOT NULL DEFAULT 1
);

CREATE TABLE Devices (
    DeviceId          UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    ProjectId         UNIQUEIDENTIFIER NOT NULL,
    Hostname          NVARCHAR(64)     NOT NULL,
    ModelCode         NVARCHAR(40)     NOT NULL,
    PosX              FLOAT            NOT NULL DEFAULT 0,
    PosY              FLOAT            NOT NULL DEFAULT 0,
    PowerOn           BIT              NOT NULL DEFAULT 1,
    IpRoutingEnabled  BIT              NOT NULL DEFAULT 0,
    EnableSecretHash  NVARCHAR(128)    NULL,
    StartupConfigText NVARCHAR(MAX)    NULL,
    CONSTRAINT FK_Devices_Projects FOREIGN KEY (ProjectId) REFERENCES Projects(ProjectId) ON DELETE CASCADE,
    CONSTRAINT FK_Devices_Catalog  FOREIGN KEY (ModelCode) REFERENCES DeviceCatalog(ModelCode),
    CONSTRAINT UQ_Devices_Hostname UNIQUE (ProjectId, Hostname)
);

CREATE TABLE Vlans (
    ProjectId         UNIQUEIDENTIFIER NOT NULL,
    VlanId            INT              NOT NULL CHECK (VlanId BETWEEN 1 AND 4094),
    VlanName          NVARCHAR(64)     NOT NULL,
    CidrBlock         NVARCHAR(32)     NULL,
    GatewayIp         NVARCHAR(45)     NULL,
    CONSTRAINT PK_Vlans PRIMARY KEY (ProjectId, VlanId),
    CONSTRAINT FK_Vlans_Projects FOREIGN KEY (ProjectId) REFERENCES Projects(ProjectId) ON DELETE CASCADE
);

CREATE TABLE DeviceInterfaces (
    InterfaceId       UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    DeviceId          UNIQUEIDENTIFIER NOT NULL,
    Name              NVARCHAR(40)     NOT NULL,
    MacAddress        CHAR(17)         NOT NULL,
    IpAddress         NVARCHAR(45)     NULL,
    SubnetMask        NVARCHAR(45)     NULL,
    DefaultGateway    NVARCHAR(45)     NULL,
    Ipv6Address       NVARCHAR(64)     NULL,
    BandwidthMbps     INT              NOT NULL DEFAULT 1000,
    ClockRate         INT              NOT NULL DEFAULT 0,
    AdminUp           BIT              NOT NULL DEFAULT 1,
    PortMode          NVARCHAR(10)     NOT NULL DEFAULT 'Routed' CHECK (PortMode IN ('Routed','Access','Trunk')),
    AccessVlanId      INT              NOT NULL DEFAULT 1,
    NativeVlanId      INT              NOT NULL DEFAULT 1,
    TrunkAllowedCsv   NVARCHAR(255)    NOT NULL DEFAULT '1',
    CONSTRAINT FK_Ifaces_Devices FOREIGN KEY (DeviceId) REFERENCES Devices(DeviceId) ON DELETE CASCADE,
    CONSTRAINT UQ_Ifaces_Name    UNIQUE (DeviceId, Name)
);

CREATE TABLE Links (
    LinkId            UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    ProjectId         UNIQUEIDENTIFIER NOT NULL,
    CableType         NVARCHAR(30)     NOT NULL,
    SourceInterfaceId UNIQUEIDENTIFIER NOT NULL,
    TargetInterfaceId UNIQUEIDENTIFIER NOT NULL,
    LatencyMs         DECIMAL(8,2)     NOT NULL DEFAULT 1.00,
    LinkStatus        NVARCHAR(25)     NOT NULL DEFAULT 'Down',
    CONSTRAINT FK_Links_Projects FOREIGN KEY (ProjectId) REFERENCES Projects(ProjectId) ON DELETE CASCADE,
    CONSTRAINT FK_Links_SrcIf    FOREIGN KEY (SourceInterfaceId) REFERENCES DeviceInterfaces(InterfaceId) ON DELETE NO ACTION,
    CONSTRAINT FK_Links_DstIf    FOREIGN KEY (TargetInterfaceId) REFERENCES DeviceInterfaces(InterfaceId) ON DELETE NO ACTION,
    CONSTRAINT CK_Links_DiffIf   CHECK (SourceInterfaceId <> TargetInterfaceId),
    CONSTRAINT UQ_Links_SrcIf    UNIQUE (SourceInterfaceId),
    CONSTRAINT UQ_Links_DstIf    UNIQUE (TargetInterfaceId)
);

CREATE TABLE StaticRoutes (
    RouteId           UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    DeviceId          UNIQUEIDENTIFIER NOT NULL,
    NetworkIp         NVARCHAR(15)     NOT NULL,
    SubnetMask        NVARCHAR(15)     NOT NULL,
    NextHopIp         NVARCHAR(15)     NULL,
    ExitInterfaceName NVARCHAR(40)     NULL,
    AdminDistance     INT              NOT NULL DEFAULT 1,
    CONSTRAINT FK_Routes_Devices FOREIGN KEY (DeviceId) REFERENCES Devices(DeviceId) ON DELETE CASCADE
);

CREATE TABLE DhcpPools (
    PoolId            UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    DeviceId          UNIQUEIDENTIFIER NOT NULL,
    PoolName          NVARCHAR(64)     NOT NULL,
    IsEnabled         BIT              NOT NULL DEFAULT 1,
    DefaultGateway    NVARCHAR(15)     NOT NULL,
    DnsServer         NVARCHAR(15)     NULL,
    StartIp           NVARCHAR(15)     NOT NULL,
    SubnetMask        NVARCHAR(15)     NOT NULL,
    MaxUsers          INT              NOT NULL CHECK (MaxUsers > 0),
    LeaseSeconds      INT              NOT NULL DEFAULT 86400,
    CONSTRAINT FK_Dhcp_Devices FOREIGN KEY (DeviceId) REFERENCES Devices(DeviceId) ON DELETE CASCADE
);

CREATE TABLE DnsRecords (
    RecordId          UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    DeviceId          UNIQUEIDENTIFIER NOT NULL,
    HostName          NVARCHAR(128)    NOT NULL,
    RecordType        NVARCHAR(10)     NOT NULL CHECK (RecordType IN ('A','CNAME')),
    RecordValue       NVARCHAR(128)    NOT NULL,
    CONSTRAINT FK_Dns_Devices FOREIGN KEY (DeviceId) REFERENCES Devices(DeviceId) ON DELETE CASCADE
);

CREATE TABLE AssessmentRules (
    RuleId            UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    ProjectId         UNIQUEIDENTIFIER NOT NULL,
    Category          NVARCHAR(40)     NOT NULL,
    Operator          NVARCHAR(30)     NOT NULL,
    TargetHostname    NVARCHAR(64)     NOT NULL,
    ParameterJson     NVARCHAR(MAX)    NOT NULL,
    Points            INT              NOT NULL CHECK (Points > 0),
    Severity          NVARCHAR(15)     NOT NULL CHECK (Severity IN ('CRITICAL','HIGH','MEDIUM','INFO')),
    RemediationHint   NVARCHAR(300)    NOT NULL,
    CONSTRAINT FK_Rules_Projects FOREIGN KEY (ProjectId) REFERENCES Projects(ProjectId) ON DELETE CASCADE
);

CREATE TABLE AssessmentRuns (
    RunId             UNIQUEIDENTIFIER NOT NULL PRIMARY KEY DEFAULT NEWID(),
    ProjectId         UNIQUEIDENTIFIER NOT NULL,
    ExecutedAt        DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
    TotalScore        INT              NOT NULL,
    MaxScore          INT              NOT NULL,
    SummaryJson       NVARCHAR(MAX)    NULL,
    CONSTRAINT FK_Runs_Projects FOREIGN KEY (ProjectId) REFERENCES Projects(ProjectId) ON DELETE CASCADE
);

CREATE TABLE ActionLogs (
    LogId             BIGINT IDENTITY(1,1) PRIMARY KEY,
    ProjectId         UNIQUEIDENTIFIER NULL,
    Severity          NVARCHAR(15)     NOT NULL,
    ActionType        NVARCHAR(40)     NOT NULL,
    Details           NVARCHAR(500)    NOT NULL,
    CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME()
);

```

## 8. Hazır 5 Laboratuvar Senaryosu (Her Biri 100 Puan)

1. **LAB-01 — Temel Yıldız LAN ve Statik IP (`Beginner`):** `192.168.1.0/24` altında `PC2` yanlış kablo (`CrossOver`) düzeltme, `PC3` (`.12`) ve `SRV1` (`.50`) IP atama, `PC1 -> SRV1` ve `PC3 -> PC2` ping doğrulaması.

2. **LAB-02 — Çoklu Alt Ağ ve Statik Yönlendirme (`Beginner–Intermediate`):** `R1` (`10.10.1.0/24`) ↔ WAN (`172.16.0.0/30`) ↔ `R2` (`10.10.2.0/24`); `Serial0/0/0` açma, `clock rate`, iki yönlü statik rota ve `TTL == 62` ping testi.

3. **LAB-03 — Merkezi DHCP ve DNS Sunucu Kurulumu (`Intermediate`):** `SRV-CORE` (`192.168.10.10`) üzerinde DHCP havuzu (`.50`, 50 kullanıcı) ve `portal.lab -> 192.168.20.20` DNS `A` kaydı; istemcilerin otomatik IP alıp HTTP 200 alması.

4. **LAB-04 — VLAN, 802.1Q Trunk ve Router-on-a-Stick (`Intermediate–Advanced`):** `VLAN 10` (`10.20.10.0/24`) ve `VLAN 20` (`10.20.20.0/24`), Native VLAN `99`; trunk izin listesi ve `R1` `dot1Q` alt arayüzleri üzerinden VLAN'lar arası ping.

5. **LAB-05 — Kurumsal Şube, DMZ ve Firewall ACL (`Advanced`):** `HQ` (`10.30.1.0/24`), `DMZ` (`172.20.10.0/24` — `SRV-Web` `.10`, `SRV-DB` `.20`), `Branch` (`10.30.2.0/24`); varsayılan rota, herkese Web (TCP 80/443), yalnızca `HQ`'ya DB (TCP 1433) erişimi ve `Branch -> DB` engelleme.

## 9. 12 Haftalık Fazlı İş Planı ve Risk Yönetimi

| Faz | Süre | Ana Hedefler ve Görevler | Çıktı (Deliverable) | Kabul Kriteri | 
| ----- | ----- | ----- | ----- | ----- | 
| **Faz 0: Analiz & Tasarım** | Hafta 1 | Gereksinim listesi, MVP/bonus kapsam kilidi, ekran boyutları, SQL/JSON veri şeması | Mimari doküman, sınıf diyagramı, kilitli UI mockup seti | Tüm MVP ekranları ve veri alanları netleştirildi | 
| **Faz 1: Uygulama Kabuğu & Tuval** | Hafta 2–3 | `Start Hub`, ana pencere düzeni, sürükle-bırak cihaz yerleştirme, kablolama çizimi, sil/taşı/zoom | Çalışan `Logical` editör ve `.nsim`/SQL kayıt | Cihaz ekleme, bağlama, kaydetme ve geri yükleme hatasız | 
| **Faz 2: Yapılandırma & IP Planlama** | Hafta 4–5 | `Config` sekmesi, PC `IP Configuration`, IP çakışma denetimi, GUI–CLI komut önizlemesi | Cihaz yapılandırma formları ve `IpMath` doğrulama katmanı | Çakışan IP'ler tespit edilir; form verisi modele yazılır | 
| **Faz 3: Paket İletim & Simülasyon** | Hafta 6–7 | Ayrık olay kuyruğu, ARP çözümleme, L2 MAC öğrenme/flood, L3 LPM yönlendirme, TTL, ICMP `ping`/`tracert` | `Realtime`/`Simulation` geçişi, animasyon, `Event List` | Çoklu Router arası `ping`/`tracert` başarıyla tamamlanır | 
| **Faz 4: CLI & Sunucu Servisleri** | Hafta 8–9 | CLI ayrıştırıcı, `show` çıktıları, `DHCP`/`DNS`/basit `HTTP`, `OSI Model` (`PDU Information`) | Etkileşimli CLI + `Desktop` + `Services` + `PDU Inspector` | PC DHCP'den IP alıp alan adıyla sunucuya erişir | 
| **Faz 5: Doğrulama & Raporlama** | Hafta 10 | Otomatik ping matrisi, kural tabanlı kontrol listesi, `Jump to Device`, CSV/PDF rapor | `Verification & Check Results` ekranı | Eksik rota/VLAN hatası otomatik tespit edilir | 
| **Faz 6: Bonus & Test / Teslim** | Hafta 11–12 | Entegrasyon ve uç senaryo testleri, performans iyileştirme, bonuslar (`VLSM Planner`, `Physical Rack`, koyu tema), dokümantasyon | Kararlı sürüm paketi, test raporu, kullanım kılavuzu | 5 laboratuvar senaryosu geçer; kritik çökme yok | 

### Temel Riskler ve Önlemler

* **Protokol Karmaşası (Kapsam Şişmesi):** Önce ARP + ICMP + Statik Rota + DHCP/DNS çekirdeği tamamlanıp dinamik protokoller (`OSPF/RIP/BGP`) sonraki sürüme bırakılmalıdır.

* **UI–Motor Bağlantı Karmaşası:** Tuval çizimi ile `SimulationEngine` olay tabanlı (`IWorkspaceContext`) olarak ayrılmalıdır.

* **Sonsuz Paket Döngüleri:** Her pakette zorunlu `TTL` sayacı, L2 `SeenL2Visits` seti ve olay kuyruğu üst limiti (`5000`) uygulanmalıdır.

* **Performans Sorunları:** `Realtime` modda görsel animasyon kapatılıp yalnızca `Simulation` modunda aktif edilmelidir.