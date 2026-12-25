using System.ComponentModel;
using NetSim.Core.Commands;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using NetSim.Data.Serialization;
using NetSim.Data;
using NetSim.UI.Controls;
using NetSim.UI.Theme;

namespace NetSim.UI.Forms;

public sealed record PduRow(string Durum, string Kaynak, string Hedef, string Sonuç,
    [property: Browsable(false)] Device? From = null, [property: Browsable(false)] Device? To = null);

/// <summary>Ana çalışma kabuğu: menü, sağ araç şeridi, Logical tuval, alt dock (cihaz/kablo + PDU/olay listesi).</summary>
public sealed class MainWorkspaceForm : StudioForm
{
    private readonly TopologyCanvasControl _canvas = new() { Dock = DockStyle.Fill };
    private readonly UndoRedoManager _history = new();
    private readonly Dictionary<Guid, Form> _windows = new();
    private CheckResultsForm? _checkResults;
    private readonly BindingList<PduRow> _pduRows = new();
    private readonly DataGridView _eventGrid = ReadOnlyGrid();
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly SimulationPanel _simPanel;
    private readonly Button _realtimeButton, _simulationButton;
    private readonly ToolStripStatusLabel _devicesLabel = new(), _linksLabel = new(), _modeLabel = new(), _zoomLabel = new();
    private readonly Label _crumb = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = Space(12, 0, 0, 0), Font = UiFont("Segoe UI", 9.5f) };
    private readonly List<(IconButton Button, CanvasTool Tool)> _toolButtons = new();
    private bool _simulationMode, _physical;
    private readonly PhysicalWorkspace _rack;
    private readonly Button _logicalButton, _physicalButton;
    private readonly Panel _tools;
    private readonly SplitContainer _dock;
    private readonly Button _zoomReset;
    private readonly Label _clock = new() { Dock = DockStyle.Right, Width = Px(105), TextAlign = ContentAlignment.MiddleCenter };
    private readonly System.Diagnostics.Stopwatch _elapsed = System.Diagnostics.Stopwatch.StartNew();
    private Project _project = null!;
    private SimulationEngine _engine = null!;
    private IReadOnlyList<SimulationEvent> _lastEvents = [];
    private string? _path;
    private bool _dirty;
    private string? _cleanDocument;
    private readonly LocalProjectStore _local;
    private RecoverySession? _recovery;
    private readonly System.Windows.Forms.Timer _autosave = new() { Interval = 15000 };

    public MainWorkspaceForm(Project project, string? path, bool fromLibrary = false,
        LocalCopy? copy = null, LocalProjectStore? store = null)
    {
        _local = store ?? new();
        _autosave.Tick += (_, _) => Checkpoint();
        FormClosed += (_, _) => FinishSession();
        Disposed += (_, _) => { _autosave.Dispose(); _recovery?.Dispose(); };
        Size = UiSize(1540, 940);
        WindowState = FormWindowState.Maximized;
        MinimumSize = UiSize(1140, 670);
        StartPosition = FormStartPosition.CenterScreen;
        Font = UiFont("Segoe UI", 9f);

        _zoomReset = ThemePalette.FlatButton("%100", UiSize(58, 36), (_, _) => ZoomBy(0));
        _canvas.History = _history;
        _canvas.StatusChanged += s => { _status.Text = s; SyncToolButtons(); };
        _canvas.Paint += (_, _) => UpdateCounts();
        _canvas.TopologyChanged += MarkDirty;
        _canvas.DeviceActivated += OpenDeviceWindow;
        _canvas.PduRequested += (a, b) => RunPdu(a, b);
        _canvas.InspectRequested += d => new InspectForm(d, _project, _engine).Show(this);
        _canvas.DeviceSummary = DeviceSummary;
        _eventGrid.CellDoubleClick += (_, e) => Inspect(_lastEvents, e.RowIndex);
        _simPanel = new SimulationPanel(_canvas) { Visible = false };
        _simPanel.InspectRequested += Inspect;
        _realtimeButton = Segment("●  Gerçek Zamanlı", () => SetMode(simulation: false));
        _simulationButton = Segment("▷  Simülasyon", () => SetMode(simulation: true));

        _logicalButton = Segment("↗  Mantıksal", () => SwitchWorkspace(false));
        _physicalButton = Segment("▤  Fiziksel", () => SwitchWorkspace(true));
        _rack = new PhysicalWorkspace(_canvas, OpenDeviceWindow) { Visible = false };
        _tools = BuildToolStrip();
        _dock = BuildBottomDock();
        _simPanel.CloseRequested += () => SetMode(false);
        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => _clock.Text = _elapsed.Elapsed.ToString(@"hh\:mm\:ss");
        timer.Start();
        Disposed += (_, _) => timer.Dispose();
        var menu = BuildMenu();
        var crumbBar = new Panel { Dock = DockStyle.Top, Height = Px(32), BackColor = ThemePalette.Panel };
        _crumb.TextAlign = ContentAlignment.MiddleCenter;
        crumbBar.Controls.Add(_crumb);

        // Dock sırası: Fill önce, kenarlar sonra eklenir (son eklenen en dışta yerleşir).
        Controls.Add(_rack);
        Controls.Add(_canvas);
        Controls.Add(_simPanel);
        Controls.Add(_tools);
        Controls.Add(crumbBar);
        Controls.Add(_dock);
        Controls.Add(BuildTopToolbar());
        Controls.Add(ThemePalette.StatusBar(_status, _devicesLabel, _linksLabel, _modeLabel, _zoomLabel));
        Controls.Add(menu);
        MainMenuStrip = menu;

        LoadProject(project, path, fromLibrary, copy);
        SwitchWorkspace(false);
        Shown += (_, _) => _canvas.Fit();
    }

    // ---------- Yerleşim ----------
    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip { BackColor = Color.White, Padding = Space(8, 3, 0, 4) };
        var file = new ToolStripMenuItem("&Dosya");
        file.DropDownItems.Add(Item("Başlangıç Merkezi ve şablonlar...", Keys.None, () =>
        {
            if (!ConfirmDiscard()) return;
            using var hub = new StartHubForm(_local);
            if (hub.ShowDialog(this) == DialogResult.OK && hub.SelectedProject != null)
                LoadProject(hub.SelectedProject, hub.SelectedPath, hub.FromLibrary, hub.Copy);
        }));
        file.DropDownItems.Add(Item("Yeni", Keys.Control | Keys.N, () => { if (ConfirmDiscard()) LoadProject(new Project(), null); }));
        file.DropDownItems.Add(Item("Aç...", Keys.Control | Keys.O, OpenFile));
        file.DropDownItems.Add(Item("Kaydet", Keys.Control | Keys.S, () => Save(saveAs: false)));
        file.DropDownItems.Add(Item("Farklı Kaydet...", Keys.Control | Keys.Shift | Keys.S, () => Save(saveAs: true)));
        file.DropDownItems.Add(Item("Önceki sürümler...", Keys.None, () => OpenLocal(false)));
        file.DropDownItems.Add(Item("Proje kurtar...", Keys.None, () => OpenLocal(true)));
        file.DropDownItems.Add(Item("SQL Express kitaplığı...", Keys.None, () =>
        {
            using var library = new ProjectLibraryForm(_project);
            if (library.ShowDialog(this) == DialogResult.OK && library.SelectedProject != null && ConfirmDiscard())
                LoadProject(library.SelectedProject, null, true);
        }));
        file.DropDownItems.Add(Item("Baskı Önizleme", Keys.Control | Keys.Shift | Keys.P, PrintPreview));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item("Çıkış", Keys.None, Close));

        var edit = new ToolStripMenuItem("Dü&zen");
        edit.DropDownItems.Add(Item("Geri Al", Keys.Control | Keys.Z, () => { if (_history.CanUndo) { _history.Undo(); AfterHistory(); } }));
        edit.DropDownItems.Add(Item("Yinele", Keys.Control | Keys.Y, () => { if (_history.CanRedo) { _history.Redo(); AfterHistory(); } }));
        edit.DropDownItems.Add(Item("Seçili Cihazı Sil", Keys.Delete, _canvas.DeleteSelected));
        edit.DropDownItems.Add(Item("Cihaz kümeleri...", Keys.Control | Keys.G, () =>
        {
            if (_physical) SwitchWorkspace(false);
            using var groups = new ClusterForm(_canvas);
            if (groups.ShowDialog(this) == DialogResult.OK) _canvas.FocusDevices();
        }));

        var tools = new ToolStripMenuItem("&Araçlar");
        tools.DropDownItems.Add(Item("IP && VLAN Planlayıcı...", Keys.Control | Keys.P, OpenPlanner));
        tools.DropDownItems.Add(Item("VLSM Planlayıcı...", Keys.Control | Keys.L, () => { using var f = new VlsmPlannerForm(); f.ShowDialog(this); }));
        tools.DropDownItems.Add(Item("Topolojiyi Doğrula", Keys.F7, ValidateTopology));
        tools.DropDownItems.Add(Item("Sonuç Kontrolü (Değerlendirme)...", Keys.F8, OpenCheckResults));
        tools.DropDownItems.Add(Item("ARP/MAC Tablolarını Temizle", Keys.None, () => { _engine.ResetTables(); _status.Text = "Tablolar temizlendi."; }));

        var view = new ToolStripMenuItem("&Görünüm");
        view.DropDownItems.Add(Item("Mantıksal", Keys.Control | Keys.D1, () => SwitchWorkspace(false)));
        view.DropDownItems.Add(Item("Fiziksel", Keys.Control | Keys.D2, () => SwitchWorkspace(true)));
        view.DropDownItems.Add(Item("Cihazları klavyeyle seç", Keys.F6, () =>
        {
            if (_physical) SwitchWorkspace(false);
            _canvas.FocusDevices();
        }));
        StudioLook.AddMenu(view);
        view.DropDownItems.Add(Item("Ekrana sığdır", Keys.Control | Keys.D0, () => { SwitchWorkspace(false); _canvas.Fit(); }));
        view.DropDownItems.Add(Item("PDU listesini göster / gizle", Keys.Control | Keys.D3, () => _dock.Panel2Collapsed = !_dock.Panel2Collapsed));
        var planner = new ToolStripMenuItem("IP / VLAN");
        planner.DropDownItems.Add(Item("IP ve VLAN Planlayıcı", Keys.None, OpenPlanner));
        planner.DropDownItems.Add(Item("VLSM", Keys.None, () => { using var f = new VlsmPlannerForm(); f.ShowDialog(this); }));
        var diag = new ToolStripMenuItem("&Tanılama");
        diag.DropDownItems.Add(Item("Topolojiyi doğrula", Keys.None, ValidateTopology));
        diag.DropDownItems.Add(Item("Sonuç kontrolü", Keys.None, OpenCheckResults));
        var teacher = new ToolStripMenuItem("&Eğitmen");
        teacher.DropDownItems.Add(Item("Ödev ve kurallar...", Keys.Control | Keys.Shift | Keys.E, () =>
        {
            using var form = new AssignmentForm(_project);
            if (form.ShowDialog(this) != DialogResult.OK) return;
            _checkResults?.Close();
            MarkDirty();
            UpdateCrumb();
            _status.Text = "Ödev güncellendi. F8 ile sınayın ve Ctrl+S ile kaydedin.";
        }));
        teacher.DropDownItems.Add(Item("Geçmiş raporlar...", Keys.None, () =>
        {
            using var history = new ReportHistoryForm(_project);
            history.ShowDialog(this);
        }));
        menu.Items.AddRange([file, edit, view, tools, planner, diag, teacher, Item("&Yardım", Keys.F1, () => StartHubForm.OpenGuide(this))]);
        menu.Items.Add(new ToolStripLabel("●   " + Environment.UserName + "    ") { Alignment = ToolStripItemAlignment.Right, ForeColor = ThemePalette.Header });
        return menu;
    }

    private static ToolStripMenuItem Item(string text, Keys keys, Action onClick)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeys = keys };
        item.Click += (_, _) => onClick();
        return item;
    }

    private void SwitchWorkspace(bool physical)
    {
        _physical = physical;
        _canvas.SetTool(CanvasTool.Select);
        _canvas.Visible = _tools.Visible = _dock.Visible = !physical;
        _rack.Visible = physical;
        _simPanel.Visible = !physical && _simulationMode;
        if (physical) _rack.RefreshRack();
        else if (Visible) _canvas.Fit();
        foreach (var b in new[] { _logicalButton, _physicalButton })
        {
            bool active = b == (physical ? _physicalButton : _logicalButton);
            b.BackColor = active ? Color.FromArgb(37, 82, 166) : ThemePalette.Panel;
            b.ForeColor = active ? Color.White : ThemePalette.Text;
        }
        UpdateCounts();
        UpdateCrumb();
    }

    private static Button Segment(string text, Action onClick)
    {
        var b = ThemePalette.FlatButton(text, UiSize(124, 36), (_, _) => onClick());
        b.Margin = Space(0);
        b.AutoSize = true;
        b.MinimumSize = UiSize(118, 36);
        b.Font = UiFont("Segoe UI", 9.5f, FontStyle.Bold);
        return b;
    }

    /// <summary>Üst araç çubuğu: dosya, geçmiş, yakınlaştırma, araçlar; sağda Realtime/Simulation anahtarı.</summary>
    private Panel BuildTopToolbar()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = Px(58), BackColor = Color.White };
        bar.Paint += (_, e) => { using var pen = new Pen(ThemePalette.Border); e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1); };
        var tips = new ToolTip();
        var left = new FlowLayoutPanel { Dock = DockStyle.Left, Width = Px(530), Padding = Space(8, 4, 0, 0), WrapContents = false, BackColor = Color.White };
        void Add(string glyph, string text, string tip, Action onClick)
        {
            var b = new IconButton(glyph, "", UiSize(35, 42), (_, _) => onClick()) { AccessibleName = text, GlyphSize = 12.5f, Margin = Space(0, 2, 0, 0) };
            StudioLook.BindTip(tips, b, tip);
            left.Controls.Add(b);
        }
        void Separator() => left.Controls.Add(new Label { AutoSize = false, Size = UiSize(1, 40), BackColor = ThemePalette.Border, Margin = Space(5, 4, 5, 0) });

        Add("\uE8A5", "Yeni", "Yeni proje (Ctrl+N)", () => { if (ConfirmDiscard()) LoadProject(new Project(), null); });
        Add("\uE8E5", "Aç", "Proje aç (Ctrl+O)", OpenFile);
        Add("\uE74E", "Kaydet", "Kaydet (Ctrl+S)", () => Save(saveAs: false));
        Add("\uE749", "Yazdır", "Baskı önizleme", PrintPreview);
        Separator();
        Add("\uE7A7", "Geri Al", "Geri al (Ctrl+Z)", () => { if (_history.CanUndo) { _history.Undo(); AfterHistory(); } });
        Add("\uE7A6", "Yinele", "Yinele (Ctrl+Y)", () => { if (_history.CanRedo) { _history.Redo(); AfterHistory(); } });
        Separator();
        Add("\uE8A3", "Yakınlaştır", "Yakınlaştır (fare tekerleği)", () => ZoomBy(1.2f));
        Add("\uE71F", "Uzaklaştır", "Uzaklaştır", () => ZoomBy(1 / 1.2f));
        _zoomReset.Margin = Space(0, 5, 0, 0);
        StudioLook.BindTip(tips, _zoomReset, "Yakınlaştırmayı sıfırla");
        left.Controls.Add(_zoomReset);
        Separator();
        Add("\uE9D5", "Doğrula", "Topolojiyi doğrula (F7)", ValidateTopology);
        Add("\uE73E", "Sonuç Kontrolü", "Değerlendirme sonuçları (F8)", OpenCheckResults);
        Add("\uE968", "IP Planlayıcı", "IP ve VLAN Planlayıcı (Ctrl+P)", OpenPlanner);
        Add("\uE8EF", "VLSM", "VLSM Planlayıcı (Ctrl+L)", () => { using var f = new VlsmPlannerForm(); f.ShowDialog(this); });

        var workspace = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.White };
        workspace.Controls.AddRange([_logicalButton, _physicalButton]);
        var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, Padding = Space(0, 9, 10, 0), WrapContents = false, BackColor = Color.White };
        bar.Resize += (_, _) =>
        {
            _clock.Visible = bar.Width >= Px(1230);
            workspace.Location = new Point(Math.Max(Px(532), (bar.Width - workspace.Width) / 2), Px(9));
        };
        right.Controls.AddRange([_realtimeButton, _simulationButton]);
        bar.Controls.Add(workspace);
        bar.Controls.Add(left);
        bar.Controls.Add(right);
        bar.Controls.Add(_clock);
        return bar;
    }

    /// <summary>Sol dikey araç şeridi: Seç / Sil / Simple PDU.</summary>
    private Panel BuildToolStrip()
    {
        var strip = new FlowLayoutPanel { Dock = DockStyle.Left, Width = Px(54), AutoScroll = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, BackColor = Color.White, Padding = Space(5, 10, 0, 0) };
        strip.Paint += (_, e) => { using var pen = new Pen(ThemePalette.Border); e.Graphics.DrawLine(pen, strip.Width - 1, 0, strip.Width - 1, strip.Height); };
        var tips = new ToolTip();
        foreach (var (glyph, tip, tool) in new[]
        {
            ("", "Seç / taşı (sağ tık: iptal)", CanvasTool.Select),
            ("\uE74D", "Cihaz veya kablo sil", CanvasTool.Delete),
            ("\uE715", "Basit PDU (ICMP ping)", CanvasTool.Pdu),
            ("\uE721", "İncele: cihazın ARP / MAC / yönlendirme tabloları", CanvasTool.Inspect),
            ("\uE70B", "Not ekle", CanvasTool.Note),
            ("\uE8B3", "Alan kutusu çiz (ör. HQ LAN)", CanvasTool.Area),
        })
        {
            var b = new IconButton(glyph, "", UiSize(42, 40), (_, _) => { _canvas.SetTool(tool); SyncToolButtons(); }) { GlyphSize = 13f, Margin = Space(0, 0, 0, 6) };
            if (tool == CanvasTool.Select) b.DrawIcon = DrawArrow;
            b.AccessibleName = tip;
            StudioLook.BindTip(tips, b, tip);
            _toolButtons.Add((b, tool));
            strip.Controls.Add(b);
        }
        var fit = new IconButton("\uE740", "", UiSize(42, 40), (_, _) => _canvas.Fit()) { AccessibleName = "Ekrana sığdır" };
        StudioLook.BindTip(tips, fit, "Ekrana sığdır (Ctrl+0)");
        strip.Controls.Add(fit);
        strip.ClientSizeChanged += (_, _) =>
        {
            int size = Math.Clamp((strip.Height - strip.Padding.Vertical) / strip.Controls.Count - Px(6) - 2, Px(20), Px(40));
            strip.AutoScroll = strip.Height < strip.Padding.Vertical + (size + Px(6)) * strip.Controls.Count;
            strip.Width = Px(54) + (strip.AutoScroll ? SystemInformation.VerticalScrollBarWidth : 0);
            foreach (Control control in strip.Controls) control.Height = size;
        };
        SyncToolButtons();
        return strip;
    }

    private void ZoomBy(float factor)
    {
        if (_physical) { _rack.ZoomBy(factor); UpdateCounts(); }
        else _canvas.ZoomBy(factor);
    }

    private void PrintPreview()
    {
        using var document = new System.Drawing.Printing.PrintDocument { DocumentName = _project.ProjectName };
        if (!document.PrinterSettings.IsValid)
        {
            Lang.Alert(this, "Kullanılabilir bir yazıcı bulunamadı.", Text);
            return;
        }
        Control view = _physical ? _rack : _canvas;
        using var snapshot = new Bitmap(view.Width, view.Height);
        view.DrawToBitmap(snapshot, new Rectangle(Point.Empty, view.Size));
        document.DefaultPageSettings.Landscape = true;
        document.PrintPage += (_, e) =>
        {
            float scale = Math.Min((float)e.MarginBounds.Width / snapshot.Width, (float)e.MarginBounds.Height / snapshot.Height);
            e.Graphics?.DrawImage(snapshot, e.MarginBounds.Left, e.MarginBounds.Top, snapshot.Width * scale, snapshot.Height * scale);
        };
        using var dialog = new PrintPreviewDialog { Document = document, Width = Px(1080), Height = Px(740) };
        dialog.ShowDialog(this);
    }

    private static void DrawArrow(Graphics g, RectangleF r)
    {
        float x = r.X + r.Width / 2 - 6, y = r.Y + r.Height / 2 - 9;
        using var brush = new SolidBrush(StudioLook.Ink);
        g.FillPolygon(brush, [new PointF(x, y), new PointF(x, y + 16), new PointF(x + 4.5f, y + 12), new PointF(x + 8, y + 18), new PointF(x + 10, y + 17), new PointF(x + 6.5f, y + 11), new PointF(x + 12, y + 11)]);
    }

    private void SyncToolButtons()
    {
        foreach (var (button, tool) in _toolButtons) button.Active = _canvas.Tool == tool;
    }

    private SplitContainer BuildBottomDock()
    {
        // Size önce verilir; yoksa SplitterDistance varsayılan 150px genişlikte kırpılır.
        var split = new SplitContainer { Size = UiSize(1400, 176), FixedPanel = FixedPanel.Panel2, SplitterDistance = Px(864), Dock = DockStyle.Bottom, BackColor = ThemePalette.Border, SplitterWidth = 1 };
        split.Panel1.BackColor = split.Panel2.BackColor = Color.White;

        // Sol: kategori sekmeleri + cihaz/kablo kutucukları
        var tiles = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = false, Padding = Space(12, 8, 0, 0), BackColor = Color.White };
        IconButton Tile(string text, Action<Graphics, RectangleF> icon, Action onClick) =>
            new(string.Empty, text, UiSize(106, 90), (_, _) => onClick()) { DrawIcon = icon, Bordered = false, Margin = Space(0, 0, 10, 0) };
        var categories = new DeviceType[][]
        {
            [DeviceType.Router, DeviceType.SwitchL2, DeviceType.SwitchL3, DeviceType.Hub, DeviceType.Firewall],
            [DeviceType.Pc, DeviceType.Laptop, DeviceType.Server, DeviceType.Printer],
            [DeviceType.AccessPoint],
        };
        var cables = new[]
        {
            ("Düz Kablo", CableType.CopperStraightThrough), ("Çapraz Kablo", CableType.CopperCrossOver), ("Seri DCE", CableType.SerialDCE),
            ("Seri DTE", CableType.SerialDTE), ("Fiber", CableType.Fiber), ("Konsol", CableType.Console),
        };
        var tabs = new TabStrip("Ağ Cihazları", "Uç Cihazlar", "Kablosuz", "⚡ Bağlantılar");
        tabs.UseFilledSelection(stretch: true);
        tabs.Selected += index =>
        {
            tiles.SuspendLayout();
            while (tiles.Controls.Count > 0) tiles.Controls[0].Dispose();
            if (index < categories.Length)
                foreach (var type in categories[index])
                {
                    var tile = Tile(ThemePalette.DeviceName(type), (g, r) => Ui.DrawDevice(g, new RectangleF(r.X + (r.Width - 64) / 2, r.Y + (r.Height - 44) / 2, 64, 44), type), () => _canvas.BeginPlace(type));
                    Rectangle? threshold = null;
                    tile.MouseDown += (_, e) =>
                    {
                        var size = SystemInformation.DragSize;
                        if (e.Button == MouseButtons.Left)
                            threshold = new Rectangle(e.X - size.Width / 2, e.Y - size.Height / 2, size.Width, size.Height);
                    };
                    tile.MouseUp += (_, _) => threshold = null;
                    tile.MouseMove += (_, e) =>
                    {
                        if (e.Button != MouseButtons.Left || threshold is not { } area || area.Contains(e.Location)) return;
                        threshold = null;
                        var data = new DataObject();
                        data.SetData(TopologyCanvasControl.DeviceFormat, type.ToString());
                        tile.DoDragDrop(data, DragDropEffects.Copy);
                    };
                    tiles.Controls.Add(tile);
                }
            else
            {
                tiles.Controls.Add(Tile("Otomatik", DrawAutoCable, _canvas.BeginAutoCable));
                foreach (var (text, cable) in cables)
                    tiles.Controls.Add(Tile(text, (g, r) => DrawCableIcon(g, r, cable), () => _canvas.BeginCable(cable)));
            }
            tiles.ResumeLayout();
        };
        split.Panel1.Controls.Add(tiles);
        split.Panel1.Controls.Add(tabs);
        tabs.Select(0);

        // Sağ: PDU listesi / olay listesi
        var pduGrid = ThemePalette.StyleGrid(ReadOnlyGrid());
        pduGrid.DataSource = _pduRows;
        pduGrid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && pduGrid.Columns[e.ColumnIndex].DataPropertyName == nameof(PduRow.Durum))
                e.CellStyle!.ForeColor = e.Value switch
                {
                    "Başarılı" => ThemePalette.LinkUp,
                    "Sürüyor" => ThemePalette.LinkWarn,
                    _ => ThemePalette.LinkDown,
                };
        };
        pduGrid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Fire(_pduRows[e.RowIndex]); };
        PduRow? Current() => pduGrid.CurrentRow?.Index is int i && i >= 0 && i < _pduRows.Count ? _pduRows[i] : null;
        var actions = new ContextMenuStrip();
        actions.Opening += (_, _) => StudioLook.StyleStrip(actions);
        actions.Items.Add("▶  Gönder", null, (_, _) => { if (Current() is { } r) Fire(r); });
        actions.Items.Add("Tümünü Gönder", null, (_, _) =>
        {
            var all = _pduRows.Reverse().ToList(); // en eski senaryo önce
            if (all.Count == 0) return;
            bool sim = _simulationMode;
            _simulationMode = false; // Simulation modunda yalnız sonuncusu oynatılır; diğerleri "In Progress"te kalmasın
            foreach (var r in all.SkipLast(1)) Fire(r);
            _simulationMode = sim;
            Fire(all[^1]);
        });
        actions.Items.Add("Sil", null, (_, _) => { if (Current() is { } r) _pduRows.Remove(r); });
        actions.Items.Add("Temizle", null, (_, _) => _pduRows.Clear());
        pduGrid.ContextMenuStrip = actions;
        pduGrid.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0)
                pduGrid.CurrentCell = pduGrid[e.ColumnIndex, e.RowIndex];
        };
        Disposed += (_, _) => actions.Dispose();
        var pduPanel = new Panel { Dock = DockStyle.Fill };
        pduPanel.Controls.Add(pduGrid);
        ThemePalette.StyleGrid(_eventGrid);
        var lists = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        var listTabs = new TabStrip("PDU Listesi", "Olay Listesi");
        var menu = ThemePalette.FlatButton("İşlemler ▾", UiSize(110, 34), (sender, _) =>
        {
            if (sender is Button b) actions.Show(b, 0, b.Height);
        });
        listTabs.Controls.Add(menu);
        var close = ThemePalette.FlatButton("×", UiSize(36, 34), (_, _) => split.Panel2Collapsed = true);
        close.AccessibleName = "PDU listesini gizle (Ctrl+3)";
        listTabs.Controls.Add(close);
        listTabs.Selected += index =>
        {
            menu.Enabled = index == 0;
            lists.Controls.Clear();
            lists.Controls.Add(index == 0 ? pduPanel : _eventGrid);
        };
        split.Panel2.Controls.Add(lists);
        split.Panel2.Controls.Add(listTabs);
        listTabs.Select(0);
        SetMode(simulation: false);
        return split;
    }

    private static void DrawAutoCable(Graphics g, RectangleF r)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        using var brush = new SolidBrush(Color.FromArgb(234, 179, 8));
        g.FillPolygon(brush, [new PointF(cx + 3, cy - 16), new PointF(cx - 9, cy + 2), new PointF(cx - 1, cy + 2), new PointF(cx - 4, cy + 16), new PointF(cx + 9, cy - 3), new PointF(cx + 1, cy - 3)]);
    }

    private static void DrawCableIcon(Graphics g, RectangleF r, CableType cable)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float x1 = r.X + r.Width * 0.25f, y1 = r.Bottom - 6, x2 = r.Right - r.Width * 0.25f, y2 = r.Y + 6;
        using var pen = cable switch
        {
            CableType.CopperCrossOver => new Pen(ThemePalette.Text, 2.4f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash },
            CableType.SerialDCE => new Pen(ThemePalette.LinkDown, 2.6f),
            CableType.Fiber => new Pen(Color.DarkOrange, 2.6f),
            CableType.Console => new Pen(Color.FromArgb(14, 165, 233), 2.4f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot },
            _ => new Pen(ThemePalette.Text, 2.4f),
        };
        if (cable == CableType.SerialDCE)
        {
            float mx = (x1 + x2) / 2, my = (y1 + y2) / 2;
            g.DrawLines(pen, [new PointF(x1, y1), new PointF(mx + 4, my + 2), new PointF(mx - 4, my - 2), new PointF(x2, y2)]);
        }
        else g.DrawLine(pen, x1, y1, x2, y2);
    }

    /// <summary>Realtime: PDU anında sonuçlanır, animasyon yok. Simulation: sağ panelde adım adım oynatılır.</summary>
    private void SetMode(bool simulation)
    {
        if (simulation && _physical) SwitchWorkspace(false);
        _simulationMode = simulation;
        if (!simulation) _simPanel.Stop();
        _simPanel.Visible = simulation;
        if (Visible && !_physical) _canvas.Fit();
        foreach (var (button, active) in new[] { (_realtimeButton, !simulation), (_simulationButton, simulation) })
        {
            button.BackColor = active ? ThemePalette.Header : Color.White;
            button.ForeColor = active ? Color.White : ThemePalette.Text;
            button.FlatAppearance.BorderColor = active ? ThemePalette.Header : ThemePalette.Border;
        }
        _modeLabel.Text = simulation ? "Simülasyon Modu" : "Gerçek Zamanlı Mod";
        UpdateCrumb();
        _status.Text = simulation
            ? "Simülasyon modu: Basit PDU aracıyla paket gönderin, Yakala/İleri veya Otomatik Oynat ile izleyin."
            : "Gerçek zamanlı mod: PDU'lar anında sonuçlanır.";
    }

    private void UpdateCrumb()
    {
        if (_project is null) return;
        _crumb.Text = (_simulationMode ? "●  SİMÜLASYON MODU AKTİF        " : "") + (_physical ? $"Fiziksel Çalışma Alanı   ›   {_project.ProjectName}   ›   Ana Dağıtım Odası" : $"Mantıksal Çalışma Alanı   ›   {_project.ProjectName}");
        _crumb.ForeColor = _simulationMode ? ThemePalette.Success : ThemePalette.Muted;
    }

    private void UpdateCounts()
    {
        if (_project is null) return;
        var percent = $"%{Math.Round((_physical ? _rack.Zoom : _canvas.Zoom) * 100)}";
        if (_zoomReset.Text != percent) _zoomReset.Text = percent;
        string devices = $"Cihaz: {_project.Devices.Count}", links = $"Bağlantı: {_project.Links.Count}", zoom = $"Yakınlaştırma: {percent}";
        if (_devicesLabel.Text != devices) _devicesLabel.Text = devices;
        if (_linksLabel.Text != links) _linksLabel.Text = links;
        if (_zoomLabel.Text != zoom) _zoomLabel.Text = zoom;
    }

    private static DataGridView ReadOnlyGrid() => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, BackgroundColor = Color.White, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
    };

    // ---------- Proje durumu ----------
    private void OpenLocal(bool recovery)
    {
        using var picker = new LocalCopiesForm(_local, recovery, recovery ? null : _project.ProjectId);
        if (picker.ShowDialog(this) == DialogResult.OK && picker.SelectedProject != null && ConfirmDiscard())
            LoadProject(picker.SelectedProject, null, copy: picker.Selection);
    }

    private void Checkpoint(LocalCopy? restored = null)
    {
        if (!_dirty || _recovery == null) return;
        try
        {
            if (!_recovery.Checkpoint(_project, _path)) return;
            if (restored is { Recovery: true }) _local.ArchiveRecovery(restored);
            _status.Text = $"Kurtarma kopyası güncellendi • {DateTime.Now:HH:mm:ss} • Dosyaya kaydetmek için Ctrl+S";
        }
        catch (Exception ex) when (LocalProjectStore.IsStorageError(ex))
        {
            _status.Text = $"Kurtarma kopyası güncellenemedi. {ex.Message}";
        }
    }

    private void ClearCheckpoint()
    {
        try { _recovery?.Reset(); }
        catch (Exception ex) when (LocalProjectStore.IsStorageError(ex)) { _status.Text = $"Kopya temizlenemedi. {ex.Message}"; }
    }

    private void FinishSession()
    {
        _autosave.Stop();
        try { _recovery?.Complete(); }
        catch (Exception ex) when (LocalProjectStore.IsStorageError(ex)) { _status.Text = $"Kopya temizlenemedi. {ex.Message}"; }
        _recovery = null;
    }

    private void LoadProject(Project project, string? path, bool fromLibrary = false, LocalCopy? copy = null)
    {
        var document = NsimJsonSerializer.Serialize(project);
        FinishSession();
        _recovery = _local.StartSession();
        foreach (var w in _windows.Values.ToList()) w.Close();
        _checkResults?.Close();
        _simPanel.Stop();
        _project = project;
        RackState.Layout(project);
        _engine = new SimulationEngine(project);
        _path = path;
        _history.Clear();
        _pduRows.Clear();
        SetEventGrid([]);
        _canvas.Project = project;
        _elapsed.Restart();
        _clock.Text = "00:00:00";
        if (_physical) _rack.RefreshRack();
        else if (Visible) _canvas.Fit();
        UpdateCounts();
        _dirty = copy != null || (!fromLibrary && path == null && project.Devices.Count > 0 && project.TopologyType == "Custom");
        _cleanDocument = _dirty ? null : document;
        UpdateTitle();
        UpdateCrumb();
        if (path is not null) RecentFiles.Add(path);
        _status.Text = $"{project.ProjectName} yüklendi. Alt paletten cihaz/kablo seçin; cihaza çift tıklayıp yapılandırın.";
        _autosave.Start();
        if (copy != null) Checkpoint(copy);
    }

    private void MarkDirty()
    {
        _checkResults?.InvalidateReport();
        _dirty = true;
        RackState.Layout(_project);
        foreach (var (id, window) in _windows.ToArray())
            if (_project.Devices.All(d => d.DeviceId != id)) window.Close();
        if (_physical) { _rack.RefreshRack(); UpdateCounts(); }
        _engine.ResetTables(); // topoloji değişti: eski ARP/MAC kayıtları geçersiz
        UpdateTitle();
        _canvas.Invalidate();
    }

    private void AfterHistory()
    {
        MarkDirty();
        // CLI ve servis düzenlemeleri geçmişe girmediği için yalnızca komut sayısı yeterli değildir.
        if (_cleanDocument == null) return;
        try { _dirty = _cleanDocument != NsimJsonSerializer.Serialize(_project); }
        catch (InvalidDataException) { return; }
        if (!_dirty) ClearCheckpoint();
        UpdateTitle();
    }

    private void UpdateTitle() =>
        Text = $"TopoKurgu — {_project.ProjectName}{(_path is null ? "" : $" ({Path.GetFileName(_path)})")}{(_dirty ? " *" : "")}";

    private bool ConfirmDiscard()
    {
        if (!_dirty) return true;
        var answer = Lang.Alert(this, "Kaydedilmemiş değişiklikler var. Kaydedilsin mi?", "TopoKurgu",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        return answer == DialogResult.No || (answer == DialogResult.Yes && Save(saveAs: false));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!ConfirmDiscard()) e.Cancel = true;
        base.OnFormClosing(e);
    }

    private void OpenFile()
    {
        if (!ConfirmDiscard()) return;
        using var dlg = new OpenFileDialog { Filter = "TopoKurgu Projesi (*.nsim)|*.nsim" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { LoadProject(NsimJsonSerializer.Load(dlg.FileName), dlg.FileName); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Lang.Alert(this, ex.Message, "Dosya açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool Save(bool saveAs)
    {
        var path = _path;
        var sample = Path.Combine(AppContext.BaseDirectory, "IPv6-Servisler.nsim");
        bool IsSample(string? file) => file != null && string.Equals(Path.GetFullPath(file), sample, StringComparison.OrdinalIgnoreCase);
        if (saveAs || path is null || IsSample(path))
        {
            using var dlg = new SaveFileDialog { Filter = "TopoKurgu Projesi (*.nsim)|*.nsim", FileName = _project.ProjectName };
            if (dlg.ShowDialog(this) != DialogResult.OK) return false;
            path = dlg.FileName;
            if (IsSample(path))
            {
                Lang.Alert(this, "Paket örneğini korumak için farklı bir dosya adı seçin.", "Farklı Kaydet...");
                return false;
            }
        }
        try
        {
            _cleanDocument = _local.Save(_project, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Lang.Alert(this, ex.Message, "Kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        _path = path;
        _dirty = false;
        UpdateTitle();
        RecentFiles.Add(path);
        _status.Text = $"Kaydedildi: {path}";
        ClearCheckpoint();
        return true;
    }

    // ---------- Cihaz pencereleri (cihaz başına tekil, modeless) ----------
    private void OpenDeviceWindow(Device device)
    {
        if (_windows.TryGetValue(device.DeviceId, out var existing) && !existing.IsDisposed)
        {
            existing.BringToFront();
            existing.Focus();
            return;
        }
        Form form;
        if (device.IsHost)
        {
            var desktop = new PcDesktopForm(device, _project, _engine);
            desktop.Changed += MarkDirty;
            desktop.Traffic += events => ShowTraffic(device.Hostname, events);
            form = desktop;
        }
        else
        {
            var config = new DeviceConfigForm(device, _project, _engine);
            config.Changed += MarkDirty;
            config.Traffic += events => ShowTraffic(device.Hostname, events);
            form = config;
        }
        form.FormClosed += (_, _) => _windows.Remove(device.DeviceId);
        _windows[device.DeviceId] = form;
        form.Show(this);
    }

    // ---------- Simülasyon ----------
    /// <summary>PDU listesindeki senaryoyu yeniden gönderir (Packet Tracer "Fire"); satır yeni sonuçla güncellenir.</summary>
    private void Fire(PduRow row)
    {
        if (row.From is not { } a || row.To is not { } b || !_project.Devices.Contains(a) || !_project.Devices.Contains(b))
        {
            _status.Text = "Bu senaryonun cihazı artık topolojide yok.";
            return;
        }
        _pduRows.Remove(row);
        RunPdu(a, b);
    }

    /// <summary>Bilgi balonu: portlar, IP'ler, bağlı uç ve bağlantı durumu, rota özeti.</summary>
    private string DeviceSummary(Device d)
    {
        var sb = new System.Text.StringBuilder($"{d.Hostname}  ({d.ModelCode}){(d.PowerOn ? "" : "  — KAPALI")}\n");
        foreach (var i in d.Interfaces)
        {
            var link = _project.FindLink(i.InterfaceId);
            if (link is null && i.IpAddress is null) continue;
            string ip = i.TryGetIpv4(out _, out var mask) ? $"{i.IpAddress}/{IpMath.GetPrefixLength(mask)}" : "—";
            string peer = "";
            if (link is not null && _project.FindInterfaceOwner(link.PeerOf(i.InterfaceId)) is var (pd, pi))
                peer = $"  ↔ {pd.Hostname} {ThemePalette.ShortPort(pi.Name)} [{ThemePalette.LinkName(CableCompatibility.EvaluateLink(_project, link))}]";
            string vlan = d.IsSwitch ? (i.PortMode == SwitchPortMode.Trunk ? "  trunk" : $"  vlan {i.AccessVlanId}") : "";
            sb.Append($"{ThemePalette.ShortPort(i.Name),-9} {(d.IsSwitch ? "" : ip)}{vlan}{peer}{(i.AdminUp ? "" : "  (shutdown)")}\n");
        }
        if (d.IsHost && SimulationEngine.HostNic(d) is { } nic)
            sb.Append($"Ağ geçidi: {nic.DefaultGateway ?? "—"}   DNS: {d.DnsServer ?? "—"}{(nic.DhcpEnabled ? "   (DHCP)" : "")}\n");
        if (d.IsRouter)
        {
            var dyn = _engine.GetDynamicRoutes(d);
            sb.Append($"Rotalar: statik {d.StaticRoutes.Count}, RIP {dyn.Count(r => r.Source == RouteSource.Rip)}, OSPF {dyn.Count(r => r.Source == RouteSource.Ospf)}\n");
        }
        return sb.ToString().TrimEnd();
    }

    private void RunPdu(Device source, Device target)
    {
        var dstNic = target.Interfaces.FirstOrDefault(i => i.TryGetIpv4(out _, out _));
        var v6 = target.Interfaces.FirstOrDefault(i => i.Ipv6Address != null);
        string? address;
        PingResult result;
        if (v6 != null && (dstNic == null || !source.Interfaces.Any(i => i.TryGetIpv4(out _, out _))))
        {
            address = v6.Ipv6Address;
            var reply = _engine.Ping6(source, address!);
            result = new(reply.Success, reply.Message, null, null, reply.Events);
        }
        else if (dstNic != null && dstNic.TryGetIpv4(out var dstIp, out _))
        {
            address = dstNic.IpAddress;
            result = _engine.Ping(source, dstIp);
        }
        else { _status.Text = $"{target.Hostname} üzerinde IP adresi yok."; return; }
        var final = new PduRow(result.Success ? "Başarılı" : "Başarısız", source.Hostname, $"{target.Hostname} ({address})", result.Message, source, target);
        SetEventGrid(result.Events);
        if (!_simulationMode)
        {
            _pduRows.Insert(0, final);
            _status.Text = $"{source.Hostname} → {target.Hostname}: {result.Message}";
            return;
        }

        // Sonuç oynatma bitene kadar gizli kalır (Packet Tracer davranışı).
        var pending = final with { Durum = "Sürüyor", Sonuç = "" };
        _pduRows.Insert(0, pending);
        _simPanel.Load(result.Events, () =>
        {
            int index = _pduRows.ToList().FindIndex(r => ReferenceEquals(r, pending));
            if (index >= 0) _pduRows[index] = final;
        });
        _status.Text = $"{source.Hostname} → {target.Hostname}: Yakala/İleri veya Otomatik Oynat ile izleyin.";
    }

    /// <summary>Command Prompt / Browser / DHCP / CLI trafiği: olay listesine yazılır, Simulation modunda oynatılır.</summary>
    private void ShowTraffic(string source, IReadOnlyList<SimulationEvent> events)
    {
        SetEventGrid(events);
        if (!_simulationMode) return;
        _simPanel.Load(events, () => { });
        _status.Text = $"{source}: {events.Count} olay yakalandı — Yakala/İleri veya Otomatik Oynat ile izleyin.";
    }

    private void SetEventGrid(IReadOnlyList<SimulationEvent> events)
    {
        _lastEvents = events;
        _eventGrid.DataSource = events.Select(e => new { Zaman = e.Time, ÖncekiCihaz = e.FromDevice, Cihaz = e.AtDevice, Tür = e.Protocol, Bilgi = e.Info }).ToList();
    }

    private void Inspect(IReadOnlyList<SimulationEvent> events, int index)
    {
        if (index < 0 || index >= events.Count) return;
        new PduInspectorForm(_project, events, index).Show(this);
    }

    /// <summary>Tekil, modeless pencere; açıksa testleri yeniden çalıştırır.</summary>
    private void OpenCheckResults()
    {
        if (_checkResults is { IsDisposed: false })
        {
            _checkResults.RunSuite();
            _checkResults.BringToFront();
            return;
        }
        _checkResults = new CheckResultsForm(_project);
        _checkResults.ReportArchived += () => { _dirty = true; UpdateTitle(); };
        _checkResults.JumpToDevice += hostname =>
        {
            if (_project.FindDevice(hostname) is { } device) OpenDeviceWindow(device);
            else _status.Text = $"'{hostname}' cihazı bulunamadı.";
        };
        _checkResults.FormClosed += (_, _) => _checkResults = null;
        _checkResults.Show(this);
    }

    private void OpenPlanner()
    {
        using var planner = new IpVlanPlannerForm(_project);
        if (planner.ShowDialog(this) != DialogResult.OK) return;
        // Açık pencereler eski değerleri gösterir; IP'si değişen cihazların pencereleri kapatılır.
        foreach (var a in planner.Applied)
            if (_windows.TryGetValue(a.Device.DeviceId, out var w)) w.Close();
        MarkDirty();
        _status.Text = $"{planner.Applied.Count} IP ataması topolojiye uygulandı.";
    }

    private void ValidateTopology()
    {
        var issues = TopologyValidator.Validate(_project);
        var text = issues.Count == 0
            ? "Sorun bulunamadı."
            : string.Join(Environment.NewLine, issues.Select(i => $"[{i.Severity}] {i.Hostname}: {i.Message}"));
        Lang.Alert(this, text, $"Topoloji Doğrulama ({issues.Count} sorun)", MessageBoxButtons.OK,
            issues.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }
}
