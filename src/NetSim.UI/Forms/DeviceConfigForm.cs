using System.ComponentModel;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.UI.Controls;
using NetSim.Core.Validation;
using NetSim.UI.Theme;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

/// <summary>
/// Alt Alan 3: Router/Switch/Hub Config penceresi. Sol ağaç (GLOBAL, ROUTING, SWITCHING, INTERFACE),
/// sağda editör; her değişiklik alt konsolda eşdeğer IOS komutlarını üretir.
/// </summary>
public sealed partial class DeviceConfigForm : StudioForm
{
    private static readonly int[] ClockRates = [0, 9600, 19200, 56000, 64000, 128000, 512000, 1000000, 2000000];

    private readonly Device _device;
    private readonly Project _project;
    private readonly SimulationEngine _engine;
    private readonly TreeView _tree = new()
    {
        Dock = DockStyle.Fill, HideSelection = false, BorderStyle = BorderStyle.None, Font = UiFont("Segoe UI", 10f), FullRowSelect = false,
        ShowLines = false, ItemHeight = Px(34), Indent = Px(14), DrawMode = TreeViewDrawMode.OwnerDrawText, BackColor = Color.White,
    };
    private readonly Panel _editor = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = Space(20, 14, 20, 12), BackColor = Color.White };
    private readonly Label _heading = new() { AutoSize = true, Font = UiFont("Segoe UI", 14f, FontStyle.Bold), ForeColor = ThemePalette.Text, Location = new Point(64, 10) };
    private readonly RichTextBox _console = ConsoleBox();
    private readonly RichTextBox _running = ConsoleBox();
    private readonly Label _nvram = new() { AutoSize = true, Margin = Space(12, 10, 3, 3) };
    private readonly ErrorProvider _errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };

    public event Action? Changed;
    public event Action<IReadOnlyList<SimulationEvent>>? Traffic;

    public DeviceConfigForm(Device device, Project project, SimulationEngine engine)
    {
        _device = device;
        _project = project;
        _engine = engine;
        Size = UiSize(1060, 898);
        MinimumSize = UiSize(930, 636);
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 9.5f);
        UpdateTitle();

        var right = new SplitContainer { Size = UiSize(700, 540), Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2, SplitterDistance = Px(410), Dock = DockStyle.Fill, BackColor = ThemePalette.Border, SplitterWidth = 1 };
        right.Panel1.Controls.Add(_editor);
        right.Panel2.BackColor = Color.White;
        right.Panel2.Padding = Space(20, 0, 20, 12);
        right.Panel2.Controls.Add(_console);
        right.Panel2.Controls.Add(new Label { Text = "Eşdeğer IOS Komutları (salt okunur)", Dock = DockStyle.Top, Height = Px(28), BackColor = Color.White, ForeColor = Muted, Padding = Space(20, 6, 0, 0) });

        var split = new SplitContainer { Size = UiSize(920, 540), FixedPanel = FixedPanel.Panel1, SplitterDistance = Px(258), Dock = DockStyle.Fill, BackColor = ThemePalette.Border, SplitterWidth = 1 };
        var treeHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = Space(10, 10, 6, 6) };
        treeHost.Controls.Add(_tree);
        split.Panel1.Controls.Add(treeHost);
        split.Panel2.Controls.Add(right);
        _tree.DrawNode += DrawTreeNode;

        var session = new TerminalSession(device, project, engine);
        var cli = new TerminalControl(() => session.Prompt, session.Execute, $"{device.Hostname} IOS Komut Satırı Arayüzü\nBaşlamak için ENTER tuşuna basın.\n");
        cli.Executed += r =>
        {
            if (r.Events is { Count: > 0 } events) Traffic?.Invoke(events);
            if (!r.Changed) return;
            Changed?.Invoke();
            UpdateTitle();
            UpdateNvram();
        };
        var views = new Control[] { split, cli, _running };
        var body = new Panel { Dock = DockStyle.Fill };
        var tabs = new TabStrip("Fiziksel", "⚙  Yapılandırma", ">_  CLI", "Öznitelikler", "Çalışan Yapılandırma");
        Control? overview = null;
        Disposed += (_, _) => { foreach (var view in views) view.Dispose(); _errors.Dispose(); };
        tabs.Selected += index =>
        {
            _running.Text = ConfigRenderer.RunningConfig(_device, _project);
            overview?.Dispose();
            body.Controls.Clear();
            if (index == 1) BuildTree(_tree.SelectedNode?.Text);
            if (index is 0 or 3)
            {
                overview = DeviceOverview.Build(device, project, index == 0, () => { UpdateTitle(); UpdateNvram(); Changed?.Invoke(); });
                body.Controls.Add(overview);
            }
            else body.Controls.Add(index == 1 ? split : index == 2 ? cli : _running);
        };

        var header = new Panel { Dock = DockStyle.Top, Height = Px(54), BackColor = ThemePalette.Panel };
        header.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Ui.DrawDevice(e.Graphics, new RectangleF(18, 13, 34, 26), _device.Type, _device.PowerOn);
        };
        header.Controls.Add(_heading);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = Px(54), BackColor = Color.White, Padding = Space(16, 9, 16, 9) };
        bottom.Paint += (_, e) => { using var pen = new Pen(ThemePalette.Border); e.Graphics.DrawLine(pen, 0, 0, bottom.Width, 0); };
        var close = FlatButton("Kapat", UiSize(100, 36), (_, _) => Close());
        close.Dock = DockStyle.Right;
        var save = PrimaryButton("✓  NVRAM'e Kaydet", UiSize(190, 36), (_, _) => SaveNvram(), ThemePalette.LinkUp);
        save.Dock = DockStyle.Right;
        _nvram.Dock = DockStyle.Fill;
        _nvram.TextAlign = ContentAlignment.MiddleLeft;
        var reset = FlatButton("Sıfırla", UiSize(95, 36), (_, _) =>
        {
            if (!device.PowerOn || Lang.Alert(this, "Cihaz yeniden başlatılsın mı? NVRAM'e kaydedilmeyen ayarlar kaybolacak.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            session.Execute("end");
            session.Execute("enable");
            Note(session.Execute("reload").Output);
            UpdateTitle();
            UpdateNvram();
            tabs.Select(1);
            Changed?.Invoke();
        });
        reset.Dock = DockStyle.Right;
        bottom.Controls.AddRange([_nvram, save, new Panel { Dock = DockStyle.Right, Width = Px(10) }, reset, new Panel { Dock = DockStyle.Right, Width = Px(10) }, close]);

        Controls.Add(body);
        Controls.Add(tabs);
        Controls.Add(header);
        Controls.Add(bottom);

        _tree.AfterSelect += (_, e) =>
        {
            if (e.Node?.Tag is not Action build) return;
            _editor.SuspendLayout();
            while (_editor.Controls.Count > 0) _editor.Controls[0].Dispose();
            _errors.Clear();
            build();
            _editor.ResumeLayout();
        };
        tabs.Select(1);
        UpdateNvram();
    }

    private void UpdateTitle()
    {
        Text = $"{_device.Hostname} — Yapılandırma ({_device.ModelCode})";
        _heading.Text = $"Cihaz Yapılandırması — {_device.Hostname}";
    }

    /// <summary>Bölüm başlıkları gri büyük harf; seçili öğe tam satır lacivert.</summary>
    private void DrawTreeNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node is null || e.Bounds.IsEmpty) return;
        var g = e.Graphics;
        bool selected = (e.State & TreeNodeStates.Selected) != 0 && e.Node.Tag is Action;
        bool section = e.Node.Parent is null;
        var row = new Rectangle(e.Bounds.X - 4, e.Bounds.Y + 2, _tree.ClientSize.Width - e.Bounds.X - 2, e.Bounds.Height - 4);
        using var ground = new SolidBrush(StudioLook.Surface);
        g.FillRectangle(ground, e.Bounds with { Width = row.Right - e.Bounds.X });
        if (selected)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = Ui.Rounded(row, 6);
            using var fill = new SolidBrush(ThemePalette.Accent);
            g.FillPath(fill, path);
        }
        using var bold = UiFont("Segoe UI", 9f, FontStyle.Bold);
        var font = section ? bold : _tree.Font;
        int indent = section ? 6 : 30;
        if (!section)
        {
            using var icon = UiFont("Segoe MDL2 Assets", 10f);
            var glyph = e.Node.Text switch
            {
                "Ayarlar" => "\uE713", "Statik Rotalar" => "\uE8AB", "VLAN Veritabanı" => "\uE968",
                "RIP" or "OSPF" => "\uE8EC", _ => "\uE839"
            };
            TextRenderer.DrawText(g, glyph, icon, new Rectangle(row.X + 3, row.Y, 26, row.Height),
                selected ? Color.White : StudioLook.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        var caption = e.Node.Text.Replace("GigabitEthernet", "Gi").Replace("FastEthernet", "Fa");
        TextRenderer.DrawText(g, Lang.T(caption), font, row with { X = row.X + indent, Width = row.Width - indent }, selected ? Color.White : section ? StudioLook.Hint : StudioLook.Ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    // ---------- Ağaç ----------
    private void BuildTree(string? select = null)
    {
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        var global = _tree.Nodes.Add("GENEL");
        global.Nodes.Add(Node("Ayarlar", BuildSettings));
        if (_device.Type == DeviceType.SwitchL3) global.Nodes.Add(Node("VLAN arayüzleri", BuildSvi));
        if (_device.IsRouter)
        {
            var routing = _tree.Nodes.Add("YÖNLENDİRME");
            routing.Nodes.Add(Node("Statik Rotalar", BuildRouting));
            routing.Nodes.Add(Node("IPv6 Rotaları", BuildIpv6Routes));
            routing.Nodes.Add(Node("RIP", () => BuildDynamic(false)));
            routing.Nodes.Add(Node("OSPF", () => BuildDynamic(true)));
            routing.Nodes.Add(Node("Erişim listeleri", BuildAcl));
            routing.Nodes.Add(Node("Uzak terminal", BuildRemote));
        }
        if (_device.IsSwitch) _tree.Nodes.Add("ANAHTARLAMA").Nodes.Add(Node("VLAN Veritabanı", BuildVlanDatabase));
        var ifs = _tree.Nodes.Add("ARAYÜZLER");
        foreach (var i in _device.Interfaces.Where(i => i.Media is not (PortMedia.Console or PortMedia.Rs232)))
            ifs.Nodes.Add(Node(i.Name, () => BuildInterface(i)));
        _tree.ExpandAll();
        _tree.EndUpdate();
        _tree.SelectedNode = _tree.Nodes.Cast<TreeNode>().SelectMany(n => n.Nodes.Cast<TreeNode>()).FirstOrDefault(n => n.Text == select)
            ?? (ifs.Nodes.Count > 0 ? ifs.Nodes[0] : global.Nodes[0]);
    }

    private static TreeNode Node(string text, Action build) => new(text) { Tag = build };

    private void AddSection(string title, IEnumerable<(string, Control)> rows, string? subtitle = null) => _editor.Controls.Add(FieldTable(title, rows, subtitle));

    // ---------- Konsol + değişiklik bildirimi ----------
    private void Commit(IEnumerable<string> configLines)
    {
        foreach (var line in ConfigRenderer.WithPrompts(_device.Hostname, configLines)) _console.AppendText(line + "\n");
        _console.ScrollToCaret();
        Changed?.Invoke();
        UpdateNvram();
    }

    private void CommitInterface(NetworkInterface i) => Commit(ConfigRenderer.InterfaceBlock(_device, i));

    private void Note(string text) { _console.AppendText($"% {text}\n"); _console.ScrollToCaret(); }

    private void UpdateNvram()
    {
        bool dirty = ConfigRenderer.IsNvramDirty(_device, _project);
        _nvram.Text = dirty ? "NVRAM: Kaydedilmemiş değişiklikler var" : "NVRAM: running-config ile aynı";
        _nvram.ForeColor = dirty ? LinkWarn : LinkUp;
    }

    private void SaveNvram()
    {
        ConfigRenderer.SaveStartup(_device, _project);
        _console.AppendText($"{_device.Hostname}#copy running-config startup-config\nDestination filename [startup-config]?\nBuilding configuration...\n[OK]\n");
        _console.ScrollToCaret();
        Changed?.Invoke();
        UpdateNvram();
    }

    // ---------- GLOBAL ----------
    private void BuildSettings()
    {
        var host = new TextBox { Text = _device.Hostname, Width = Px(220) };
        OnCommit(host, () =>
        {
            var error = TopologyValidator.CheckHostname(_project, _device, host.Text);
            _errors.SetError(host, Lang.T(error ?? ""));
            if (error is not null || host.Text.Trim() == _device.Hostname) return;
            _device.Hostname = host.Text.Trim();
            UpdateTitle();
            Commit([$"hostname {_device.Hostname}"]);
        });
        var power = new ToggleSwitch { Checked = _device.PowerOn };
        power.CheckedChanged += (_, _) =>
        {
            _device.PowerOn = power.Checked;
            Invalidate(true);
            Note(power.Checked ? "Cihaz açıldı." : "Cihaz kapatıldı: tüm portlar Down, paketler düşer.");
            Changed?.Invoke();
        };
        if (_device.Type == DeviceType.AccessPoint)
        {
            var ssid = new TextBox { Width = Px(240), Text = _device.Ssid };
            var key = new TextBox { Width = Px(240), UseSystemPasswordChar = true, PlaceholderText = "Boş bırakılırsa açık ağ" };
            var save = FlatButton("Ağı Kaydet", UiSize(160, 36), (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(ssid.Text)) { Note("SSID girin."); return; }
                _device.Ssid = ssid.Text.Trim();
                _device.WifiKeyHash = key.TextLength == 0 ? "" : LabAccounts.Hash(key.Text);
                key.Clear();
                Note("Kablosuz ağ ayarları kaydedildi.");
                Changed?.Invoke();
            });
            AddSection("Kablosuz ağ", [("SSID", ssid), ("Yeni anahtar", key), ("", save)]);
        }
        AddSection("Genel Ayarlar",
        [
            ("Cihaz Adı", host),
            ("Güç", power),
            ("Model", new Label { Text = _device.ModelCode, AutoSize = true }),
        ]);
    }

    // ---------- INTERFACE ----------
    private void BuildSvi()
    {
        var routing = new CheckBox { Text = "VLAN'lar arasında yönlendir", AutoSize = true, Checked = _device.IpRoutingEnabled };
        routing.CheckedChanged += (_, _) =>
        {
            _device.IpRoutingEnabled = routing.Checked;
            Commit([routing.Checked ? "ip routing" : "no ip routing"]);
            BuildTree("VLAN arayüzleri");
        };
        var vlan = new NumericUpDown { Minimum = 1, Maximum = 4094, Value = 10, AccessibleName = "SVI VLAN numarası" };
        var add = PrimaryButton("Arayüzü aç", UiSize(156, 36), (_, _) =>
        {
            int id = (int)vlan.Value;
            if (id is >= 1002 and <= 1005) { _errors.SetError(vlan, Lang.T("Bu VLAN numarası ayrılmış.")); return; }
            bool create = _device.FindInterface($"Vlan{id}") == null;
            var svi = _device.EnsureSvi(id);
            if (create) CommitInterface(svi);
            BuildTree(svi.Name);
        });
        AddSection("VLAN arayüzleri (SVI)", [("IP yönlendirme", routing), ("VLAN", vlan), ("", add)],
            "Arayüzü açın, port durumunu etkinleştirin ve ağ geçidi adresini girin. VLAN üzerinde çalışan bir üye port gerekir.");
    }

    private void BuildInterface(NetworkInterface i)
    {
        var rows = new List<(string, Control)>();
        var physical = i.ParentInterfaceName is { } parent ? _device.FindInterface(parent)! : i;

        var status = new ToggleSwitch { Checked = i.AdminUp };
        status.CheckedChanged += (_, _) => { i.AdminUp = status.Checked; CommitInterface(i); };
        rows.Add(("Port Durumu", status));

        var link = _project.FindLink(physical.InterfaceId);
        if (i.ParentInterfaceName is null)
        {
            if (i.Media is PortMedia.Copper or PortMedia.Fiber)
            {
                int max = i.AutoBandwidthMbps ?? i.BandwidthMbps;
                var rates = new[] { 0, 10, 100, 1000 }.Where(v => v <= max).ToArray();
                rows.Add(("Bant Genişliği", Choices(rates.Select(v => v == 0 ? "Oto" : $"{v} Mbps").ToArray(),
                    i.AutoBandwidthMbps == null ? 0 : Array.IndexOf(rates, i.BandwidthMbps),
                    n => { i.SetSpeed(n == 0 ? null : rates[n]); CommitInterface(i); })));
                rows.Add(("Çift Yönlülük", Choices(["Oto", "Tam", "Yarı"], (int)i.Duplex,
                    n => { i.Duplex = (DuplexMode)n; CommitInterface(i); })));
            }
            else rows.Add(("Bant Genişliği", new Label { Text = $"{i.BandwidthMbps} Mbps", AutoSize = true }));
            rows.Add(("MAC Adresi", new TextBox { Text = i.MacAddress, ReadOnly = true, Width = Px(160) }));
        }

        if (_device.IsSwitch && i.Media != PortMedia.Svi) AddSwitchportRows(i, rows);
        else if (_device.Type != DeviceType.Hub)
        {
            AddRoutedRows(i, rows);
            if (_device.IsRouter)
            {
                var cost = new NumericUpDown { AccessibleName = "OSPF maliyeti", Maximum = 65535, Value = i.OspfCost ?? 0 };
                cost.ValueChanged += (_, _) =>
                {
                    i.OspfCost = cost.Value == 0 ? null : (int)cost.Value;
                    Commit([$"interface {i.Name}", i.OspfCost == null ? " no ip ospf cost" : $" ip ospf cost {i.OspfCost}"]);
                };
                rows.Add(("OSPF maliyeti (0 oto)", cost));
            }
        }

        var state = link is null ? "Kablo bağlı değil" : CableCompatibility.IsForwarding(CableCompatibility.EvaluateLink(_project, link)) ? "Bağlı" : "Bağlantı sorunlu";
        if (i.Media == PortMedia.Svi) state = _engine.IsInterfaceUp(_device, i) ? "SVI etkin" : "SVI kapalı veya etkin VLAN portu yok";
        AddSection($"Arayüz {i.Name} Yapılandırması", rows, $"{_device.ModelCode}  •  {state}  {(link == null ? "" : CableName(link.CableType))}");
        _console.Text = string.Join("\n", ConfigRenderer.InterfaceBlock(_device, i));
        _console.ForeColor = Color.FromArgb(137, 211, 238);
        foreach (var prefix in new[] { "interface ", "ip address " })
        {
            int offset = _console.Text.IndexOf(prefix, StringComparison.Ordinal);
            if (offset < 0) continue;
            int start = offset + prefix.Length;
            int end = _console.Text.IndexOf('\n', start);
            _console.Select(start, (end < 0 ? _console.TextLength : end) - start);
            _console.SelectionColor = Color.FromArgb(253, 205, 123);
        }
        _console.Select(_console.TextLength, 0);
        _console.SelectionColor = _console.ForeColor;
    }

    private void AddRoutedRows(NetworkInterface i, List<(string, Control)> rows)
    {
        var ip = new TextBox { Text = i.IpAddress, Width = Px(160) };
        var mask = new TextBox { Text = i.SubnetMask, Width = Px(160) };
        void Apply()
        {
            if (string.IsNullOrWhiteSpace(mask.Text) && IpMath.TryParseIpv4(ip.Text, out var a)) mask.Text = ClassfulMask(a);
            var error = TopologyValidator.CheckInterfaceIp(_device, i, ip.Text, mask.Text);
            _errors.SetError(mask, Lang.T(error ?? ""));
            if (error is not null) return;
            string? newIp = Blank(ip.Text), newMask = Blank(mask.Text);
            if (newIp == i.IpAddress && newMask == i.SubnetMask) return;
            i.IpAddress = newIp;
            i.SubnetMask = newMask;
            CommitInterface(i);
        }
        OnCommit(ip, Apply);
        OnCommit(mask, Apply);
        Card AddressGroup(string title, Control[] options, params Control[] fields)
        {
            var card = new Card { BackColor = Canvas, Padding = Space(12, 8, 12, 8), AutoSize = true, Margin = Space(2, 6, 4, 6) };
            var mode = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            mode.Controls.AddRange(options);
            var line = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            line.Controls.AddRange(fields);
            card.Controls.Add(line);
            card.Controls.Add(mode);
            card.Controls.Add(new Label { Dock = DockStyle.Top, Text = title, Height = Px(26), Font = new Font(Font, FontStyle.Bold) });
            return card;
        }
        var manual = new RadioButton { Text = "Statik", AutoSize = true, Checked = !i.DhcpEnabled };
        var dhcp = new RadioButton { Text = "DHCP", AutoSize = true, Checked = i.DhcpEnabled };
        ip.ReadOnly = mask.ReadOnly = i.DhcpEnabled;
        manual.CheckedChanged += (_, _) =>
        {
            if (!manual.Checked) return;
            i.DhcpEnabled = false;
            ip.ReadOnly = mask.ReadOnly = false;
            CommitInterface(i);
        };
        dhcp.Click += (_, _) =>
        {
            i.DhcpEnabled = true;
            ip.ReadOnly = mask.ReadOnly = true;
            var result = _engine.RenewDhcp(_device, i);
            _errors.SetError(dhcp, Lang.T(result.Success ? "" : result.Message));
            ip.Text = i.IpAddress;
            mask.Text = i.SubnetMask;
            CommitInterface(i);
            Note(result.Message);
            if (result.Events.Count > 0) Traffic?.Invoke(result.Events);
        };
        static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = Space(2, 6, 6, 0) };
        rows.Add(("", AddressGroup("IPv4 Yapılandırması", [manual, dhcp],
            Caption("IP Adresi"), ip, Caption("Alt Ağ Maskesi"), mask)));
        rows.Add(("", Ipv6Editor.Build(_device, i, _engine, () => CommitInterface(i), events => Traffic?.Invoke(events))));

        if (i.Media == PortMedia.Serial)
        {
            var clock = Combo(ClockRates.Select(c => c == 0 ? "Ayarlanmadı" : c.ToString()).ToArray(), i.ClockRate == 0 ? "Ayarlanmadı" : i.ClockRate.ToString());
            clock.SelectedIndexChanged += (_, _) => { i.ClockRate = ClockRates[clock.SelectedIndex]; CommitInterface(i); };
            rows.Add(("Saat Hızı (DCE)", clock));
        }

        if (i.EncapsulationVlan is int vlan)
        {
            rows.Add(("Kapsülleme", new Label { Text = $"dot1Q {vlan}", AutoSize = true }));
            rows.Add(("", FlatButton("Alt arayüzü sil", UiSize(140, 30), (_, _) =>
            {
                _device.Interfaces.Remove(i);
                Commit([$"no interface {i.Name}"]);
                BuildTree();
            })));
        }
        else if (_device.IsRouter && i.Media == PortMedia.Copper)
        {
            var vlanBox = new NumericUpDown { Minimum = 1, Maximum = 4094, Value = 10, Width = Px(80) };
            var add = FlatButton("Alt arayüz ekle (dot1Q)", UiSize(180, 30), (_, _) =>
            {
                try
                {
                    var sub = _device.AddSubinterface(i.Name, (int)vlanBox.Value);
                    CommitInterface(sub);
                    BuildTree(sub.Name);
                }
                catch (InvalidOperationException ex) { _errors.SetError(vlanBox, Lang.T(ex.Message)); }
            });
            var row = new FlowLayoutPanel { AutoSize = true, Controls = { vlanBox, add } };
            rows.Add(("Router-on-a-Stick", row));
        }
    }

    private void AddSwitchportRows(NetworkInterface i, List<(string, Control)> rows)
    {
        var mode = Combo(new[] { SwitchPortMode.Access, SwitchPortMode.Trunk }, i.PortMode == SwitchPortMode.Trunk ? SwitchPortMode.Trunk : SwitchPortMode.Access);
        var access = new NumericUpDown { Minimum = 1, Maximum = 4094, Value = Math.Clamp(i.AccessVlanId, 1, 4094), Width = Px(80) };
        var native = new NumericUpDown { Minimum = 1, Maximum = 4094, Value = Math.Clamp(i.NativeVlanId, 1, 4094), Width = Px(80) };
        var allowed = new TextBox { Text = TopologyValidator.FormatVlanList(i.TrunkAllowedVlans), Width = Px(200), PlaceholderText = "Boş = tüm VLAN'lar" };
        void SyncEnabled() { access.Enabled = i.PortMode != SwitchPortMode.Trunk; native.Enabled = allowed.Enabled = !access.Enabled; }
        SyncEnabled();

        mode.SelectedIndexChanged += (_, _) => { i.PortMode = (SwitchPortMode)mode.SelectedItem!; SyncEnabled(); CommitInterface(i); };
        access.ValueChanged += (_, _) =>
        {
            int id = (int)access.Value;
            if (id is >= 1002 and <= 1005) { _errors.SetError(access, Lang.T("Bu VLAN numarası ayrılmış.")); return; }
            _errors.SetError(access, Lang.T(""));
            if (id != 1 && !_project.Vlans.Any(v => v.VlanId == id))
                _project.Vlans.Add(new Vlan { VlanId = id, VlanName = $"VLAN{id:0000}" });
            i.AccessVlanId = id;
            CommitInterface(i);
        };
        native.ValueChanged += (_, _) => { i.NativeVlanId = (int)native.Value; CommitInterface(i); };
        OnCommit(allowed, () =>
        {
            bool ok = TopologyValidator.TryParseVlanList(allowed.Text, out var list);
            _errors.SetError(allowed, Lang.T(ok ? "" : "Virgülle ayrılmış 1–4094 VLAN numaraları girin."));
            if (!ok || list.SequenceEqual(i.TrunkAllowedVlans)) return;
            i.TrunkAllowedVlans = list;
            CommitInterface(i);
        });

        rows.Add(("Port Modu", mode));
        rows.Add(("Erişim VLAN'ı", access));
        rows.Add(("Native VLAN", native));
        rows.Add(("İzin Verilen VLAN'lar", allowed));
    }

    // ---------- ROUTING ----------
    private static Control Choices(string[] options, int selected, Action<int> apply)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Space(3, 4, 3, 4) };
        void Refresh()
        {
            for (int i = 0; i < panel.Controls.Count; i++)
            {
                var b = (Button)panel.Controls[i];
                b.BackColor = i == selected ? AccentSoft : Color.White;
                b.FlatAppearance.BorderColor = i == selected ? Accent : Border;
            }
        }
        for (int i = 0; i < options.Length; i++)
        {
            int n = i;
            var button = FlatButton(options[i], UiSize(options[i].Length > 4 ? 100 : 66, 32), (_, _) => { selected = n; Refresh(); apply(n); });
            button.Margin = Padding.Empty;
            panel.Controls.Add(button);
        }
        Refresh();
        return panel;
    }

    private void BuildDynamic(bool ospf)
    {
        var process = ospf ? _device.Ospf : _device.Rip;
        var number = new NumericUpDown { AccessibleName = "OSPF süreci", Minimum = 1, Maximum = 65535, Value = process?.ProcessId ?? 1 };
        var routerId = new TextBox { AccessibleName = "Router ID", Width = Px(218), Text = process?.RouterId ?? "", PlaceholderText = "Otomatik" };
        var bandwidth = new NumericUpDown { AccessibleName = "Referans bant genişliği", Minimum = 1, Maximum = 4294967, Value = process?.ReferenceBandwidth ?? 100 };
        var networks = new TextBox { AccessibleName = "Duyurulan ağlar", Multiline = true, Width = Px(390), Height = Px(84), Lines = process?.Networks.ToArray() ?? [], ScrollBars = ScrollBars.Vertical };
        var passive = new CheckedListBox { AccessibleName = "Pasif arayüzler", Width = Px(390), Height = Px(88), CheckOnClick = true };
        foreach (var nic in _device.Interfaces.Where(i => i.Media is not (PortMedia.Console or PortMedia.Rs232) && (!_device.IsSwitch || i.Media == PortMedia.Svi)))
            passive.Items.Add(nic.Name, process?.Passive(nic) == true);
        var summary = new CheckBox { AutoSize = true, Text = "Sınıf sınırında otomatik özetle", Checked = process?.AutoSummary == true };
        var announce = new ComboBox { AccessibleName = "Varsayılan rota", Width = Px(300), DropDownStyle = ComboBoxStyle.DropDownList };
        announce.Items.AddRange(["Duyurma", "Etkin statik varsayılan rota varsa"]);
        if (ospf) announce.Items.Add("Her zaman duyur");
        announce.SelectedIndex = process?.OriginateDefault != true ? 0 : ospf && process.AlwaysDefault ? 2 : 1;
        var feedback = new Label { AutoSize = true, ForeColor = LinkUp };
        var apply = PrimaryButton("Uygula", UiSize(120, 34), (_, _) =>
        {
            feedback.Text = "";
            _errors.Clear();
            // Önce geçici modelde CLI ile aynı kuralları uygula. Bir hatada gerçek süreci değiştirme.
            var draft = new Device { Type = DeviceType.Router, Interfaces = _device.Interfaces };
            var cli = new TerminalSession(draft, _project, _engine);
            cli.Execute("enable");
            cli.Execute("configure terminal");
            var command = ospf ? $"router ospf {number.Value}" : "router rip";
            cli.Execute(command);
            if (ospf && routerId.Text.Trim().Length > 0 && cli.Execute("router-id " + routerId.Text.Trim()).Output.StartsWith('%'))
            { _errors.SetError(routerId, Lang.T("Sıfırdan farklı bir IPv4 kimliği girin.")); return; }
            foreach (var line in networks.Lines.Select(s => s.Trim()).Where(s => s.Length > 0))
            {
                if (cli.Execute("network " + line).Output.StartsWith('%'))
                { _errors.SetError(networks, Lang.T($"Geçersiz ağ satırı • {line}")); return; }
            }
            var updated = (ospf ? draft.Ospf : draft.Rip)!;
            updated.PassiveInterfaces = passive.CheckedItems.Cast<string>().ToList();
            updated.ReferenceBandwidth = (int)bandwidth.Value;
            updated.AutoSummary = !ospf && summary.Checked;
            updated.OriginateDefault = announce.SelectedIndex > 0;
            updated.AlwaysDefault = announce.SelectedIndex == 2;
            if (updated.Networks.Count == 0) updated = null;
            if (ospf) _device.Ospf = updated; else _device.Rip = updated;
            networks.Lines = updated?.Networks.ToArray() ?? [];
            var remove = ospf ? $"no router ospf {process?.ProcessId ?? 1}" : "no router rip";
            Commit(updated == null ? [remove] : ConfigRenderer.RoutingLines(updated, ospf).Prepend(remove));
            process = updated;
            feedback.Text = updated == null ? "Süreç kapatıldı" : "Uygulandı";
        });
        var rows = new List<(string, Control)>();
        if (ospf) rows.AddRange([("Süreç numarası", number), ("Router ID", routerId), ("Referans (Mbps)", bandwidth)]);
        rows.Add(("Ağlar", networks));
        if (!ospf) rows.Add(("RIP v2", summary));
        rows.Add(("Pasif arayüzler", passive));
        rows.Add(("Varsayılan rota", announce));
        rows.Add(("", apply));
        rows.Add(("", feedback));
        AddSection(ospf ? "OSPF alanları" : "RIP v2", rows,
            (ospf ? "10.0.0.0 0.0.0.255 area 0" : "10.0.0.0") + "  •  Her satıra bir ağ girin. Kapatmak için satırları silin.");
    }

    private void BuildIpv6Routes()
    {
        var network = new TextBox { Width = Px(285), PlaceholderText = "2001:db8:30::/64 veya ::/0" };
        var next = new TextBox { Width = Px(285), PlaceholderText = "2001:db8:12::2" };
        var routes = new ListBox { Width = Px(450), Height = Px(140) };
        void RefreshRows()
        {
            routes.Items.Clear();
            foreach (var r in _device.Ipv6Routes) routes.Items.Add($"{r.Prefix}  →  {r.NextHop}");
        }
        routes.SelectedIndexChanged += (_, _) =>
        {
            if (routes.SelectedIndex < 0) return;
            var route = _device.Ipv6Routes[routes.SelectedIndex];
            network.Text = route.Prefix;
            next.Text = route.NextHop;
        };
        void Apply(bool remove)
        {
            string prefix = network.Text.Trim(), via = next.Text.Trim();
            var error = Ipv6.SetRoute(_device, prefix, via, remove);
            _errors.SetError(next, Lang.T(error ?? ""));
            if (error != null) return;
            Commit([(remove ? "no " : "") + $"ipv6 route {prefix} {via}"]);
            RefreshRows();
        }
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.Add(PrimaryButton("Kaydet", UiSize(112, 36), (_, _) => Apply(false)));
        buttons.Controls.Add(FlatButton("Kaldır", UiSize(112, 36), (_, _) => Apply(true)));
        AddSection("Statik IPv6 Rotaları", [("Ağ / Önek", network), ("Sonraki Atlama", next), ("", buttons), ("Rotalar", routes)]);
        RefreshRows();
    }

    private void BuildRouting()
    {
        var routes = new BindingList<RouteEntry>(_device.StaticRoutes);
        var grid = Grid(routes,
        [
            Col("NetworkIp", "Ağ"), Col("SubnetMask", "Maske"), Col("NextHopIp", "Sonraki Atlama"),
            Col("ExitInterfaceName", "Çıkış Arayüzü"), Col("AdminDistance", "Yönetim Uzaklığı"),
        ]);
        grid.RowValidating += (_, e) =>
        {
            if (e.RowIndex >= routes.Count) return;
            var r = routes[e.RowIndex];
            string error = !IpMath.TryParseIpv4(r.NetworkIp, out var net) || !IpMath.TryParseIpv4(r.SubnetMask, out var m) ? "Ağ ve maske gerekli."
                : (net & m) != net ? "Adres ile maske uyuşmuyor (ağ adresini girin)."
                : string.IsNullOrWhiteSpace(r.NextHopIp) && string.IsNullOrWhiteSpace(r.ExitInterfaceName) ? "Sonraki atlama veya çıkış arayüzü gerekli."
                : !string.IsNullOrWhiteSpace(r.ExitInterfaceName) && _device.FindInterface(r.ExitInterfaceName) is null ? $"{r.ExitInterfaceName} arayüzü yok."
                : "";
            grid.Rows[e.RowIndex].ErrorText = error;
        };
        void EchoRoutes() => Commit(routes.Where(r => r.NetworkIp.Length > 0).Select(ConfigRenderer.RouteLine));
        grid.RowValidated += (_, _) => { if (grid.IsCurrentRowDirty) EchoRoutes(); };
        grid.CellValueChanged += (_, _) => EchoRoutes();
        grid.UserDeletedRow += (_, _) => EchoRoutes();
        AddGridSection("Statik Rotalar", grid);
    }

    // ---------- SWITCHING ----------
    private void BuildVlanDatabase()
    {
        var vlans = new BindingList<Vlan>(_project.Vlans);
        var grid = Grid(vlans, [Col("VlanId", "VLAN Numarası"), Col("VlanName", "VLAN Adı")]);
        grid.RowValidating += (_, e) =>
        {
            if (e.RowIndex >= vlans.Count) return;
            var v = vlans[e.RowIndex];
            grid.Rows[e.RowIndex].ErrorText =
                !TopologyValidator.IsValidVlan(v.VlanId) || v.VlanId is >= 1002 and <= 1005 ? "VLAN 1–4094 olmalı (1002–1005 rezerve)."
                : vlans.Count(x => x.VlanId == v.VlanId) > 1 ? "Bu VLAN numarası zaten var." : "";
        };
        grid.CellValueChanged += (_, _) => Commit(ConfigRenderer.VlanLines(vlans.Where(v => TopologyValidator.IsValidVlan(v.VlanId))));
        grid.UserDeletedRow += (_, _) => Commit(ConfigRenderer.VlanLines(vlans));
        AddGridSection("VLAN Veritabanı (proje geneli)", grid);
    }

    private void AddGridSection(string title, DataGridView grid)
    {
        _editor.Controls.Add(grid);
        _editor.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = Px(30), Font = UiFont("Segoe UI", 11f, FontStyle.Bold) });
    }

    // ---------- Yardımcılar ----------
    private static ComboBox Combo<T>(T[] items, T selected) where T : notnull
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(160) };
        c.Items.AddRange(items.Cast<object>().ToArray());
        c.SelectedItem = selected;
        return c;
    }

    private static string ClassfulMask(uint ip) => (ip >> 24) switch
    {
        < 128 => "255.0.0.0",
        < 192 => "255.255.0.0",
        _ => "255.255.255.0",
    };

    private static DataGridViewTextBoxColumn Col(string prop, string header) => new() { DataPropertyName = prop, HeaderText = header, Name = prop };

    private static DataGridView Grid(IBindingList source, DataGridViewColumn[] columns)
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, AutoGenerateColumns = false, AllowUserToAddRows = true, AllowUserToDeleteRows = true,
            RowHeadersWidth = Px(28), BackgroundColor = Color.White, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        };
        grid.Columns.AddRange(columns);
        grid.DataSource = source;
        grid.CellValidating += (_, e) =>
        {
            var name = grid.Columns[e.ColumnIndex].Name;
            var text = e.FormattedValue?.ToString()?.Trim() ?? "";
            string? error = name switch
            {
                "NetworkIp" or "NextHopIp" when text.Length > 0 && !IpMath.TryParseIpv4(text, out uint _) => $"'{text}' geçerli bir IPv4 değil.",
                "SubnetMask" when text.Length > 0 && (!IpMath.TryParseIpv4(text, out var m) || !IpMath.IsContiguousMask(m, allowZero: true)) => "Maske kesintisiz 1'lerden oluşmalı.",
                "AdminDistance" when !int.TryParse(text, out var ad) || ad is < 1 or > 255 => "AD 1–255 olmalı.",
                "VlanId" when !int.TryParse(text, out int _) => "Sayı girin.",
                _ => null,
            };
            grid.Rows[e.RowIndex].ErrorText = error ?? "";
            e.Cancel = error is not null;
        };
        grid.DataError += (_, e) => { grid.Rows[e.RowIndex].ErrorText = "Geçersiz değer."; e.Cancel = true; };
        return StyleGrid(grid);
    }
}
