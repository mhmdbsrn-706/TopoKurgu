using System.Text.RegularExpressions;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using NetSim.UI.Controls;
using NetSim.UI.Theme;
using static NetSim.UI.Theme.ThemePalette;
using LinkState = NetSim.Core.Enums.LinkState;

namespace NetSim.UI.Forms;

/// <summary>Alt Alan 4: Uç cihaz Desktop: IP Configuration, Command Prompt, Web Browser; sunucuda Services.</summary>
public sealed class PcDesktopForm : StudioForm
{
    private readonly Device _device;
    private readonly Project _project;
    private readonly SimulationEngine _engine;
    private readonly NetworkInterface _nic;
    private readonly ErrorProvider _errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
    private readonly ToolStripStatusLabel _link = new(), _speed = new(), _duplex = new();
    private readonly Panel _body = new() { Dock = DockStyle.Fill, BackColor = ThemePalette.Canvas, Padding = Space(16, 4, 16, 12) };
    private readonly Panel _ipCard = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = Space(4, 8, 4, 4), BackColor = Color.White };
    private Label _header = null!;

    public event Action? Changed;
    /// <summary>Komut/Browser/DHCP trafiği: Simulation modunda oynatılır.</summary>
    public event Action<IReadOnlyList<SimulationEvent>>? Traffic;

    public PcDesktopForm(Device device, Project project, SimulationEngine engine)
    {
        _device = device;
        _project = project;
        _engine = engine;
        _nic = device.Interfaces.First(i => i.Media == PortMedia.Copper);
        Size = UiSize(1210, 856);
        MinimumSize = UiSize(960, 620);
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 9.5f);
        BackColor = ThemePalette.Canvas;
        var headerBar = HeaderBar("", out _header);
        if (device.Services != null) { headerBar.BackColor = ThemePalette.Panel; _header.ForeColor = ThemePalette.Text; }
        UpdateTitle();

        var shell = new HostCommandSession(device, engine);
        var prompt = new TerminalControl(() => shell.Prompt, shell.Execute, "TopoKurgu PC Komut Satırı 1.0\nKomutlar için: help\n");
        prompt.Executed += r =>
        {
            if (r.Events is { Count: > 0 } events) Traffic?.Invoke(events);
            if (r.Changed) { Notify(); RebuildIpCard(); }
        };
        var promptCard = DarkCard("Komut İstemi");

        // IP Configuration: solda ayar kartı, sağda komut satırı (tasarımdaki yan yana görünüm)
        var ipCard = new Card { Dock = DockStyle.Fill, Padding = Space(2) };
        _ipCard.Padding = Space(16, 12, 12, 4);
        ipCard.Controls.Add(_ipCard);
        ipCard.Controls.Add(new Label { Dock = DockStyle.Top, BackColor = ThemePalette.Panel, ForeColor = ThemePalette.Text,
            Text = "  ⚙  IP Yapılandırması", Font = UiFont("Segoe UI", 11f, FontStyle.Bold), Height = Px(44), TextAlign = ContentAlignment.MiddleLeft });
        var ipView = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = ThemePalette.Canvas };
        ipView.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        ipView.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        ipView.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        ipView.Controls.Add(ipCard, 0, 0);
        ipView.Controls.Add(promptCard, 1, 0);
        ipCard.Margin = Space(0, 0, 10, 0);
        promptCard.Margin = Space(10, 0, 0, 0);
        promptCard.Controls.Add(prompt);
        prompt.BringToFront();
        var terminalView = new Panel { Dock = DockStyle.Fill, Padding = Space(16, 0, 16, 16) };
        var cableView = new Panel { Dock = DockStyle.Fill };
        var remoteView = BuildRemoteClient();
        var modes = new TabStrip("Konsol kablosu", "Uzak terminal");
        modes.Selected += index =>
        {
            cableView.Visible = index == 0;
            remoteView.Visible = index == 1;
            if (index == 0) BuildConsole(cableView);
        };
        terminalView.Controls.AddRange([cableView, remoteView, modes]);
        modes.Select(0);

        var notes = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, PlaceholderText = "Bu oturum için notlar…" };
        var packet = CommandView(shell, true);
        var script = CommandView(shell, false);
        var servicesView = device.Services == null ? null : new ServerServicesControl(device.Services, device);
        if (servicesView != null) servicesView.Changed += Notify;
        Control Client(string mode) => new ClientServicesControl(device, project, engine, mode, Notify, events => Traffic?.Invoke(events));
        var apps = new (string Glyph, string Name, Control View)[]
        {
            ("\uE839", "IP Ayarları", ipView), ("\uE702", "Çevirmeli Ağ", Client("Çevirmeli Ağ")), ("\uE7F4", "Terminal", terminalView),
            ("\uE756", "Komut İstemi", ipView), ("\uE774", "Web Tarayıcı", BuildBrowser()), ("\uE715", "E-posta", Client("E-posta")),
            ("\uE70B", "Metin Editörü", notes), ("\uE8DA", "Paket Oluştur", packet),
            ("\uE774", "Ağ Servisleri", Client(device.Type == DeviceType.Printer ? "Yazıcı" : "FTP"))
        };

        var launcher = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(116), Padding = Space(16, 12, 16, 8), BackColor = ThemePalette.Canvas };
        launcher.WrapContents = false;
        
        var buttons = new List<IconButton>();
        void ShowApp(IconButton b, Control view)
        {
            foreach (var other in buttons) other.Active = other == b;
            if (view == ipView && _body.Controls.Contains(view))
            {
                if (b == buttons[3]) prompt.FocusInput();
                else _ipCard.SelectNextControl(null, true, true, true, true);
                return;
            }
            if (view == ipView && _ipCard.Controls.Count == 0) RebuildIpCard();
            if (view == terminalView && modes.Index == 0) BuildConsole(cableView);
            _body.Controls.Clear();
            _body.Controls.Add(view);
        }
        foreach (var (glyph, name, view) in apps)
        {
            var b = new IconButton(glyph, name, UiSize(120, 92)) { GlyphSize = 19f, Bordered = true, Margin = Space(0, 0, 10, 0) };
            b.Click += (_, _) => ShowApp(b, view);
            buttons.Add(b);
            launcher.Controls.Add(b);
        }

        launcher.SizeChanged += (_, _) =>
        {
            foreach (var button in buttons) button.Width = Math.Max(92, (launcher.ClientSize.Width - 32) / apps.Length - 10);
        };
        var tabs = servicesView == null
            ? new TabStrip("Fiziksel", "Yapılandırma", "Masaüstü", "Programlama", "Öznitelikler")
            : new TabStrip("Fiziksel", "Yapılandırma", "Servisler", "Masaüstü", "Öznitelikler");
        if (servicesView != null) tabs.UseFilledSelection();
        tabs.Selected += index =>
        {
            launcher.Visible = index == (servicesView == null ? 2 : 3);
            if (_body.Controls.Count > 0 && _body.Controls[0].Tag is string tag && tag == "overview") _body.Controls[0].Dispose();
            _body.Controls.Clear();
            if (index is 0 or 4)
            {
                var overview = DeviceOverview.Build(device, project, index == 0, Notify);
                overview.Tag = "overview";
                _body.Controls.Add(overview);
            }
            else if (index == 2 && servicesView != null) _body.Controls.Add(servicesView);
            else if (index == 3 && servicesView == null) _body.Controls.Add(script);
            else ShowApp(buttons[index == 1 ? 0 : 3], ipView);
        };
        Disposed += (_, _) =>
        {
            foreach (var view in apps.Select(app => app.View).Distinct()) view?.Dispose();
            servicesView?.Dispose();
            script.Dispose();
            
            _errors.Dispose();
        };
        Controls.Add(_body);
        Controls.Add(launcher);
        Controls.Add(tabs);
        Controls.Add(headerBar);
        Controls.Add(StatusBar(_link, _speed, _duplex));
        Activated += (_, _) => RefreshState(); // kablo/karşı uç değişmiş olabilir
        tabs.Select(2);
        RefreshState();
    }

    private Control CommandView(HostCommandSession session, bool packet)
    {
        var panel = new Card { Dock = DockStyle.Fill };
        var input = new TextBox { Dock = DockStyle.Top, Multiline = !packet, Height = packet ? 32 : 128, ScrollBars = packet ? ScrollBars.None : ScrollBars.Vertical,
            PlaceholderText = packet ? "Hedef IPv4 / IPv6 adresi veya DNS adı" : "Her satıra bir komut yazın. Örnek: ipconfig" };
        var output = ConsoleBox();
        var run = PrimaryButton(packet ? "ICMP gönder" : "Komutları çalıştır", UiSize(184, 38), (_, _) =>
        {
            output.Clear();
            var events = new List<SimulationEvent>();
            foreach (var line in packet ? new[] { "ping " + input.Text } : input.Lines)
            {
                var result = session.Execute(line);
                output.AppendText(session.Prompt + line + "\n" + result.Output + "\n");
                if (result.Events != null) events.AddRange(result.Events);
                if (result.Changed) Notify();
            }
            if (events.Count > 0) Traffic?.Invoke(events);
        });
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(50) };
        actions.Controls.Add(run);
        panel.Controls.Add(output);
        panel.Controls.Add(actions);
        panel.Controls.Add(input);
        return panel;
    }

    private Device? _consolePeer;

    /// <summary>Packet Tracer Desktop → Terminal: RS232 portundan konsol kablosuyla bağlı cihazın CLI'si.</summary>
    private Control BuildRemoteClient()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Padding = Space(7, 8, 0, 6), AutoSize = true };
        TextBox Box(string name, int width) => new() { Width = Px(width), PlaceholderText = name, AccessibleName = name, Margin = Space(5, 7, 5, 5) };
        var ip = Box("Hedef IPv4", 181);
        var user = Box("Kullanıcı adı", 159);
        var password = Box("Deneme parolası", 188);
        password.UseSystemPasswordChar = true;
        var status = new Label { Dock = DockStyle.Top, Height = Px(43), Padding = Space(12, 6, 4, 0), ForeColor = Muted,
            Text = "Hedef cihazda Uzak terminal erişimini açın. Yalnızca proje içindeki adreslere bağlanılır." };
        var body = new Panel { Dock = DockStyle.Fill, BackColor = Nav };
        var session = new RemoteTerminal(_project, _engine, _device);
        void CloseSession()
        {
            session.Close();
            while (body.Controls.Count > 0) body.Controls[0].Dispose();
            password.Clear();
            status.Text = "Bağlantı kapalı.";
        }
        var connect = PrimaryButton("Bağlan", UiSize(113, 36), (_, _) =>
        {
            var result = session.Connect(ip.Text, user.Text, password.Text);
            password.Clear();
            while (body.Controls.Count > 0) body.Controls[0].Dispose();
            if (result.Events != null) Traffic?.Invoke(result.Events);
            status.Text = result.Output;
            status.ForeColor = session.Connected ? LinkUp : Color.Firebrick;
            if (!session.Connected) return;
            var terminal = new TerminalControl(() => session.Prompt, session.Execute, result.Output);
            terminal.Executed += response =>
            {
                if (response.Events != null) Traffic?.Invoke(response.Events);
                if (response.Changed) Notify();
                if (!session.Connected) { status.Text = response.Output; terminal.Enabled = false; }
            };
            body.Controls.Add(terminal);
            terminal.FocusInput();
        });
        var close = FlatButton("Bağlantıyı kes", UiSize(150, 36), (_, _) => CloseSession());
        bar.Controls.AddRange([ip, user, password, connect, close]);
        panel.Controls.AddRange([body, status, bar]);
        panel.Disposed += (_, _) => session.Close();
        return panel;
    }

    private void BuildConsole(Panel host)
    {
        var rs232 = _device.Interfaces.FirstOrDefault(i => i.Media == PortMedia.Rs232);
        var link = rs232 is null ? null : _project.FindLink(rs232.InterfaceId);
        var peer = link is { CableType: CableType.Console } && _project.FindInterfaceOwner(link.PeerOf(rs232!.InterfaceId)) is var (d, pi) && pi.Media == PortMedia.Console ? d : null;
        if (peer is not null && peer == _consolePeer && host.Controls.Count > 0) return; // oturum (mod, geçmiş) korunur
        _consolePeer = peer;
        host.Controls.Clear();
        if (peer is null)
        {
            host.Controls.Add(new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = ThemePalette.Muted, Font = UiFont("Segoe UI", 11f),
                Text = "Terminal için bu cihazın RS232 portunu bir router/switch'in Console portuna\nKonsol kablosuyla (açık mavi) bağlayın.\n\nTerminal ayarı: 9600 bps • 8 veri biti • eşlik yok • 1 durma biti",
            });
            return;
        }
        var session = new TerminalSession(peer, _project, _engine);
        var cli = new TerminalControl(() => session.Prompt, session.Execute, $"{peer.Hostname} — konsol bağlantısı (9600 8N1)\nBaşlamak için ENTER tuşuna basın.\n") { Dock = DockStyle.Fill };
        cli.Executed += r =>
        {
            if (r.Events is { Count: > 0 } events) Traffic?.Invoke(events);
            if (r.Changed) Notify();
        };
        var card = DarkCard($"Terminal — {peer.Hostname}");
        card.Controls.Add(cli);
        cli.BringToFront();
        host.Controls.Add(card);
    }

    /// <summary>Koyu başlıklı konsol kartı (tasarımdaki Command Prompt paneli).</summary>
    private static Panel DarkCard(string title)
    {
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Nav, Padding = Space(1) };
        card.Controls.Add(new Label
        {
            Text = "▣  " + title, Dock = DockStyle.Top, Height = Px(44), ForeColor = Color.White, BackColor = Color.FromArgb(30, 41, 59),
            Font = UiFont("Segoe UI", 12f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Padding = Space(14, 0, 0, 0),
        });
        return card;
    }

    private void RebuildIpCard()
    {
        while (_ipCard.Controls.Count > 0) _ipCard.Controls[0].Dispose();
        _errors.Clear();
        _ipCard.Controls.Add(BuildIpCard());
    }

    private Control BuildBrowser()
    {
        var url = new TextBox { Dock = DockStyle.Fill, Text = "http://", Font = UiFont("Segoe UI", 10.5f) };
        var page = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.White, BorderStyle = BorderStyle.None, Font = UiFont("Segoe UI", 11f) };
        void Go()
        {
            var r = _engine.Browse(_device, url.Text);
            page.Text = r.Success ? $"{r.Message}\n\n{HtmlToText(r.Body ?? "")}" : r.Message;
            if (r.Events.Count > 0) Traffic?.Invoke(r.Events);
        }
        url.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(); } };
        var bar = new Panel { Dock = DockStyle.Top, Height = Px(42), Padding = Space(8, 6, 8, 6), BackColor = ThemePalette.Panel };
        bar.Controls.Add(url);
        var go = FlatButton("Git", UiSize(60, 30), (_, _) => Go());
        go.Dock = DockStyle.Right;
        bar.Controls.Add(go);
        var view = new Panel { Dock = DockStyle.Fill, Padding = Space(0, 0, 0, 0) };
        view.Controls.Add(page);
        view.Controls.Add(bar);
        return view;
    }

    // shortcut: gerçek HTML render yok; etiketler atılıp düz metin gösterilir (WebView2 ileri faz)
    private static string HtmlToText(string html) =>
        System.Net.WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(html, @"<\s*(br|/p|/h\d|/li|/div)\s*/?>", "\n", RegexOptions.IgnoreCase), "<[^>]+>", "")).Trim();

    private void UpdateTitle()
    {
        Text = $"{_device.Hostname} — {(_device.Services == null ? "Masaüstü" : "Sunucu Yapılandırması")}";
        if (_header is not null) _header.Text = _device.Services != null ? Text : _nic.IpAddress is { } ip ? $"{_device.Hostname} ({ip})" : _device.Hostname;
    }

    private TableLayoutPanel BuildIpCard()
    {
        var isStatic = new RadioButton { Text = "Statik", Checked = !_nic.DhcpEnabled, AutoSize = true };
        var dhcp = new RadioButton { Text = "DHCP", Checked = _nic.DhcpEnabled, AutoSize = true };
        var mode = new FlowLayoutPanel { AutoSize = true, Controls = { dhcp, isStatic } };

        var ip = new TextBox { Text = _nic.IpAddress, Width = Px(200) };
        var mask = new TextBox { Text = _nic.SubnetMask, Width = Px(200) };
        var gw = new TextBox { Text = _nic.DefaultGateway, Width = Px(200) };
        var dns = new TextBox { Text = _device.DnsServer, Width = Px(200) };

        void Apply()
        {
            if (string.IsNullOrWhiteSpace(mask.Text) && IpMath.TryParseIpv4(ip.Text, out var a))
                mask.Text = (a >> 24) < 128 ? "255.0.0.0" : (a >> 24) < 192 ? "255.255.0.0" : "255.255.255.0";

            var ipError = TopologyValidator.CheckInterfaceIp(_device, _nic, ip.Text, mask.Text);
            _errors.SetError(mask, Lang.T(ipError ?? ""));
            bool gwParses = string.IsNullOrWhiteSpace(gw.Text) || IpMath.TryParseIpv4(gw.Text, out _);
            bool dnsParses = string.IsNullOrWhiteSpace(dns.Text) || IpMath.TryParseIpv4(dns.Text, out _);
            _errors.SetError(gw, Lang.T(TopologyValidator.CheckGateway(ip.Text, mask.Text, gw.Text) ?? "")); // Off-Subnet yalnız uyarı
            _errors.SetError(dns, Lang.T(dnsParses ? "" : $"'{dns.Text}' geçerli bir IPv4 değil."));
            if (ipError is not null || !gwParses || !dnsParses) return;

            string? newIp = Blank(ip.Text), newMask = Blank(mask.Text), newGw = Blank(gw.Text), newDns = Blank(dns.Text);
            if (newIp == _nic.IpAddress && newMask == _nic.SubnetMask && newGw == _nic.DefaultGateway && newDns == _device.DnsServer) return;
            _device.SetIp(_nic.Name, newIp, newMask, newGw);
            _device.DnsServer = newDns;

            var owner = _project.Devices.SelectMany(d => d.Interfaces.Select(i => (d, i)))
                .FirstOrDefault(x => x.i != _nic && newIp is not null && x.i.IpAddress == newIp);
            _errors.SetError(ip, Lang.T(owner.d is null ? "" : $"IP çakışması: {owner.d.Hostname} {owner.i.Name} aynı adrese sahip."));
            Notify();
        }
        foreach (var box in new[] { ip, mask, gw, dns }) OnCommit(box, Apply);

        void SetReadOnly() { foreach (var box in new[] { ip, mask, gw, dns }) box.ReadOnly = _nic.DhcpEnabled; }
        SetReadOnly();
        isStatic.CheckedChanged += (_, _) =>
        {
            if (!isStatic.Checked || !_nic.DhcpEnabled) return;
            _nic.DhcpEnabled = false;
            SetReadOnly();
            _errors.SetError(mode, Lang.T(""));
            Notify();
        };
        dhcp.Click += (_, _) => // zaten DHCP'deyken tıklamak da yeniden ister (Packet Tracer davranışı)
        {
            _nic.DhcpEnabled = true;
            SetReadOnly();
            var r = _engine.RenewDhcp(_device); // DORA; başarısızsa eski adres kalır
            if (r.Events.Count > 0) Traffic?.Invoke(r.Events);
            _errors.SetError(mode, Lang.T(r.Success ? "" : r.Message));
            (ip.Text, mask.Text, gw.Text, dns.Text) = (_nic.IpAddress, _nic.SubnetMask, _nic.DefaultGateway, _device.DnsServer);
            Notify();
        };

        var v6 = Ipv6Editor.Build(_device, _nic, _engine, Notify, events => Traffic?.Invoke(events));
        var apply = FlatButton("Değişiklikleri Uygula", UiSize(202, 38), (_, _) => Apply());
        var table = FieldTable("IPv4 Yapılandırması",
        [
            ("Adresleme Yöntemi", mode),
            ("IPv4 Adresi", ip),
            ("Alt Ağ Maskesi", mask),
            ("Varsayılan Ağ Geçidi", gw),
            ("DNS Sunucusu", dns),
            ("", v6),
            ("", apply),
        ]);
        apply.Anchor = AnchorStyles.Right;
        apply.Margin = Space(3, 6, 22, 3);
        v6.Margin = Space(3, 6, 3, 3);
        table.ColumnStyles[0].Width = Px(188);
        foreach (var box in new[] { ip, mask, gw, dns })
        {
            box.Margin = Space(3, 6, 22, 6);
            box.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        }
        return table;
    }

    private void Notify()
    {
        Changed?.Invoke();
        RefreshState();
    }

    private void RefreshState()
    {
        var link = _project.FindLink(_nic.InterfaceId);
        var state = link is null ? LinkState.Down : CableCompatibility.EvaluateLink(_project, link);
        bool up = CableCompatibility.IsForwarding(state);
        _link.Text = link is null ? "●  Bağlantı Yok (kablo yok)" : up ? "●  Bağlantı Açık" : $"●  Bağlantı: {LinkName(state)}";
        _link.ForeColor = up ? LinkUp : LinkDown;
        _speed.Text = up ? $"{_nic.BandwidthMbps} Mbps" : "-";
        _duplex.Text = up ? (_nic.Duplex == DuplexMode.Half ? "Yarı Çift Yönlü" : "Tam Çift Yönlü") : "";

        UpdateTitle();
    }
}
