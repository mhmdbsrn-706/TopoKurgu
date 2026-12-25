using System.Diagnostics;
using System.Drawing.Drawing2D;
using NetSim.Core.Assessment;
using NetSim.Core.Models;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;
using NetSim.Data;
using NetSim.UI.Theme;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

/// <summary>Alt Alan 1: Başlangıç Merkezi. Seçim yapılınca DialogResult.OK ile kapanır.</summary>
public sealed class StartHubForm : StudioForm
{
    private static readonly string StudioVersion = typeof(StartHubForm).Assembly.GetName().Version!.ToString(3);
    private const int CardGap = 12;
    private readonly FlowLayoutPanel _main;
    private readonly TextBox _search = new() { PlaceholderText = "Projelerde ve şablonlarda ara…   (Ctrl+K)", Width = Px(440) };
    private readonly CheckBox _showPreviews = new() { Text = "Önizlemeler", Checked = true, AutoSize = true };
    private readonly List<Control> _previews = [];

    public bool FromLibrary { get; private set; }
    public LocalCopy? Copy { get; private set; }
    private readonly LocalProjectStore _store;
    public Project? SelectedProject { get; private set; }
    public string? SelectedPath { get; private set; }

    public StartHubForm(LocalProjectStore? store = null, bool offerRecovery = false)
    {
        _store = store ?? new();
        if (offerRecovery) Shown += (_, _) =>
        {
            try { if (_store.List(true).Count > 0) OpenLocal(true); }
            catch (Exception ex) when (LocalProjectStore.IsStorageError(ex))
            {
                Lang.Alert(this, ex.Message, "Kurtarma listesi okunamadı");
            }
        };
        Text = "TopoKurgu — Başlangıç Merkezi";
        Size = UiSize(1510, 920);
        WindowState = FormWindowState.Maximized;
        MinimumSize = UiSize(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Canvas;
        Font = UiFont("Segoe UI", 10f);

        _main = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = Space(26, 18, 24, 18), BackColor = Canvas,
        };
        _main.Controls.Add(Heading("TopoKurgu'ya Hoş Geldiniz", 18f));
        _main.Controls.Add(Subtle("Etkileşimli topoloji tuvalinde kurumsal ağlar tasarlayın, simüle edin ve analiz edin."));
        _main.Controls.Add(Row(
            ActionCard("+", Accent, "Boş Topoloji", "Boş mantıksal tuvalle başlayın.", PrimaryButton("+  Yeni Topoloji Oluştur", UiSize(0, 38), (_, _) => Finish(new Project(), null))),
            ActionCard("\uE838", Muted, "Proje Dosyası Aç", "Kayıtlı bir .nsim topolojisini yükleyin.", FlatButton("Dosyalara Göz At", UiSize(0, 38), (_, _) => OpenFile())),
            ActionCard("\uE8B6", Muted, "Yapılandırma Al", "IOS komutlarını yeni cihaza aktarın.", FlatButton("Yapılandırma İçe Aktar", UiSize(0, 38), (_, _) => ImportConfig()))));

        var labs = LabSeedFactory.Templates.Where(t => t.Code != "EMPTY").ToList();
        var cards = Row(labs.Select(TemplateCard).ToArray());
        var templatesTitle = SectionTitle("Başlangıç Şablonları", $"Tüm şablonlar ({labs.Count})  →", () =>
        {
            _search.Clear();
            _showPreviews.Checked = true;
            _main.AutoScrollPosition = Point.Empty;
            _main.AutoScrollPosition = new Point(0, Math.Max(0, cards.Top - 42));
        });
        _main.Controls.Add(templatesTitle);
        _main.Controls.Add(cards);
        var recentTitle = SectionTitle("Son Projeler", "Proje dosyası aç  →", OpenFile);
        _main.Controls.Add(recentTitle);
        var recent = RecentProjects();
        _main.Controls.Add(recent);
        _search.AccessibleName = "Laboratuvar ara. Tek sonucu Enter ile açın.";
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { _search.Clear(); e.SuppressKeyPress = true; return; }
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            var matches = labs.Where((_, i) => cards.Controls[i].Visible).ToList();
            if (matches.Count == 1) Finish(matches[0].Build(), null);
        };
        _search.TextChanged += (_, _) =>
        {
            var q = _search.Text.Trim();
            for (int i = 0; i < labs.Count; i++)
                cards.Controls[i].Visible = $"{labs[i].Code} {labs[i].Title} {labs[i].Description} {Lang.T(labs[i].Title)} {Lang.T(labs[i].Description)}".Contains(q, StringComparison.CurrentCultureIgnoreCase);
            foreach (DataGridViewRow r in recent.Rows)
                r.Visible = r.Cells[0].Value?.ToString()?.Contains(q, StringComparison.CurrentCultureIgnoreCase) == true;
            _main.AutoScrollPosition = Point.Empty;
        };
        _showPreviews.CheckedChanged += (_, _) =>
        {
            foreach (var preview in _previews) preview.Visible = _showPreviews.Checked;
            foreach (Control card in cards.Controls) card.Height = _showPreviews.Checked ? Px(276) : Px(156);
        };
        void LayoutRows()
        {
            int width = Math.Max(Px(760), _main.ClientSize.Width - _main.Padding.Horizontal - 10);
            _main.SuspendLayout();
            foreach (var row in _main.Controls.OfType<FlowLayoutPanel>())
            {
                row.MaximumSize = new Size(width, 0);
                int cols = Math.Min(row == cards ? 5 : row.Controls.Count, Math.Max(1, width / Px(row == cards ? 245 : 315)));
                foreach (Control card in row.Controls) card.Width = width / cols - CardGap;
            }
            templatesTitle.Width = recentTitle.Width = recent.Width = width - CardGap;
            _main.ResumeLayout();
        }
        _main.ClientSizeChanged += (_, _) => LayoutRows();
        Shown += (_, _) => LayoutRows();

