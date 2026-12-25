using System.Text;
using NetSim.Core.Models;
using NetSim.Core.Validation;
using NetSim.UI.Theme;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

/// <summary>Alt Alan 2: IP &amp; VLAN Planner (modal). Çakışma varsa Apply to Topology onay ister.</summary>
public sealed class IpVlanPlannerForm : StudioForm
{
    private readonly Font _compactFont = new("Segoe UI", 8f);
    private readonly Project _project;
    private readonly TextBox _search = new() { PlaceholderText = "Alt ağ veya cihaz ara…", Width = Px(210), Margin = Space(4, 6, 4, 0) };
    private readonly ComboBox _filter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(160), Items = { "Tüm durumlar", "Geçerli", "Çakışma", "Dolu" }, SelectedIndex = 0, Margin = Space(4, 6, 4, 0) };
    private readonly DataGridView _usage = ReadOnlyGrid();
    private readonly TabStrip _planTabs = new("Alt Ağ Kullanımı", "Önerilen Atamalar");
    private readonly Button _resolve;
    private List<IpAssignment> _pending = new();
    private PlanReport _report = null!;
    private readonly Label _kpiSubnets = new(), _kpiIps = new(), _kpiVlans = new(), _kpiConflicts = new();
    private readonly Label _subSubnets = new(), _subIps = new(), _subVlans = new(), _subConflicts = new();
    private readonly DataGridView _subnets = ReadOnlyGrid(), _assignments = ReadOnlyGrid(), _conflicts = ReadOnlyGrid();
    private readonly Label _alertTitle = new() { AutoSize = true, Font = UiFont("Segoe UI", 10.5f, FontStyle.Bold), Margin = Space(0, 0, 0, 4) };
    private readonly Label _suggestion = new() { AutoSize = true, MaximumSize = UiSize(520, 0), ForeColor = ThemePalette.Text };
    private readonly Panel _alert = new() { Dock = DockStyle.Top, AutoSize = true, Padding = Space(14, 12, 14, 12) };
    private readonly ToolStripStatusLabel _statusText = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public IReadOnlyList<IpAssignment> Applied { get; private set; } = [];

    public IpVlanPlannerForm(Project project)
    {
        _project = project;
        Disposed += (_, _) => _compactFont.Dispose();
        Text = "IP ve VLAN Planlayıcı";
        Size = UiSize(1500, 982);
        MinimumSize = UiSize(1080, 680);
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 9.5f);
        BackColor = Canvas;

        // Başlık: simge + yol + başlık; sağda eylemler
        var header = new Panel { Dock = DockStyle.Top, Height = Px(92), BackColor = Color.White, Padding = Space(24, 0, 20, 0) };
        header.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = Ui.Rounded(new RectangleF(24, 20, 50, 50), 10);
            using var fill = new SolidBrush(AccentSoft);
            e.Graphics.FillPath(fill, path);
            using var icon = UiFont(IconButton.IconFont, 20f);
            TextRenderer.DrawText(e.Graphics, "\uE968", icon, new Rectangle(24, 20, 50, 50), Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using var pen = new Pen(Border);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        var titles = new FlowLayoutPanel { Location = new Point(90, 14), AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        titles.Controls.Add(new Label { Text = "Mantıksal Çalışma Alanı   ›   IP ve VLAN Planlayıcı", AutoSize = true, ForeColor = Muted, UseMnemonic = false });
        titles.Controls.Add(Heading("IP Adresleme, VLSM ve VLAN Yöneticisi", 14f));
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.White, Padding = Space(0, 26, 0, 0) };
        actions.Controls.AddRange(
        [
            OutlineButton("⚡  Otomatik IP Ata", UiSize(170, 40), (_, _) => AutoAssign(), Accent),
            OutlineButton("⚠  Çakışmaları Bul", UiSize(165, 40), (_, _) => RefreshReport(), Warn),
            FlatButton("⤓  CSV", UiSize(90, 40), (_, _) => ExportCsv()),
            PrimaryButton("✓  Topolojiye Uygula", UiSize(215, 40), (_, _) => ApplyToTopology(), Header),
        ]);
        header.Controls.Add(titles);
        header.Controls.Add(actions);
        actions.SizeChanged += (_, _) => actions.Left = header.ClientSize.Width - actions.Width - 18;
        header.SizeChanged += (_, _) =>
        {
            bool compact = header.Width < 1290;
            header.Height = compact ? 136 : 92;
            actions.Padding = Padding.Empty;
            actions.Location = new Point(header.Width - actions.PreferredSize.Width - 18, compact ? 78 : 24);
        };

        var kpis = new TableLayoutPanel { Dock = DockStyle.Top, Height = Px(132), ColumnCount = 4, Padding = Space(16, 16, 16, 0) };
        for (int c = 0; c < 4; c++) kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpis.Controls.Add(Kpi("Toplam Alt Ağ", _kpiSubnets, _subSubnets), 0, 0);
        kpis.Controls.Add(Kpi("Kullanılan Adres", _kpiIps, _subIps), 1, 0);
        kpis.Controls.Add(Kpi("Aktif VLAN", _kpiVlans, _subVlans), 2, 0);
        kpis.Controls.Add(Kpi("IP Çakışması", _kpiConflicts, _subConflicts), 3, 0);

        _search.TextChanged += (_, _) => FilterSubnets();
        _filter.SelectedIndexChanged += (_, _) => FilterSubnets();
        _usage.CellPainting += PaintSubnetCell;
        _subnets.CellPainting += PaintSubnetCell;
        Shown += (_, _) => FitColumns();
        _subnets.SizeChanged += (_, _) => FitColumns();
        _conflicts.SelectionChanged += (_, _) => ShowSuggestion();

        var alertBody = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        _resolve = PrimaryButton("Düzeltme önerilerini hazırla", UiSize(275, 35), (_, _) =>
        {
            var fixes = IpPlanner.ResolveDuplicates(_project, _pending);
            foreach (var fix in fixes)
                if (!_pending.Any(a => a.Interface == fix.Interface)) _pending.Add(fix);
            if (fixes.Count == 0) Lang.Alert(this, "Otomatik düzeltilebilen statik PC veya dizüstü adresi yok. Sunucu, DHCP ve yönlendirici adreslerini elle denetleyin.", Text);
            else { RefreshReport(); _planTabs.Select(1); }
        });
        alertBody.Controls.AddRange([_alertTitle, _suggestion, _resolve]);
        _alert.SizeChanged += (_, _) => _suggestion.MaximumSize = new Size(Math.Max(300, _alert.Width - 52), 0);
        _alert.Controls.Add(alertBody);
        var conflictCard = Section("IP Çakışma Denetçisi", "Otomatik tanılama ve çözüm önerisi", _conflicts,
            _alert, new Panel { Dock = DockStyle.Top, Height = Px(10), BackColor = Color.White });

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Canvas };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var assignCard = new Card { Dock = DockStyle.Fill };
        assignCard.Controls.Add(_usage);
        assignCard.Controls.Add(_assignments);
        assignCard.Controls.Add(_planTabs);
        _planTabs.Selected += index => { _usage.Visible = index == 0; _assignments.Visible = index == 1; };
        _planTabs.Select(0);
        assignCard.Margin = Space(0, 0, 8, 0);
        conflictCard.Margin = Space(8, 0, 0, 0);
        bottom.Controls.Add(assignCard, 0, 0);
        bottom.Controls.Add(conflictCard, 1, 0);

        var split = new SplitContainer { Size = UiSize(1320, 600), Orientation = Orientation.Horizontal, SplitterDistance = Px(300), Dock = DockStyle.Fill, BackColor = Canvas, SplitterWidth = 14 };
        var table = new Card { Dock = DockStyle.Fill };
        var toolbar = new Panel { Dock = DockStyle.Top, Height = Px(52) };
        var searchBar = new FlowLayoutPanel { Dock = DockStyle.Right, WrapContents = false, AutoSize = true };
        searchBar.Controls.AddRange([_search, _filter,
            FlatButton("VLSM", UiSize(86, 34), (_, _) => { using var v = new VlsmPlannerForm(); v.ShowDialog(this); }),
            FlatButton("+ Alt Ağ Ekle", UiSize(144, 34), (_, _) => AddSubnet())]);
        toolbar.Controls.Add(Heading("Alt Ağ ve VLAN Tablosu", 12f));
        toolbar.Controls.Add(searchBar);
        table.Controls.Add(_subnets);
        table.Controls.Add(toolbar);
        split.Panel1.Controls.Add(table);
        split.Panel2.Controls.Add(bottom);
        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = Space(16, 16, 16, 12) };
        body.AutoScrollMinSize = UiSize(0, 640);
        split.Dock = DockStyle.Top;
        split.Height = Px(610);
        body.SizeChanged += (_, _) => split.Height = Math.Max(610, body.ClientSize.Height - body.Padding.Vertical);
        body.Controls.Add(split);

        Controls.Add(body);
        Controls.Add(kpis);
        Controls.Add(header);
        Controls.Add(StatusBar(_statusText));
        RefreshReport();
    }

    private static DataGridView ReadOnlyGrid() => StyleGrid(new DataGridView
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
    });

    private static Card Kpi(string title, Label value, Label sub)
    {
        sub.AutoSize = true;
        value.AutoSize = false;
        value.AutoEllipsis = true;
        value.Height = Px(42);
        value.Font = UiFont("Segoe UI", 17f, FontStyle.Bold);
        sub.Font = UiFont("Segoe UI", 8.5f);
        value.ForeColor = ThemePalette.Text;
        sub.ForeColor = Muted;
        var card = new Card { Dock = DockStyle.Fill, Margin = Space(0, 0, 14, 0), Padding = Space(18, 12, 18, 10) };
        var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        stack.Resize += (_, _) => value.Width = Math.Max(100, stack.Width - 6);
        stack.Controls.AddRange([new Label { Text = title, AutoSize = true, ForeColor = Muted, Font = UiFont("Segoe UI", 10f) }, value, sub]);
        var icon = title switch { "Toplam Alt Ağ" => "\uE968", "Kullanılan Adres" => "\uE839", "Aktif VLAN" => "\uE8EC", _ => "\uE7BA" };
        stack.Paint += (_, e) =>
        {
            using var glyph = UiFont("Segoe MDL2 Assets", 12f);
            TextRenderer.DrawText(e.Graphics, icon, glyph, new Point(stack.Width - 32, 2), Muted);
        };
        card.Controls.Add(stack);
        return card;
    }

    /// <summary>Başlıklı kart; <paramref name="tops"/> başlık ile içerik arasına yukarıdan aşağı yerleşir.</summary>
    private static Card Section(string title, string? subtitle, Control content, params Control[] tops)
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = Space(18, 12, 18, 12) };
        var head = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Padding = Space(0, 0, 0, 8) };
        head.Controls.Add(Heading(title, 13f));
        if (subtitle is not null) head.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = Muted });
        card.Controls.Add(content);
        foreach (var top in tops.Reverse()) card.Controls.Add(top);
        card.Controls.Add(head);
        return card;
    }

    private bool HasConflict(SubnetRow s) =>
        IpMath.TryParseIpv4(s.Network, out var net) && _report.Conflicts.Any(c => IpMath.TryParseIpv4(c.Ip, out var ip) && IpMath.SameSubnet(ip, net, PrefixMask(s.Prefix)));

    private static uint PrefixMask(int prefix) => prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);

    private void RefreshReport()
    {
        _report = IpPlanner.Analyze(_project);
        long capacity = _report.Subnets.Sum(s => s.Capacity);
        int conflicts = _report.Conflicts.Count;
        _kpiSubnets.Text = _report.Subnets.Count.ToString();
        _subSubnets.Text = $"{_report.Subnets.Count(s => !HasConflict(s))} geçerli  •  {_report.Subnets.Count(HasConflict)} çakışmalı";
        _kpiIps.Text = $"{_report.UsedIps} / {capacity:N0}";
        _subIps.Text = capacity == 0 ? "Adres yok" : $"%{100.0 * _report.UsedIps / capacity:0.##} kullanım  •  {capacity - _report.UsedIps:N0} boş";
        _kpiVlans.Text = _report.VlanCount.ToString();
        _subVlans.Text = "802.1Q • Proje VLAN’ları";
        _kpiConflicts.Text = conflicts == 0 ? "Yok" : $"{conflicts} Uyarı";
        _kpiConflicts.ForeColor = conflicts > 0 ? Warn : LinkUp;
        _subConflicts.Text = conflicts == 0 ? "✓ Çakışma tespit edilmedi" : $"⚠ {conflicts} çakışma tespit edildi";
        _subConflicts.ForeColor = conflicts > 0 ? Warn : LinkUp;

        FilterSubnets();
        _assignments.DataSource = _pending.Select(a => new { Cihaz = a.Hostname, a.Port, IP = a.Ip, Maske = a.Mask, AğGeçidi = a.Gateway }).ToList();
        _conflicts.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _conflicts.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _conflicts.DataSource = _report.Conflicts.ToList();
        if (_conflicts.Columns["Ip"] is { } ip) ip.FillWeight = 58;
        if (_conflicts.Columns["IsOverlap"] is { } flag) flag.Visible = false;
        _conflicts.Visible = conflicts > 0;
        foreach (var (col, header) in new[] { ("Ip", "IP"), ("Owners", "Sahipler"), ("Suggestion", "Öneri") })
            if (_conflicts.Columns[col] is { } c) c.HeaderText = header;
        _statusText.Text = $"Öneri: {_pending.Count}  •  Toplam alt ağ: {_report.Subnets.Count}  •  Kullanılan adres: {_report.UsedIps} / {capacity:N0}  •  {conflicts} uyarı";
        ShowSuggestion();
    }

    private void FilterSubnets()
    {
        string Status(SubnetRow s) => HasConflict(s) ? "Çakışma" : s.Utilization > 0.9 ? "Dolu" : "Geçerli";
        string Range(SubnetRow s)
        {
            IpMath.TryParseIpv4(s.Network, out var net);
            var offset = s.Prefix < 31 ? 1u : 0u;
            return $"{IpMath.FormatIpv4(net + offset)}–{IpMath.FormatIpv4((net | ~PrefixMask(s.Prefix)) - offset)}";
        }
        string NetworkName(SubnetRow s) =>
            _project.Vlans.FirstOrDefault(v => v.VlanId.ToString() == s.Vlan)?.VlanName
            ?? (s.Prefix >= 30 ? "Geçiş ağı" : s.Vlan == "-" ? "—" : "VLAN " + s.Vlan);
        var rows = _report.Subnets.Where(s =>
            (_filter.SelectedIndex <= 0 || Status(s) == _filter.Text) &&
            $"{s.Network}/{s.Prefix} {s.Members} {s.Gateway} {s.Vlan} {NetworkName(s)}".Contains(_search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        _subnets.DataSource = rows.Select(s => new { VLAN = s.Vlan, AltAğAdı = Lang.T(NetworkName(s)), CIDR = $"{s.Network}/{s.Prefix}", Maske = IpMath.FormatIpv4(PrefixMask(s.Prefix)),
            AdresAralığı = Range(s), AğGeçidi = s.Gateway, Üyeler = Lang.T($"{s.Used} arayüz"), Durum = Status(s) }).ToList();
        if (_subnets.Columns["AdresAralığı"] is { } range) range.FillWeight = 194;
        if (_subnets.Columns["AltAğAdı"] is { } name) name.FillWeight = 146;
        if (_subnets.Columns["VLAN"] is { } vlan) vlan.FillWeight = 80;
        if (_subnets.Columns["Üyeler"] is { } members)
        {
            members.FillWeight = 80;
            for (int i = 0; i < _subnets.Rows.Count; i++)
                _subnets.Rows[i].Cells[members.Index].ToolTipText = rows[i].Members;
        }
        _usage.DataSource = rows.Select(s => new { VLAN = s.Vlan, CIDR = $"{s.Network}/{s.Prefix}", Kullanım = $"{s.Used} / {s.Capacity}", Doluluk = s.Utilization }).ToList();
        if (_usage.Columns["Doluluk"] is { } usage) usage.FillWeight = 218;
        FitColumns();
    }

    private void FitColumns()
    {
        if (!IsHandleCreated || !_subnets.IsHandleCreated || !Visible || _subnets.Columns.Count < 8) return;
        bool compact = _subnets.ClientSize.Width < 1250;
        _subnets.DefaultCellStyle.Font = compact ? _compactFont : _subnets.Font;
        foreach (DataGridViewColumn column in _subnets.Columns)
            column.MinimumWidth = column.Name switch
            {
                "VLAN" => 101, "CIDR" => compact ? 132 : 144, "Maske" => compact ? 124 : 130,
                "AdresAralığı" => compact ? 220 : 242, "AğGeçidi" => compact ? 99 : 124,
                "Durum" => 108, "AltAğAdı" => 120, _ => 75
            };
        if (_usage.Columns["VLAN"] is { } badge) badge.MinimumWidth = 106;
        if (_usage.Columns["Doluluk"] is { } bar) bar.MinimumWidth = 114;
    }

    private void AddSubnet()
    {
        var targets = _project.Devices.Where(d => d.IsRouter).SelectMany(d => d.Interfaces
            .Where(i => i.Media is Core.Enums.PortMedia.Copper or Core.Enums.PortMedia.Serial or Core.Enums.PortMedia.Fiber &&
                string.IsNullOrWhiteSpace(i.IpAddress) && !_pending.Any(a => a.Interface == i)).Select(i => (d, i))).ToList();
        if (targets.Count == 0)
        {
            Lang.Alert(this, "IP adresi atanmamış bir yönlendirici arayüzü gerekiyor. Bağımsız plan hazırlamak için VLSM'yi açın.", Text);
            return;
        }
        using var dialog = new StudioForm { Text = "Alt Ağ Ekle", StartPosition = FormStartPosition.CenterParent, ClientSize = UiSize(555, 245), Padding = Space(18), FormBorderStyle = FormBorderStyle.FixedDialog };
        var target = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(315) };
        target.Items.AddRange(targets.Select(t => $"{t.d.Hostname}  •  {t.i.Name}").ToArray());
        target.SelectedIndex = 0;
        var cidr = new TextBox { Width = Px(315), PlaceholderText = "192.168.10.0/24" };
        var add = PrimaryButton("Önerilere ekle", UiSize(170, 36), (_, _) =>
        {
            var (device, nic) = targets[target.SelectedIndex];
            var parts = cidr.Text.Split('/');
            if (parts.Length != 2 || !IpMath.TryParseIpv4(parts[0], out var net) || !int.TryParse(parts[1], out var prefix) || prefix is < 1 or > 30 ||
                (net & PrefixMask(prefix)) != net || !IpMath.IsUsableHostIp(net + 1, PrefixMask(prefix)))
            { Lang.Alert(dialog, "Geçerli bir ağ adresi ve /1–/30 öneki girin."); return; }
            var mask = PrefixMask(prefix);
            bool Overlap(string? address, uint otherMask) => IpMath.TryParseIpv4(address, out var other) && IpMath.SubnetsOverlap(net, mask, other, otherMask);
            if (_report.Subnets.Any(s => Overlap(s.Network, PrefixMask(s.Prefix))) || _pending.Any(a => IpMath.TryParseIpv4(a.Mask, out var m) && Overlap(a.Ip, m)))
            { Lang.Alert(dialog, "Bu blok mevcut veya önerilen bir ağla kesişiyor."); return; }
            _pending.Add(new IpAssignment(device, nic, IpMath.FormatIpv4(net + 1), IpMath.FormatIpv4(mask), null));
            dialog.DialogResult = DialogResult.OK;
        });
        dialog.Controls.Add(FieldTable("İlk kullanılabilir adresi ata", [("Arayüz", target), ("CIDR", cidr), ("", add)]));
        if (dialog.ShowDialog(this) == DialogResult.OK) { RefreshReport(); _planTabs.Select(1); }
    }

    private void ShowSuggestion()
    {
        bool none = _report.Conflicts.Count == 0;
        _alert.BackColor = none ? SuccessSoft : WarnSoft;
        _alertTitle.ForeColor = none ? Success : Warn;
        _alertTitle.Text = none ? "✓  ÇAKIŞMA YOK" : "⚠  KRİTİK: IP ADRESİ ÇAKIŞMASI TESPİT EDİLDİ";
        _resolve.Visible = !none && _report.Conflicts.Any(c => !c.IsOverlap);
        if (none) { _suggestion.Text = "Yinelenen IPv4 adresi veya çakışan alt ağ yok."; return; }
        var c = _conflicts.CurrentRow?.DataBoundItem as IpConflict ?? _report.Conflicts[0];
        if (c.IsOverlap) _alertTitle.Text = "⚠  ALT AĞ ARALIKLARI KESİŞİYOR";
        _suggestion.Text = (c.IsOverlap ? c.Owners : $"{c.Ip} • {c.Owners}") + $"\n{c.Suggestion}";
    }

    /// <summary>VLAN ve Durum rozet; Doluluk ince çubuk + yüzde.</summary>
    private void PaintSubnetCell(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null || sender is not DataGridView grid) return;
        var column = grid.Columns[e.ColumnIndex].DataPropertyName;
        if (column is not ("VLAN" or "Durum" or "Doluluk")) return;
        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = e.CellBounds;
        if (column == "Doluluk" && e.Value is double u)
        {
            var track = new Rectangle(r.X + 8, r.Y + r.Height / 2 - 3, r.Width - 66, 6);
            Ui.FillPill(g, track, Border);
            if (u > 0) Ui.FillPill(g, track with { Width = Math.Max(6, (int)(track.Width * u)) }, u > 0.9 ? LinkDown : u > 0.7 ? LinkWarn : Accent);
            TextRenderer.DrawText(g, $"%{u * 100:0.#}", _subnets.Font, new Rectangle(track.Right + 4, r.Y, 54, r.Height), StudioLook.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
        else
        {
            var text = e.Value?.ToString() ?? "";
            if (column == "VLAN" && text is "" or "-") text = "—";
            var (fore, back) = column == "VLAN" ? (int.TryParse(text, out int vlan) ? vlan / 10 % 4 : 0) switch
            {
                1 => (Color.FromArgb(108, 50, 163), Color.FromArgb(241, 229, 255)),
                2 => (Warn, WarnSoft),
                3 => (Color.Teal, Color.FromArgb(210, 245, 248)),
                _ => (Accent, AccentSoft),
            } : text switch
            {
                "Çakışma" => (Warn, WarnSoft),
                "Dolu" => (LinkDown, DangerSoft),
                _ => (Success, SuccessSoft),
            };
            if (column == "VLAN" && text == "—") (fore, back) = (Muted, ThemePalette.Panel);
            var label = column == "Durum" ? (text == "Geçerli" ? "✓ " : "⚠ ") + Lang.T(text) : column == "VLAN" && text != "—" ? $"VLAN {text}" : text;
            using var bold = UiFont(_subnets.Font.Name, 8.5f, FontStyle.Bold);
            var size = TextRenderer.MeasureText(label, bold);
            var pill = new Rectangle(r.X + 8, r.Y + (r.Height - size.Height - 6) / 2, size.Width + 14, size.Height + 6);
            Ui.FillPill(g, pill, back);
            TextRenderer.DrawText(g, label, bold, pill, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        e.Handled = true;
    }

    private void AutoAssign()
    {
        var auto = IpPlanner.AutoAssign(_project);
        foreach (var a in auto)
            if (!_pending.Any(x => x.Interface == a.Interface || x.Ip == a.Ip)) _pending.Add(a);
        _planTabs.Select(1);
        RefreshReport();
        if (_pending.Count == 0)
            Lang.Alert(this, "Atanacak uç cihaz bulunamadı. IP'siz PC/Server, L2 üzerinden IP'li bir router arayüzüne bağlı olmalı.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ApplyToTopology()
    {
        if (_pending.Count == 0)
        {
            Lang.Alert(this, "Uygulanacak öneri yok. Önce Otomatik IP Ata'yı çalıştırın.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_report.Conflicts.Count > 0 && Lang.Alert(this,
                $"Topolojide {_report.Conflicts.Count} IP çakışması var. Yine de {_pending.Count} atama uygulansın mı?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        IpPlanner.Apply(_pending);
        Applied = _pending;
        DialogResult = DialogResult.OK;
    }

    private void ExportCsv()
    {
        using var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"{_project.ProjectName}-ip-plan.csv" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(dlg.FileName, IpPlanner.ToCsv(_report.Subnets, Lang.T), new UTF8Encoding(true)); } // BOM: Excel Türkçe karakter
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Lang.Alert(this, ex.Message, "Dışa aktarılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
