using NetSim.Core.Models;
using NetSim.Core.Validation;
using NetSim.Core.Simulation;
using NetSim.UI.Theme;

namespace NetSim.UI.Controls;

public sealed class ServerServicesControl : UserControl
{
    private readonly ServerServices _s;
    private static readonly string[] Names = ["HTTP", "DHCP", "DNS", "TFTP", "SYSLOG", "AAA", "NTP", "EMAIL", "FTP", "PPP"];
    private readonly Panel _editor = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = Space(22, 16, 22, 12), BackColor = Color.White };
    private readonly ErrorProvider _errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };

    public event Action? Changed;

    private readonly Device? _device;
    public ServerServicesControl(ServerServices services, Device? device = null)
    {
        _s = services;
        _device = device;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        var list = new ListBox
        {
            Dock = DockStyle.Fill, IntegralHeight = false, Font = UiFont("Segoe UI", 10.5f), BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Px(38), BackColor = ThemePalette.Canvas,
        };
        list.Items.AddRange(Names);
        list.DrawItem += (_, e) => DrawService(list, e);
        list.SelectedIndexChanged += (_, _) => Show(list.SelectedIndex);
        var side = new Panel { Dock = DockStyle.Left, Width = Px(200), BackColor = ThemePalette.Canvas, Padding = Space(10, 0, 10, 10) };
        side.Controls.Add(list);
        side.Controls.Add(new Label { Text = "SERVİSLER", Dock = DockStyle.Top, Height = Px(40), ForeColor = ThemePalette.Muted, Font = UiFont("Segoe UI", 9.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Padding = Space(6, 0, 0, 0) });
        Changed += list.Invalidate; // açık/kapalı noktaları güncel kalsın
        Controls.Add(_editor);
        Controls.Add(side);
        list.SelectedIndex = 1;
    }

    private void Notify() => Changed?.Invoke();

    private bool ServiceOn(int index) => index switch { 0 => _s.HttpEnabled, 1 => _s.DhcpEnabled, 2 => _s.DnsEnabled, _ => _s.IsEnabled(Names[index]) };

    /// <summary>Seçili servis lacivert; açık servislerde yeşil nokta.</summary>
    private void DrawService(ListBox list, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(list.BackColor)) g.FillRectangle(back, e.Bounds);
        var row = Rectangle.Inflate(e.Bounds, 0, -3);
        if (selected)
        {
            using var path = Ui.Rounded(row, 6);
            using var fill = new SolidBrush(ThemePalette.Header);
            g.FillPath(fill, path);
        }
        var enabled = ServiceOn(e.Index);
        var fore = selected ? Color.White : StudioLook.Ink;
        using var bold = new Font(list.Font, FontStyle.Bold);
        var font = selected ? bold : list.Font;
        TextRenderer.DrawText(g, Names[e.Index], font, row with { X = row.X + 10 }, fore, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        if (enabled == true)
        {
            using var dot = new SolidBrush(ThemePalette.LinkUp);
            g.FillEllipse(dot, row.Right - 22, row.Y + row.Height / 2 - 5, 10, 10);
        }
    }

    private static Control Title(string title, string subtitle)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Margin = Padding.Empty };
        panel.Controls.Add(ThemePalette.Heading(title, 15f));
        panel.Controls.Add(ThemePalette.Subtle(subtitle));
        return panel;
    }

    /// <summary>Havuzun alt ağındaki kira sayısı.</summary>
    private int ActiveLeases(DhcpPool p) =>
        IpMath.TryParseIpv4(p.StartIp, out var start) && IpMath.TryParseIpv4(p.SubnetMask, out var mask)
            ? _s.Leases.Count(l => IpMath.TryParseIpv4(l.IpAddress, out var ip) && IpMath.SameSubnet(ip, start, mask))
            : 0;

    private static Label SubTitle(string text) => new() { Text = text, Dock = DockStyle.Top, Height = Px(40), Font = UiFont("Segoe UI", 12f, FontStyle.Bold), ForeColor = ThemePalette.Text, TextAlign = ContentAlignment.BottomLeft, Padding = Space(0, 0, 0, 6) };

    /// <summary>Etiket üstte, kutu altta; üç sütunlu alan ızgarası.</summary>
    private static TableLayoutPanel Fields(params (string Label, Control Control)[] items)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, BackColor = Color.White, Padding = Space(0, 4, 0, 8) };
        for (int c = 0; c < 3; c++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
        for (int k = 0; k < items.Length; k++)
        {
            int col = k % 3, row = k / 3 * 2;
            t.Controls.Add(new Label { Text = items[k].Label, AutoSize = true, Font = UiFont("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = ThemePalette.Text, Margin = Space(0, 8, 12, 4) }, col, row);
            items[k].Control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            items[k].Control.Margin = Space(0, 0, 14, 4);
            t.Controls.Add(items[k].Control, col, row + 1);
        }
        return t;
    }

    private static FlowLayoutPanel Buttons(params Button[] buttons)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(50), BackColor = Color.White, Padding = Space(0, 6, 0, 0) };
        foreach (var b in buttons) b.Margin = Space(0, 0, 10, 0);
        bar.Controls.AddRange(buttons);
        return bar;
    }

    private void Show(int index)
    {
        if (index < 0 || index >= Names.Length) return;
        _editor.SuspendLayout();
        while (_editor.Controls.Count > 0) _editor.Controls[0].Dispose();
        _errors.Clear();
        switch (index)
        {
            case 0: BuildHttp(); break;
            case 1: BuildDhcp(); break;
            case 2: BuildDns(); break;
            default: BuildService(Names[index]); break;
        }
        _editor.ResumeLayout();
        _editor.AutoScrollPosition = Point.Empty;
    }

    private void BuildService(string name)
    {
        var hint = name switch
        {
            "TFTP" => "UDP 69 • Kimlik doğrulamasız sanal dosya aktarımı",
            "FTP" => "TCP 21 • Hesap ve yazma yetkisi denetimli aktarım",
            "SYSLOG" => "UDP 514 • İstemci günlükleri ve doğrulama olayları",
            "AAA" => "UDP 1812 • Erişim izni, yetki ve oturum kayıtları",
            "NTP" => "UDP 123 • TopoKurgu cihaz saatlerini UTC ile eşitleyin",
            "EMAIL" => "SMTP 25 ve POP3 110 • Bu sunucudaki posta kutuları",
            _ => "Çevirmeli ağ • Numara ve kullanıcı tanımlayın"
        };
        var controls = new List<Control>
        {
            Title(name + " Servisi", hint),
            OnOff(name, _s.IsEnabled(name), value => _s.Enable(name, value))
        };
        var feedback = new Label { Dock = DockStyle.Top, Height = Px(32), ForeColor = ThemePalette.Header, TextAlign = ContentAlignment.MiddleLeft };
        var grid = Grid(160);
        var accounts = Grid(145);
        void Reload()
        {
            accounts.DataSource = _s.Accounts.Select(a => new { Hesap = a.Name, Yazma = a.AllowWrite }).ToList();
            grid.DataSource = name switch
            {
                "FTP" or "TFTP" => _s.Files.Select(pair => new { Dosya = pair.Key, Karakter = pair.Value.Length }).ToList(),
                "EMAIL" => _s.Mail.Select(item => new { Gönderen = item.Sender, Alıcı = item.Recipient, Konu = item.Subject }).ToList(),
                "SYSLOG" or "AAA" => _s.Logs.AsEnumerable().Reverse().Select(record => new { Kayıt = record }).ToList(),
                _ => null
            };
        }
        Button Button(string text, Action action) => ThemePalette.FlatButton(text, UiSize(154, 35), (_, _) => action());
        void Saved(string message)
        {
            feedback.Text = message;
            Reload();
            Notify();
        }
        controls.Add(feedback);
        if (name is "EMAIL" or "PPP" or "NTP")
        {
            var value = new TextBox { AccessibleName = name + " ayarı", Text = name == "EMAIL" ? _s.MailDomain : name == "PPP" ? _s.DialNumber : (_device?.ClockOffsetSeconds ?? 0).ToString() };
            controls.Add(Fields((name == "EMAIL" ? "Posta alan adı" : name == "PPP" ? "Telefon numarası" : "UTC farkı (saniye)", value)));
            controls.Add(Buttons(Button("Ayarı kaydet", () =>
            {
                var text = value.Text.Trim();
                if (name == "NTP")
                {
                    if (_device == null || !int.TryParse(text, out int offset) || Math.Abs((long)offset) > 86400)
                    { feedback.Text = "−86400 ile 86400 arasında bir değer girin."; return; }
                    _device.ClockOffsetSeconds = offset;
                }
                else if (name == "EMAIL" && Uri.CheckHostName(text) == UriHostNameType.Dns) _s.MailDomain = text;
                else if (name == "PPP" && text.Length > 0 && text.All(char.IsAsciiDigit)) _s.DialNumber = text;
                else { feedback.Text = "Değeri kontrol edin."; return; }
                Saved("Ayar kaydedildi.");
            })));
        }
        if (name is "FTP" or "AAA" or "EMAIL" or "PPP")
        {
            var login = new TextBox { AccessibleName = "Hesap adı" };
            var password = new TextBox { AccessibleName = "Hesap parolası", UseSystemPasswordChar = true, PlaceholderText = "Deneme parolası" };
            var write = new CheckBox { Text = "FTP yazma izni", AutoSize = true };
            controls.Add(SubTitle("Ortak sunucu hesapları"));
            controls.Add(Fields(("Kullanıcı", login), ("Parola", password), ("Yetki", write)));
            controls.Add(Buttons(Button("Ekle / Güncelle", () =>
            {
                if (!LabAccounts.Save(_s, login.Text.Trim(), password.Text, write.Checked))
                { feedback.Text = "Kullanıcı adını ve parolayı kontrol edin."; return; }
                password.Clear();
                Saved("Hesap kaydedildi.");
            }), Button("Hesabı sil", () =>
            {
                if (accounts.CurrentRow?.Cells[0].Value is not string user) return;
                _s.Accounts.RemoveAll(a => a.Name == user);
                Saved("Hesap silindi.");
            })));
            controls.Add(accounts);
        }
        if (name is "FTP" or "TFTP")
        {
            var file = new TextBox();
            var text = new TextBox { Dock = DockStyle.Top, Multiline = true, Height = Px(92), ScrollBars = ScrollBars.Vertical };
            controls.Add(SubTitle("Sanal dosya deposu"));
            controls.Add(Fields(("Dosya adı", file)));
            controls.Add(text);
            controls.Add(Buttons(Button("Dosyayı kaydet", () =>
            {
                string key = file.Text.Trim();
                if (key.Length == 0 || key.IndexOfAny(['/', '\\', ':']) >= 0) { feedback.Text = "Geçersiz ad."; return; }
                _s.Files[key] = text.Text;
                Saved("Dosya kaydedildi.");
            }), Button("Dosyayı sil", () =>
            {
                if (_s.Files.Remove(file.Text.Trim())) Saved("Dosya silindi.");
            })));
            grid.CellClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && grid.Rows[e.RowIndex].Cells[0].Value is string key && _s.Files.TryGetValue(key, out var body))
                { file.Text = key; text.Text = body; }
            };
        }
        if (name is not ("NTP" or "PPP"))
        {
            controls.Add(Buttons(Button("Yenile", Reload)));
            controls.Add(grid);
        }
        else feedback.Disposed += (_, _) => grid.Dispose();
        if (!controls.Contains(accounts)) feedback.Disposed += (_, _) => accounts.Dispose();
        Stack(controls.ToArray());
        Reload();
    }

    private Control OnOff(string title, bool value, Action<bool> set)
    {
        var toggle = new ToggleSwitch { Checked = value, Margin = Space(10, 2, 0, 0) };
        toggle.CheckedChanged += (_, _) => { set(toggle.Checked); Notify(); };
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(46), BackColor = Color.White, WrapContents = false };
        row.Controls.Add(new Label { Text = "Servis:", AutoSize = true, Font = UiFont("Segoe UI", 11f), Margin = Space(0, 6, 0, 0) });
        row.Controls.Add(toggle);
        row.Paint += (_, e) => { using var pen = new Pen(ThemePalette.Border); e.Graphics.DrawLine(pen, 0, row.Height - 1, row.Width, row.Height - 1); };
        return row;
    }

    private static DataGridView Grid(int height) => ThemePalette.StyleGrid(new DataGridView
    {
        Dock = DockStyle.Top, Height = Px(height), ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false,
        BackgroundColor = Color.White, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
    });

    /// <summary>Dock=Top kontrolleri ters sırada eklenir; bu yardımcı yukarıdan aşağı sırayı korur.</summary>
    private void Stack(params Control[] controls)
    {
        foreach (var c in controls.Reverse()) _editor.Controls.Add(c);
    }

    // ---------- HTTP ----------
    private void BuildHttp()
    {
        var content = new TextBox { Multiline = true, Dock = DockStyle.Top, Height = Px(300), BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, Text = _s.HttpContent, Font = UiFont("Cascadia Mono", 9.5f) };
        content.Leave += (_, _) =>
        {
            if (content.Text == _s.HttpContent) return;
            _s.HttpContent = content.Text;
            Notify();
        };
        var ports = new TextBox { AccessibleName = "Ek TCP portları", Text = string.Join(", ", _s.TcpListeners),
            PlaceholderText = "1433, 8080", Width = Px(185), Margin = Space(0, 6, 10, 0) };
        var result = new Label { AutoSize = true, Margin = Space(4, 9, 0, 0) };
        var save = ThemePalette.PrimaryButton("Portları uygula", UiSize(155, 36), (_, _) =>
        {
            var values = new SortedSet<int>();
            foreach (var token in ports.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(token, out int port) || !ServerServices.IsCustomPort(port))
                {
                    result.ForeColor = Color.Firebrick;
                    result.Text = "Geçersiz veya ayrılmış port";
                    return;
                }
                values.Add(port);
            }
            _s.TcpListeners = values.ToList();
            ports.Text = string.Join(", ", values);
            result.ForeColor = ThemePalette.LinkUp;
            result.Text = "Kaydedildi";
            Notify();
        });
        var bar = Buttons(save);
        bar.Controls.Add(ports);
        bar.Controls.SetChildIndex(ports, 0);
        bar.Controls.Add(result);
        content.Height = Px(170);
        Stack(Title("HTTP ve TCP portları", "HTTP açıldığında 80 ve 443 numaralı portlar dinlenir."), OnOff("HTTP", _s.HttpEnabled, v => _s.HttpEnabled = v),
            SubTitle("index.html"), content, SubTitle("Ek TCP portları"),
            new Label { Dock = DockStyle.Top, Height = Px(44), Text = "1–65535 aralığındaki portları virgülle ayırın. 21, 25, 80, 110 ve 443 servislerden yönetilir." }, bar);
    }

    // ---------- DHCP ----------
    private sealed class AddressField : TableLayoutPanel
    {
        private readonly TextBox[] _boxes = new TextBox[4];
        private bool _updating;

        public AddressField()
        {
            AutoSize = true;
            ColumnCount = 7;
            RowCount = 1;
            for (int n = 0; n < 4; n++)
            {
                int index = n;
                if (n > 0)
                {
                    ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(10)));
                    Controls.Add(new Label { Text = ".", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty }, n * 2 - 1, 0);
                }
                ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
                var box = _boxes[n] = new TextBox { TextAlign = HorizontalAlignment.Center, Dock = DockStyle.Fill, Margin = Padding.Empty, MaxLength = 15 };
                Controls.Add(box, n * 2, 0);
                void Advance()
                {
                    if (index == 3) return;
                    _boxes[index + 1].Focus();
                    _boxes[index + 1].SelectAll();
                }
                box.KeyPress += (_, e) =>
                {
                    if (e.KeyChar == '.') { e.Handled = true; Advance(); }
                    else if (!char.IsControl(e.KeyChar) && (!char.IsAsciiDigit(e.KeyChar) || box.TextLength - box.SelectionLength >= 3)) e.Handled = true;
                };
                box.TextChanged += (_, _) =>
                {
                    if (_updating) return;
                    if (IpMath.TryParseIpv4(box.Text, out var ip)) Address = IpMath.FormatIpv4(ip);
                    else if (box.Focused && box.TextLength == 3) Advance();
                };
            }
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string Address
        {
            get => _boxes.All(b => b.TextLength == 0) ? "" : string.Join(".", _boxes.Select(b => b.Text));
            set
            {
                _updating = true;
                var parts = value.Split('.');
                for (int n = 0; n < 4; n++) _boxes[n].Text = parts.ElementAtOrDefault(n) ?? "";
                _updating = false;
            }
        }
    }

    private void BuildDhcp()
    {
        var name = new ComboBox { Text = "serverPool", DropDownStyle = ComboBoxStyle.DropDown };
        var gw = new TextBox();
        var dns = new TextBox();
        var start = new AddressField();
        var mask = new AddressField { Address = "255.255.255.0" };
        var max = new NumericUpDown { Minimum = 1, Maximum = 65534, Value = 50 };
        var active = new CheckBox { Text = "Etkin", Checked = true, AutoSize = true, Margin = Space(8, 7, 0, 0) };
        var pools = Grid(140);
        pools.Font = UiFont("Segoe UI", 8.4f);
        pools.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex >= 0 && pools.Columns[e.ColumnIndex].Name == "Durum" && e.CellStyle != null)
                {
                    e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor = e.Value?.ToString() == "● Açık" ? (StudioLook.Dark ? Color.LightGreen : Color.SeaGreen) : StudioLook.Hint;
                    e.Value = Lang.T(e.Value?.ToString() ?? "");
                }
        };
        var leases = Grid(120);
        name.SelectionChangeCommitted += (_, _) =>
        {
            if (name.SelectedIndex < 0 || name.SelectedIndex >= pools.Rows.Count) return;
            pools.CurrentCell = pools.Rows[name.SelectedIndex].Cells[0];
            SelectPool(name.SelectedIndex);
        };
        void Refresh()
        {
            name.Items.Clear();
            name.Items.AddRange(_s.DhcpPools.Select(p => p.PoolName).ToArray());
            pools.DataSource = _s.DhcpPools.Select(p => new { Havuz = p.PoolName, AğGeçidi = p.DefaultGateway, DNS = p.DnsServer, Başlangıç = p.StartIp, Maske = p.SubnetMask, Limit = p.MaxUsers, AktifKira = ActiveLeases(p), Durum = p.IsEnabled ? "● Açık" : "Kapalı" }).ToList();
            leases.DataSource = _s.Leases.Select(l => new { Cihaz = l.Hostname, MAC = l.MacAddress, IP = l.IpAddress }).ToList();
        }
        pools.SelectionChanged += (_, _) =>
        {
            if (pools.CurrentRow is not { Index: var i } || i >= _s.DhcpPools.Count) return;
            SelectPool(i);
        };
        void SelectPool(int i)
        {
            var p = _s.DhcpPools[i];
            active.Checked = p.IsEnabled;
            (name.Text, gw.Text, dns.Text, start.Address, mask.Address, max.Value) = (p.PoolName, p.DefaultGateway, p.DnsServer ?? "", p.StartIp, p.SubnetMask, Math.Clamp(p.MaxUsers, 1, 65534));
        }

        DhcpPool Read() => new()
        {
            PoolName = name.Text.Trim(), IsEnabled = active.Checked, DefaultGateway = gw.Text.Trim(), DnsServer = ThemePalette.Blank(dns.Text),
            StartIp = start.Address.Trim(), SubnetMask = mask.Address.Trim(), MaxUsers = (int)max.Value,
        };
        void Save(bool add)
        {
            var pool = Read();
            var error = pool.PoolName.Length == 0 ? "Havuz adı boş olamaz." : TopologyValidator.CheckDhcpPool(pool);
            _errors.SetError(max, Lang.T(error ?? ""));
            if (error is not null) return;
            int existing = _s.DhcpPools.FindIndex(p => p.PoolName.Equals(pool.PoolName, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0) _s.DhcpPools[existing] = pool;
            else if (add) _s.DhcpPools.Add(pool);
            else { _errors.SetError(max, Lang.T($"'{pool.PoolName}' adlı havuz yok; Ekle düğmesini kullanın.")); return; }
            Refresh();
            Notify();
        }

        var buttons = Buttons(
            ThemePalette.PrimaryButton("Kaydet", UiSize(90, 36), (_, _) => Save(add: false)),
            ThemePalette.PrimaryButton("Ekle", UiSize(90, 36), (_, _) => Save(add: true), ThemePalette.LinkUp),
            ThemePalette.FlatButton("Kaldır", UiSize(90, 36), (_, _) =>
            {
                if (pools.CurrentRow is not { Index: var i } || i >= _s.DhcpPools.Count) return;
                _s.DhcpPools.RemoveAt(i);
                Refresh();
                Notify();
            }),
            ThemePalette.FlatButton("Temizle", UiSize(90, 36), (_, _) =>
            {
                name.Text = "";
                gw.Clear();
                dns.Clear();
                start.Address = "";
                _errors.Clear();
            }));
        buttons.Controls.Add(active);
        var banner = new Panel { Dock = DockStyle.Top, Height = Px(112) };
        var records = new Card { Dock = DockStyle.Right, Width = Px(252), BackColor = ThemePalette.Canvas };
        var summary = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, Text = "DNS Kayıtları (A)\n" +
            string.Join("\n", _s.DnsRecords.Where(r => r.RecordType == "A").Take(2).Select(r => $"{r.HostName}  →  {r.RecordValue}").DefaultIfEmpty("Kayıt yok")) };
        records.Controls.Add(summary);
        banner.Controls.Add(OnOff("DHCP", _s.DhcpEnabled, v => _s.DhcpEnabled = v));
        banner.Controls.Add(Title("DHCP Servis Yapılandırması", "IPv4 adres havuzu ataması"));
        banner.Controls.Add(records);
        Stack(banner,
            Fields(("Havuz Adı", name), ("Varsayılan Ağ Geçidi", gw), ("DNS Sunucusu", dns), ("Başlangıç IP Adresi", start), ("Alt Ağ Maskesi", mask), ("En Fazla Kullanıcı", max)),
            buttons, SubTitle("Adres Havuzları"), pools, SubTitle("Kiralanan Adresler (leases)"), leases);
        Refresh();
    }

    // ---------- DNS ----------
    private void BuildDns()
    {
        var host = new TextBox();
        var type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Items = { "A", "AAAA", "CNAME" }, SelectedIndex = 0 };
        var value = new TextBox();
        var records = Grid(180);
        void Refresh() => records.DataSource = _s.DnsRecords.Select(r => new { Ad = r.HostName, Tür = r.RecordType, Değer = r.RecordValue }).ToList();

        var buttons = Buttons(
            ThemePalette.PrimaryButton("Ekle", UiSize(90, 36), (_, _) =>
            {
                string n = host.Text.Trim().TrimEnd('.'), v = value.Text.Trim(), t = (string)type.SelectedItem!;
                string? error = n.Length == 0 || n.Contains(' ') ? "Geçerli bir alan adı girin."
                    : t == "A" && !IpMath.TryParseIpv4(v, out _) ? $"'{v}' geçerli bir IPv4 değil."
                    : t == "AAAA" && Ipv6.Address(v) == null ? "Geçerli bir IPv6 adresi girin."
                    : t == "CNAME" && v.Length == 0 ? "CNAME hedef adı boş olamaz."
                    : _s.DnsRecords.Any(r => r.HostName.Equals(n, StringComparison.OrdinalIgnoreCase) && (r.RecordType == t || r.RecordType == "CNAME" || t == "CNAME")) ? $"'{n}' için kayıt zaten var."
                    : null;
                _errors.SetError(value, Lang.T(error ?? ""));
                if (error is not null) return;
                _s.DnsRecords.Add(new DnsRecord { HostName = n, RecordType = t, RecordValue = v });
                host.Clear();
                value.Clear();
                Refresh();
                Notify();
            }, ThemePalette.LinkUp),
            ThemePalette.FlatButton("Kaldır", UiSize(90, 36), (_, _) =>
            {
                if (records.CurrentRow is not { Index: var i } || i >= _s.DnsRecords.Count) return;
                _s.DnsRecords.RemoveAt(i);
                Refresh();
                Notify();
            }));
        Stack(Title("DNS Servis Yapılandırması", "Alan adı → IPv4 (A), IPv6 (AAAA) ve takma ad (CNAME) kayıtları"), OnOff("DNS", _s.DnsEnabled, v => _s.DnsEnabled = v),
            Fields(("Ad", host), ("Tür", type), ("Adres / Ana Bilgisayar Adı", value)), buttons, SubTitle("DNS Kayıtları"), records);
        Refresh();
    }
}