        Controls.Add(_main);
        Controls.Add(BuildNav(cards, recent));
        Controls.Add(BuildTopBar());
        var menu = new MenuStrip { BackColor = ThemePalette.Panel };
        var file = new ToolStripMenuItem("Dosya");
        file.DropDownItems.Add("Yeni Topoloji", null, (_, _) => Finish(new Project(), null));
        file.DropDownItems.Add("Proje Aç", null, (_, _) => OpenFile());
        file.DropDownItems.Add("Proje kurtar...", null, (_, _) => OpenLocal(true));
        file.DropDownItems.Add("Önceki sürümler...", null, (_, _) => OpenLocal(false));
        file.DropDownItems.Add("SQL Express kitaplığı...", null, (_, _) =>
        {
            using var library = new ProjectLibraryForm();
            if (library.ShowDialog(this) != DialogResult.OK || library.SelectedProject == null) return;
            FromLibrary = true;
            Finish(library.SelectedProject, null);
        });
        file.DropDownItems.Add("Yapılandırma Al", null, (_, _) => ImportConfig());
        menu.Items.Add(file);
        menu.Items.Add("Ara", null, (_, _) => _search.Focus());
        var view = new ToolStripMenuItem("Görünüm");
        view.DropDownItems.Add("Önizlemeler", null, (_, _) => _showPreviews.Checked = !_showPreviews.Checked);
        StudioLook.AddMenu(view);
        menu.Items.Add(view);
        menu.Items.Add("Yardım", null, (_, _) => OpenGuide(this));
        Controls.Add(menu);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyData == (Keys.Control | Keys.K)) { _search.Focus(); _search.SelectAll(); e.SuppressKeyPress = true; } };
        Controls.Add(StatusBar(
            new ToolStripStatusLabel($"TopoKurgu {StudioVersion}"),
            new ToolStripStatusLabel("Yerel simülasyon motoru"),
            new ToolStripStatusLabel($"{labs.Count} laboratuvar şablonu")));
    }

    // ---------- Üst şerit + sol menü ----------
    private Panel BuildTopBar()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = Px(68), BackColor = Color.White };
        bar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Accent, 2.4f);
            var original = g.Save();
            g.ScaleTransform(Dpi / 120f, Dpi / 120f);
            Point[] nodes = [new(30, 22), new(54, 22), new(42, 34), new(30, 46), new(54, 46)];
            foreach (var n in nodes.Where((_, i) => i != 2)) g.DrawLine(pen, nodes[2], n);
            foreach (var n in nodes) g.FillEllipse(Brushes.White, n.X - 4, n.Y - 4, 8, 8);
            foreach (var n in nodes) g.DrawEllipse(pen, n.X - 4, n.Y - 4, 8, 8);
            g.Restore(original);
            using var line = new Pen(StudioLook.Line);
            g.DrawLine(line, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };
        var title = new FlowLayoutPanel { Location = new Point(Px(66), Px(14)), AutoSize = true, WrapContents = false, BackColor = Color.White };
        title.Controls.Add(new Label { Text = "TopoKurgu", AutoSize = true, Font = UiFont("Segoe UI", 16f, FontStyle.Bold), ForeColor = ThemePalette.Text });
        title.Controls.Add(new Pill($"v{StudioVersion}", ThemePalette.Text, ThemePalette.Panel) { Font = UiFont("Segoe UI", 9f), Margin = Space(8, 9, 0, 0) });
        bar.Controls.Add(title);
        bar.Controls.Add(_search);
        bar.Resize += (_, _) =>
        {
            _search.Width = Math.Clamp(bar.Width - Px(770), Px(260), Px(470));
            _search.Location = new Point((bar.Width - _search.Width) / 2, (bar.Height - _search.Height) / 2);
        };
        var profile = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, Width = Px(330), Padding = Space(0, 20, 14, 0), WrapContents = false };
        profile.Controls.Add(new Label { AutoSize = true, Text = Environment.UserName, ForeColor = Header, Font = UiFont("Segoe UI", 9f, FontStyle.Bold) });
        profile.Controls.Add(new Label { AutoSize = true, Text = "\uE77B", Font = UiFont("Segoe MDL2 Assets", 13f), ForeColor = Header });
        profile.Controls.Add(new Label { AutoSize = true, Text = "●   Yerel motor hazır     ", ForeColor = Success, Font = UiFont("Segoe UI", 9f) });
        bar.Controls.Add(profile);
        return bar;
    }

    private Panel BuildNav(Control templates, Control recent)
    {
        var nav = new Panel { Dock = DockStyle.Left, Width = Px(218), BackColor = Color.White, Padding = Space(16, 20, 16, 16) };
        nav.Paint += (_, e) => { using var pen = new Pen(Border); e.Graphics.DrawLine(pen, nav.Width - 1, 0, nav.Width - 1, nav.Height); };
        var items = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        Button home = null!;
        Button NavItem(string text, Action onClick)
        {
            var b = FlatButton(text, UiSize(184, 42), (_, _) => onClick());
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Padding = Space(10, 0, 0, 0);
            b.Margin = Space(0, 0, 0, 6);
            b.FlatAppearance.BorderSize = 0;
            b.Font = UiFont("Segoe UI", 10.5f);
            return b;
        }
        home = NavItem("⌂   Ana Sayfa", () => _main.AutoScrollPosition = Point.Empty);
        home.BackColor = Color.FromArgb(35, 75, 159);
        home.ForeColor = Color.White;
        items.Controls.Add(home);
        items.Controls.Add(NavItem("↺   Son Projeler", () => _main.ScrollControlIntoView(recent)));
        items.Controls.Add(NavItem("▦   Lab Şablonları", () => _main.ScrollControlIntoView(templates)));
        items.Controls.Add(NavItem("◇   Kampüs Örneği", () => Finish(CampusExample.Build(), null)));
        items.Controls.Add(NavItem("◇   IPv6 ve Servisler", () => Finish(ServiceExample.Build(), null)));
        items.Controls.Add(NavItem("▣   Yapılandırmalar", ImportConfig));
        items.Controls.Add(NavItem("↺   Proje kurtar", () => OpenLocal(true)));
        items.Controls.Add(NavItem("▤   Önceki sürümler", () => OpenLocal(false)));
        items.Controls.Add(new Label { AutoSize = false, Size = UiSize(180, 1), BackColor = Border, Margin = Space(0, 8, 0, 12) });
        items.Controls.Add(NavItem("▤   Kılavuz", () => OpenGuide(this)));
        items.Controls.Add(NavItem("⚙   Ayarlar", ViewSettings));
        void ViewSettings()
        {
            var view = Controls.OfType<MenuStrip>().Single().Items.OfType<ToolStripMenuItem>().Single(i => i.DropDownItems.ContainsKey("darkMode"));
            view.ShowDropDown();
        }
        _showPreviews.Visible = false;
        items.Controls.Add(_showPreviews);
        var info = new Card { Dock = DockStyle.Bottom, Height = Px(104), BackColor = Canvas, Padding = Space(10) };
        info.Controls.Add(new Label { Dock = DockStyle.Fill, Text = "TopoKurgu\n●  Yerel simülasyon\n.nsim  •  IOS CLI", TextAlign = ContentAlignment.MiddleLeft, ForeColor = Header, Font = UiFont("Segoe UI", 9f) });
        nav.Controls.Add(items);
        nav.Controls.Add(info);
        return nav;
    }

    private void ImportConfig()
    {
        using var dialog = new OpenFileDialog { Filter = "IOS yapılandırması|*.cfg;*.txt;*.ios;*.conf|Tüm dosyalar|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        using var choice = new StudioForm { Text = "Hedef cihaz", ClientSize = UiSize(360, 110), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog };
        var types = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Items = { "Yönlendirici", "Anahtar", "L3 Anahtar", "Güvenlik Duvarı" }, SelectedIndex = 0 };
        var ok = PrimaryButton("Yeni topolojiye aktar", UiSize(320, 38), (_, _) => choice.DialogResult = DialogResult.OK);
        ok.Dock = DockStyle.Bottom;
        choice.Padding = Space(14);
        choice.Controls.AddRange([types, ok]);
        if (choice.ShowDialog(this) != DialogResult.OK) return;
        var p = new Project { ProjectName = Path.GetFileNameWithoutExtension(dialog.FileName) };
        var d = DeviceFactory.Create(new[] { DeviceType.Router, DeviceType.SwitchL2, DeviceType.SwitchL3, DeviceType.Firewall }[types.SelectedIndex], p, 380, 220);
        p.Devices.Add(d);
        var session = new TerminalSession(d, p, new SimulationEngine(p));
        session.Execute("enable");
        session.Execute("configure terminal");
        var skipped = new List<string>();
        try
        {
            foreach (var raw in File.ReadLines(dialog.FileName))
            {
                var line = raw.Trim();
                if (line is "" or "!" or "enable" or "configure terminal" or "end") continue;
                if (session.Execute(line).Output.StartsWith('%'))
                {
                    skipped.Add(line);
                    // Geçersiz bir arayüzün alt komutlarını önceki porta uygulama.
                    if (line.StartsWith("interface ", StringComparison.OrdinalIgnoreCase))
                    {
                        session.Execute("end");
                        session.Execute("configure terminal");
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Lang.Alert(this, ex.Message, Text); return; }
        if (skipped.Count > 0 && Lang.Alert(this, $"{skipped.Count} satır uygulanamadı. İlk satırlar:\n{string.Join("\n", skipped.Take(4))}\nKalan yapılandırma açılsın mı?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        d.StartupConfigText = ConfigRenderer.RunningConfig(d, p);
        Finish(p, null);
    }

    internal static void OpenGuide(Form owner)
    {
        var name = StudioLook.English ? "QUICK_START.md" : "KULLANIM_KILAVUZU.md";
        var guide = new[] { Path.Combine(AppContext.BaseDirectory, name), Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", name) }
            .Select(Path.GetFullPath).FirstOrDefault(File.Exists);
        if (guide is null) { Lang.Alert(owner, "KULLANIM_KILAVUZU.md bulunamadı.", owner.Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        try { Process.Start(new ProcessStartInfo(guide) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception ex) { Lang.Alert(owner, ex.Message, owner.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    // ---------- Kartlar ----------
    private static Panel SectionTitle(string text, string action, Action click)
    {
        var strip = new Panel { Height = Px(36), Margin = Space(0, 12, 0, 4) };
        var link = new LinkLabel { Dock = DockStyle.Right, Width = Px(240), Text = action, TextAlign = ContentAlignment.MiddleRight,
            LinkColor = Accent, LinkBehavior = LinkBehavior.HoverUnderline, Font = UiFont("Segoe UI", 9f) };
        link.LinkClicked += (_, _) => click();
        strip.Controls.Add(Heading(text, 12.5f));
        strip.Controls.Add(link);
        return strip;
    }

    private static FlowLayoutPanel Row(params Control[] cards)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = UiSize(1120, 0), Margin = Padding.Empty, BackColor = Canvas };
        row.Controls.AddRange(cards);
        return row;
    }

    /// <summary>Simge solda, başlık/açıklama sağda, eylem butonu altta; metinler DPI'ya göre kendini boyutlar.</summary>
    private static Card ActionCard(string icon, Color iconColor, string title, string description, Button action)
    {
        var card = new Card { Size = UiSize(328, 147), Margin = new Padding(0, 0, CardGap, CardGap) };
        bool filled = iconColor == Accent;
        var badge = new Label { Text = filled ? "" : icon, Size = UiSize(46, 46), Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleCenter, Font = UiFont(IconButton.IconFont, 19f), ForeColor = iconColor };
        if (filled)
            badge.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var b = new SolidBrush(Accent);
                e.Graphics.FillEllipse(b, 1, 1, Px(43), Px(43));
                TextRenderer.DrawText(e.Graphics, icon, UiFont("Segoe UI", 18f, FontStyle.Bold), new Rectangle(0, -2, Px(46), Px(46)), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
        var text = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Padding = Space(12, 0, 0, 0) };
        text.Controls.Add(new Label { Text = title, AutoSize = true, Font = UiFont("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.Text, Margin = Space(0, 0, 0, 2) });
        text.Controls.Add(new Label { Text = description, AutoSize = true, MaximumSize = UiSize(320, 0), ForeColor = Muted, Font = UiFont("Segoe UI", 8.5f) });
        var top = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        top.SizeChanged += (_, _) => text.Controls[1].MaximumSize = new Size(Math.Max(Px(168), top.Width - Px(72)), 0);
        top.Controls.Add(text);
        top.Controls.Add(badge);
        action.Dock = DockStyle.Bottom;
        action.Height = Px(38);
        card.Controls.Add(top);
        card.Controls.Add(action);
        return card;
    }

    private Card TemplateCard(LabTemplate template)
    {
        var project = template.Build();
        var card = new Card { Size = UiSize(196, 276), Margin = new Padding(0, 0, CardGap, CardGap), Padding = Space(2), Cursor = Cursors.Hand };
        var preview = new Panel { Dock = DockStyle.Top, Height = Px(118), BackColor = Color.FromArgb(248, 250, 252) };
        _previews.Add(preview);
        preview.Paint += (_, e) => DrawPreview(e.Graphics, preview.ClientRectangle, project);
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Padding = Space(10, 8, 6, 6) };
        var title = new Label { Text = template.Title, AutoSize = true, MaximumSize = UiSize(174, 0), Font = UiFont("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = ThemePalette.Text, Margin = Space(0, 0, 0, 4) };
        var (fore, back) = DifficultyColors(template.Difficulty);
        var pills = new FlowLayoutPanel { AutoSize = true, MaximumSize = UiSize(186, 0), BackColor = Color.White, Margin = Padding.Empty };
        pills.Controls.Add(new Pill(template.Difficulty.Split('–')[0].Replace("Beginner", "Başlangıç").Replace("Intermediate", "Orta").Replace("Advanced", "İleri"), fore, back));
        pills.Controls.Add(new Pill($"{project.Devices.Count} cihaz", ThemePalette.Text, ThemePalette.Panel));
        var description = new Label { Text = template.Description, AutoSize = true, MaximumSize = UiSize(174, 0), ForeColor = Muted, Font = UiFont("Segoe UI", 9f), Margin = Space(0, 4, 0, 0) };
        body.Controls.AddRange([title, pills, description]);
        body.SizeChanged += (_, _) => title.MaximumSize = pills.MaximumSize = description.MaximumSize = new Size(Math.Max(Px(160), body.Width - Px(20)), 0);
        foreach (Control pill in pills.Controls) pill.Click += (_, _) => Finish(template.Build(), null);
        card.Controls.Add(body);
        card.Controls.Add(preview);
        foreach (Control c in new Control[] { card, preview, body, title, pills, description })
            c.Click += (_, _) => Finish(template.Build(), null); // önizleme projesi değil, temiz bir kopya açılır
        card.MouseEnter += (_, _) => { card.BorderColor = Accent; card.Invalidate(); };
        card.MouseLeave += (_, _) => { card.BorderColor = Border; card.Invalidate(); };
        return card;
    }

    /// <summary>Şablon topolojisini karta sığacak şekilde küçük ölçekte çizer.</summary>
    private static void DrawPreview(Graphics g, Rectangle area, Project project)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (project.Devices.Count == 0) return;
        float minX = project.Devices.Min(d => d.PosX), maxX = project.Devices.Max(d => d.PosX);
        float minY = project.Devices.Min(d => d.PosY), maxY = project.Devices.Max(d => d.PosY);
        const float pad = 22;
        float scale = Math.Min((area.Width - 2 * pad) / Math.Max(1, maxX - minX), (area.Height - 2 * pad) / Math.Max(1, maxY - minY));
        scale = Math.Min(scale, 0.6f);
        float offX = area.Left + (area.Width - (maxX - minX) * scale) / 2, offY = area.Top + (area.Height - (maxY - minY) * scale) / 2;
        PointF At(Device d) => new(offX + (d.PosX - minX) * scale, offY + (d.PosY - minY) * scale);
        foreach (var vlan in project.Vlans.Where(v => v.VlanId > 1))
        {
            var nodes = project.Devices.Where(d => d.IsHost && project.LinksOf(d).Any(l =>
                project.FindInterfaceOwner(l.SourceInterfaceId) is { } a &&
                project.FindInterfaceOwner(l.TargetInterfaceId) is { } b &&
                (a.Device.IsSwitch ? a.Interface : b.Interface).AccessVlanId == vlan.VlanId)).Select(At).ToList();
            if (nodes.Count == 0) continue;
            var rect = new RectangleF(nodes.Min(n => n.X) - 17, nodes.Min(n => n.Y) - 16,
                nodes.Max(n => n.X) - nodes.Min(n => n.X) + 34, nodes.Max(n => n.Y) - nodes.Min(n => n.Y) + 32);
            using var zone = Ui.Rounded(rect, 5);
            using var tint = new SolidBrush(Color.FromArgb(48, vlan.VlanId == 10 ? Accent : Success));
            g.FillPath(tint, zone);
        }
        using var pen = new Pen(Color.FromArgb(100, 116, 139), 1.2f);
        foreach (var l in project.Links)
            if (project.FindInterfaceOwner(l.SourceInterfaceId) is { } a && project.FindInterfaceOwner(l.TargetInterfaceId) is { } b)
            {
                pen.Color = l.CableType is CableType.SerialDCE or CableType.SerialDTE ? Color.IndianRed : Muted;
                g.DrawLine(pen, At(a.Device), At(b.Device));
            }
        foreach (var d in project.Devices)
        {
            var p = At(d);
            Ui.DrawDevice(g, new RectangleF(p.X - 13, p.Y - 10, 26, 20), d.Type);
        }
    }

    private DataGridView RecentProjects()
    {
        var files = RecentFiles.Load();
        var grid = StyleGrid(new DataGridView
        {
            Size = new Size(1080, 40 + Math.Max(2, files.Count) * 34), ReadOnly = true, AllowUserToAddRows = false, AllowUserToResizeRows = false,
            RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ScrollBars = ScrollBars.None,
        });
        grid.RowTemplate.Height = Px(34);
        grid.Columns.Add("Name", "Proje Adı");
        grid.Columns.Add("Folder", "Klasör");
        grid.Columns.Add("Type", "Topoloji");
        grid.Columns.Add("Count", "Cihazlar");
        grid.Columns.Add("Modified", "Son Değişiklik");
        grid.Columns.Add("Status", "Durum");
        grid.Columns["Count"]!.FillWeight = 62;
        grid.Columns["Name"]!.FillWeight = 140;
        grid.Columns["Modified"]!.FillWeight = 116;
        var open = new DataGridViewButtonColumn { HeaderText = "İşlem", Text = "Projeyi Aç", UseColumnTextForButtonValue = true, FlatStyle = FlatStyle.Flat, FillWeight = 70 };
        open.DefaultCellStyle.BackColor = Accent;
        open.DefaultCellStyle.ForeColor = Color.White;
        open.DefaultCellStyle.SelectionBackColor = Accent;
        open.DefaultCellStyle.Padding = Space(6, 4, 6, 4);
        grid.Columns.Add(open);
        foreach (var f in files)
        {
            Project? p = null;
            try { p = NsimJsonSerializer.Load(f); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { }
            grid.Rows.Add(Path.GetFileName(f), Path.GetDirectoryName(f) ?? "", p?.TopologyType ?? "—", p?.Devices.Count.ToString() ?? "—", File.GetLastWriteTime(f).ToString("dd.MM.yyyy HH:mm"), p == null ? "⚠ Okunamadı" : "● Hazır");
            grid.Rows[grid.Rows.Count - 1].Cells["Status"].Style.ForeColor = p == null ? LinkDown : Success;
        }
        if (files.Count == 0) grid.Paint += (_, e) => TextRenderer.DrawText(e.Graphics, Lang.T("Son açılan projeler burada listelenir."), grid.Font, new Point(12, 55), Muted);
        grid.DataBindingComplete += (_, _) => grid.ClearSelection();
        foreach (DataGridViewColumn col in grid.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.CellClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == open.Index) Open(files[e.RowIndex]); };
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Open(files[e.RowIndex]); };
        grid.Shown(g => g.ClearSelection());
        return grid;
    }

    private void OpenLocal(bool recovery)
    {
        using var picker = new LocalCopiesForm(_store, recovery);
        if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedProject == null) return;
        Copy = picker.Selection;
        Finish(picker.SelectedProject, null);
    }

    private void OpenFile()
    {
        using var dlg = new OpenFileDialog { Filter = "TopoKurgu Projesi (*.nsim)|*.nsim" };
        if (dlg.ShowDialog(this) == DialogResult.OK) Open(dlg.FileName);
    }

    private void Open(string path)
    {
        try { Finish(NsimJsonSerializer.Load(path), path); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Lang.Alert(this, ex.Message, "Dosya açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Finish(Project project, string? path)
    {
        SelectedProject = project;
        SelectedPath = path;
        DialogResult = DialogResult.OK;
    }
}

/// <summary>Son açılan/kaydedilen projeler: %LOCALAPPDATA%\NetSimStudio\recent.txt (en yeni üstte, en fazla 8).</summary>
public static class RecentFiles
{
    private static readonly string StorePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetSimStudio", "recent.txt");

    public static List<string> Load()
    {
        try { return File.Exists(StorePath) ? File.ReadAllLines(StorePath).Where(File.Exists).Distinct().Take(8).ToList() : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    public static void Add(string path)
    {
        try
        {
            var list = Load();
            list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, Path.GetFullPath(path));
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            File.WriteAllLines(StorePath, list.Take(8));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // liste kaybı projeyi etkilemez
    }
}

internal static class ControlExtensions
{
    /// <summary>DataGridView ilk gösterimde ilk satırı seçer; form gösterildikten sonra temizlenir.</summary>
    public static void Shown(this DataGridView grid, Action<DataGridView> action) =>
        grid.HandleCreated += (_, _) => grid.BeginInvoke(() => action(grid));
}
