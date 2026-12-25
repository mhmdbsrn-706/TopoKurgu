using System.Drawing.Printing;
using NetSim.Core.Assessment;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.UI.Theme;
using NetSim.Data.Serialization;

namespace NetSim.UI.Forms;

/// <summary>
/// Alt Alan 7: Verification &amp; Check Results. Tamamlanma yüzdesi, puan, Run Full Test Suite, Export PDF/CSV,
/// solda Assessment Checklist, sağ üstte ping matrisi, sağ altta tanılama + Jump to Device.
/// </summary>
public sealed class CheckResultsForm : StudioForm
{
    private const string PdfPrinter = "Microsoft Print to PDF";

    private readonly Project _project;
    private readonly Label _percent = new() { AutoSize = true, Font = UiFont("Segoe UI", 24f, FontStyle.Bold), ForeColor = ThemePalette.Text, Margin = Space(0) };
    private readonly Label _score = new() { AutoSize = true, Font = UiFont("Segoe UI", 13f, FontStyle.Bold), ForeColor = ThemePalette.Text, Margin = Space(0, 0, 0, 2) };
    private readonly Label _scoreDetail = new() { AutoSize = true, ForeColor = ThemePalette.Muted };
    private readonly Label _checklistTitle = new() { AutoSize = true, Font = UiFont("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.Text };
    private readonly Label _diagTitle = new() { AutoSize = true, Font = UiFont("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.Text };
    private readonly Label _matrixSub = new() { AutoSize = true, ForeColor = ThemePalette.Muted };
    private readonly RingProgress _ring = new() { Size = UiSize(64, 64), Margin = Space(0, 4, 12, 0) };
    private readonly ProgressBar _bar = new() { Width = Px(200), Height = 8, Margin = Space(2, 6, 0, 0), Style = ProgressBarStyle.Continuous };
    private readonly ToolStripStatusLabel _statusText = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TreeView _tree = new()
    {
        Dock = DockStyle.Fill, HideSelection = false, BorderStyle = BorderStyle.None, Font = UiFont("Segoe UI", 10f), ShowNodeToolTips = true,
        DrawMode = TreeViewDrawMode.OwnerDrawText, ItemHeight = Px(32), ShowLines = true, Indent = Px(18),
    };
    private readonly TextBox _detail = new() { Dock = DockStyle.Bottom, Height = Px(70), Multiline = true, ReadOnly = true, BackColor = Color.FromArgb(248, 250, 252), BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical };
    private readonly DataGridView _matrix = Grid();
    private readonly ComboBox _family = new() { AccessibleName = "Ping protokolü", Width = Px(110), Dock = DockStyle.Right, DropDownStyle = ComboBoxStyle.DropDownList };
    private ReachabilityMatrix? _currentMatrix;
    private readonly DataGridView _diagnostics = Grid();
    private AssessmentReport? _report;
    private CancellationTokenSource? _running;
    private readonly Button _pdf, _csv;
    private readonly ToolStripStatusLabel _archive = new() { Text = "Geçmişe ekle", IsLink = true, Enabled = false };
    public event Action? ReportArchived;
    public bool HasReport => _report != null;

    /// <summary>Hostname: ilgili cihazın yapılandırma penceresi açılsın.</summary>
    public event Action<string>? JumpToDevice;

    public CheckResultsForm(Project project)
    {
        _project = project;
        Text = "Doğrulama ve Sonuç Kontrolü";
        Size = UiSize(1360, 860);
        MinimumSize = UiSize(1100, 680);
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 9.5f);
        BackColor = ThemePalette.Canvas;

        // Başlık kartı: lab adı | halka + yüzde | toplam puan | eylemler
        var header = new Card { Dock = DockStyle.Fill, Padding = Space(20, 14, 16, 12) };
        var headerRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.White };
        var titleBlock = Stack(new Label { Text = project.ProjectName, AutoSize = true, MaximumSize = UiSize(260, 0), Font = UiFont("Segoe UI", 14f, FontStyle.Bold), ForeColor = ThemePalette.Text },
            ThemePalette.Subtle("Değerlendirme ve Notlandırma Raporu"));
        var percentBlock = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Margin = Space(0, 4, 0, 0) };
        var percentLine = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.White, Margin = Padding.Empty };
        percentLine.Controls.Add(_percent);
        percentLine.Controls.Add(new Label { Text = "Tamamlanma", AutoSize = true, ForeColor = ThemePalette.Muted, Margin = Space(4, 16, 0, 0) });
        percentBlock.Controls.AddRange([percentLine, _bar]);
        var scoreBlock = Stack(_score, _scoreDetail);
        scoreBlock.Margin = Space(0, 8, 0, 0);
        headerRow.Controls.AddRange([titleBlock, Divider(), _ring, percentBlock, Divider(), scoreBlock]);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.White, Padding = Space(0, 14, 0, 0) };
        actions.Controls.AddRange(
        [
            ThemePalette.PrimaryButton("⟳  Tüm Testleri Çalıştır", UiSize(200, 38), (_, _) => RunSuite(), ThemePalette.Header),
            _pdf = ThemePalette.FlatButton("⤓  PDF", UiSize(92, 38), (_, _) => ExportPdf()),
            _csv = ThemePalette.FlatButton("⤓  CSV", UiSize(92, 38), (_, _) => ExportCsv()),
        ]);
        header.Controls.Add(headerRow);
        header.Controls.Add(actions);
        var headerHost = new Panel { Dock = DockStyle.Top, Height = Px(118), Padding = Space(16, 14, 16, 6) };
        headerHost.Controls.Add(header);

        // Sol: kontrol listesi
        var left = Section(_checklistTitle, "Otomatik notlandırma kuralları", _tree, _detail);
        _tree.DrawNode += DrawRuleNode;
        _tree.AfterSelect += (_, e) => ShowDetail(e.Node?.Tag as RuleResult);
        _tree.NodeMouseDoubleClick += (_, e) => { if (e.Node?.Tag is RuleResult r) JumpToDevice?.Invoke(r.Rule.TargetHostname); };

        // Sağ üst: ping matrisi
        _matrix.RowHeadersVisible = true;
        _matrix.RowHeadersWidth = Px(150);
        _matrix.RowTemplate.Height = Px(40);
        _matrix.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _matrix.ShowCellToolTips = true;
        _matrix.CellPainting += PaintMatrixCell;
        var legend = new Label { Text = "●  GEÇTİ: yankı yanıtı alındı        ●  KALDI: istek zaman aşımı / yol yok", Dock = DockStyle.Bottom, Height = Px(28), ForeColor = ThemePalette.Muted, TextAlign = ContentAlignment.MiddleLeft };
        var matrixTitle = new Label { Text = "OTOMATİK BAĞLANTI MATRİSİ (PING / ICMP)", AutoSize = true, Font = UiFont("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.Text };
        var footer = new Panel { Dock = DockStyle.Bottom, Height = Px(33), BackColor = Color.White };
        legend.Dock = DockStyle.Fill;
        legend.Text = "GEÇTİ   Yanıt alındı         KALDI   Yanıt yok veya yol kapalı";
        footer.Controls.AddRange([legend, _family]);
        _family.SelectedIndexChanged += (_, _) =>
        {
            if (_report != null && _family.SelectedIndex >= 0) DisplayMatrix(_report.Matrices[_family.SelectedIndex]);
        };
        var matrixPanel = Section(matrixTitle, null, _matrix, footer, _matrixSub);

        // Sağ alt: tanılama
        _diagnostics.CellPainting += PaintSeverity;
        _diagnostics.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex is 2 or 3 or 4 && e.Value is string s) e.Value = Lang.T(s);
        };
        _diagnostics.CellContentClick += (_, e) => { if (e.RowIndex >= 0 && _diagnostics.Columns[e.ColumnIndex].Name == "Action") Jump(e.RowIndex); };
        _diagnostics.CellDoubleClick += (_, e) => Jump(e.RowIndex);
        var diagPanel = Section(_diagTitle, null, _diagnostics);

        var right = new SplitContainer { Size = UiSize(900, 640), Orientation = Orientation.Horizontal, SplitterDistance = Px(300), Dock = DockStyle.Fill, BackColor = ThemePalette.Canvas, SplitterWidth = 10 };
        right.Panel1.Controls.Add(matrixPanel);
        right.Panel2.Controls.Add(diagPanel);
        var main = new SplitContainer { Size = UiSize(1320, 640), FixedPanel = FixedPanel.Panel1, SplitterDistance = Px(440), Dock = DockStyle.Fill, BackColor = ThemePalette.Canvas, SplitterWidth = 12 };
        main.Panel1.Controls.Add(left);
        main.Panel2.Controls.Add(right);
        var body = new Panel { Dock = DockStyle.Fill, Padding = Space(16, 6, 16, 12) };
        body.Controls.Add(main);

        Controls.Add(body);
        Controls.Add(headerHost);
        _archive.Click += (_, _) =>
        {
            if (_report == null || !_archive.Enabled) return;
            Assignments.Archive(_project, _report);
            _archive.Enabled = false;
            _statusText.Text = "Rapor geçmişe eklendi. Kalıcı olması için projeyi kaydedin.";
            ReportArchived?.Invoke();
        };
        var history = new ToolStripStatusLabel { Text = "Geçmiş raporlar", IsLink = true };
        history.Click += (_, _) => { using var dialog = new ReportHistoryForm(_project); dialog.ShowDialog(this); };
        Controls.Add(ThemePalette.StatusBar(_statusText, _archive, history));
        Shown += (_, _) => RunSuite();
        Disposed += (_, _) => _running?.Cancel();
    }

    private static FlowLayoutPanel Stack(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Margin = Space(0, 4, 0, 0) };
        panel.Controls.AddRange(controls);
        return panel;
    }

    private static Label Divider() => new() { AutoSize = false, Size = UiSize(1, 60), BackColor = ThemePalette.Border, Margin = Space(16, 6, 16, 0) };

    /// <summary>Başlıklı kart: üstte başlık (+ alt başlık), altında içerik; ekler alta yerleşir.</summary>
    private static Card Section(Label title, string? subtitle, Control content, params Control[] extras)
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = Space(16, 12, 16, 12) };
        var head = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Padding = Space(0, 0, 0, 8) };
        head.Controls.Add(title);
        if (subtitle is not null) head.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = ThemePalette.Muted });
        foreach (var extra in extras.Where(x => x is Label { AutoSize: true })) head.Controls.Add(extra);
        card.Controls.Add(content);
        foreach (var extra in extras.Where(x => x is not Label { AutoSize: true })) card.Controls.Add(extra);
        card.Controls.Add(head);
        return card;
    }

    private static DataGridView Grid() => ThemePalette.StyleGrid(new DataGridView
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
    });

    /// <summary>Kural: yeşil ✓ / kırmızı ✗ daire + metin; kategori: kalın + sağda PASS veya yüzde rozeti.</summary>
    private void DrawRuleNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node is null || e.Bounds.IsEmpty) return;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var row = new Rectangle(e.Bounds.X, e.Bounds.Y, _tree.ClientSize.Width - e.Bounds.X, e.Bounds.Height);
        bool selected = (e.State & TreeNodeStates.Selected) != 0;
        using (var back = new SolidBrush(selected ? StudioLook.Selected : StudioLook.Surface)) g.FillRectangle(back, row);
        bool passed;
        string text;
        using var groupFont = new Font(_tree.Font, FontStyle.Bold);
        Font font;
        string? chip = null;
        if (e.Node.Tag is RuleResult r)
        {
            passed = r.Passed;
            text = $"{Lang.T(r.Rule.Description)}  [{r.Rule.Points}]";
            font = _tree.Font;
        }
        else
        {
            var (got, max) = ((int, int))e.Node.Tag!;
            passed = got == max;
            var suffix = e.Node.Text.LastIndexOf("  (", StringComparison.Ordinal);
            text = suffix < 0 ? Lang.T(e.Node.Text) : Lang.T(e.Node.Text[..suffix]) + e.Node.Text[suffix..];
            font = groupFont;
            chip = passed ? "✓ GEÇTİ" : $"⚠ %{(max == 0 ? 0 : got * 100L / max)}";
        }
        var color = passed ? ThemePalette.LinkUp : ThemePalette.LinkDown;
        var circle = new Rectangle(row.X + 2, row.Y + (row.Height - 16) / 2, 16, 16);
        using (var b = new SolidBrush(color)) g.FillEllipse(b, circle);
        using var iconFont = UiFont("Segoe UI", 7.5f, FontStyle.Bold);
        TextRenderer.DrawText(g, passed ? "✓" : "✕", iconFont, circle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        int chipWidth = 0;
        if (chip is not null)
        {
            var size = TextRenderer.MeasureText(chip, font);
            chipWidth = size.Width + 14;
            var pill = new Rectangle(row.Right - chipWidth - 6, row.Y + (row.Height - size.Height - 6) / 2, chipWidth, size.Height + 6);
            Ui.FillPill(g, pill, passed ? ThemePalette.SuccessSoft : ThemePalette.WarnSoft);
            TextRenderer.DrawText(g, Lang.T(chip), font, pill, passed ? ThemePalette.Success : ThemePalette.Warn, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        var textRect = new Rectangle(circle.Right + 6, row.Y, row.Width - circle.Width - chipWidth - 20, row.Height);
        TextRenderer.DrawText(g, text, font, textRect, StudioLook.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    /// <summary>Matris hücresi: PASS yeşil / FAIL kırmızı rozet; satır başlığı ad + IP.</summary>
    private void PaintMatrixCell(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.Graphics is null) return;
        if (e.ColumnIndex < 0)
        {
            e.PaintBackground(e.CellBounds, false);
            var host = _matrix.Rows[e.RowIndex].HeaderCell.Value as string ?? "";
            var ip = _project.FindDevice(host)?.Interfaces.Select(i => _currentMatrix?.Ipv6 == true ? i.Ipv6Address : i.IpAddress)
                .FirstOrDefault(address => !string.IsNullOrEmpty(address)) ?? "";
            var r = e.CellBounds;
            using var hostFont = new Font(_matrix.Font, FontStyle.Bold);
            using var addressFont = UiFont(_matrix.Font.Name, 8.5f);
            TextRenderer.DrawText(e.Graphics, host, hostFont, new Rectangle(r.X + 10, r.Y + 3, r.Width - 12, r.Height / 2), StudioLook.Ink, TextFormatFlags.Bottom | TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, $"({ip})", addressFont, new Rectangle(r.X + 10, r.Y + r.Height / 2, r.Width - 12, r.Height / 2 - 2), StudioLook.Hint, TextFormatFlags.Top | TextFormatFlags.Left);
            e.Handled = true;
            return;
        }
        var value = e.Value as string ?? "";
        bool fail = value == "KALDI";
        using (var back = new SolidBrush(fail ? (StudioLook.Dark ? Color.FromArgb(55, 35, 48) : Color.FromArgb(254, 242, 242)) : StudioLook.Surface)) e.Graphics.FillRectangle(back, e.CellBounds);
        e.Paint(e.CellBounds, DataGridViewPaintParts.Border);
        if (value is "GEÇTİ" or "KALDI")
        {
            using var bold = UiFont(_matrix.Font.Name, 8.5f, FontStyle.Bold);
            value = Lang.T(value);
            var size = TextRenderer.MeasureText(value, bold);
            var pill = new Rectangle(e.CellBounds.X + (e.CellBounds.Width - size.Width - 14) / 2, e.CellBounds.Y + (e.CellBounds.Height - size.Height - 6) / 2, size.Width + 14, size.Height + 6);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Ui.FillPill(e.Graphics, pill, fail ? ThemePalette.DangerSoft : ThemePalette.SuccessSoft);
            TextRenderer.DrawText(e.Graphics, value, bold, pill, fail ? ThemePalette.LinkDown : ThemePalette.Success, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        else TextRenderer.DrawText(e.Graphics, value, _matrix.Font, e.CellBounds, StudioLook.Hint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        e.Handled = true;
    }

    private static string SeverityText(Severity s) => s switch
    {
        Severity.Critical => "KRİTİK", Severity.High => "YÜKSEK", Severity.Medium => "ORTA", _ => "BİLGİ",
    };

    /// <summary>Önem sütunu renkli rozet; İşlem sütunu mavi "Cihaza Git →" butonu.</summary>
    private void PaintSeverity(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null) return;
        var name = _diagnostics.Columns[e.ColumnIndex].Name;
        if (name is not ("Severity" or "Action")) return;
        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var text = e.FormattedValue as string ?? "";
        if (text.Length == 0) { e.Handled = true; return; }
        var (fore, back) = name == "Action" ? (Color.White, ThemePalette.Accent) : text switch
        {
            "KRİTİK" or "YÜKSEK" => (ThemePalette.LinkDown, ThemePalette.DangerSoft),
            "ORTA" => (ThemePalette.Warn, ThemePalette.WarnSoft),
            _ => (ThemePalette.Success, ThemePalette.SuccessSoft),
        };
        using var bold = UiFont(_diagnostics.Font.Name, 8.5f, FontStyle.Bold);
        text = Lang.T(text);
        var size = TextRenderer.MeasureText(text, bold);
        var pill = new Rectangle(e.CellBounds.X + 8, e.CellBounds.Y + (e.CellBounds.Height - size.Height - 8) / 2, size.Width + 16, size.Height + 8);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var path = Ui.Rounded(pill, name == "Action" ? 5 : pill.Height / 2f))
        using (var brush = new SolidBrush(back)) e.Graphics.FillPath(brush, path);
        TextRenderer.DrawText(e.Graphics, text, bold, pill, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        e.Handled = true;
    }

    public void InvalidateReport()
    {
        _running?.Cancel();
        _report = null;
        _currentMatrix = null;
        _family.Items.Clear();
        _family.Enabled = false;
        _archive.Enabled = _pdf.Enabled = _csv.Enabled = false;
        _tree.Nodes.Clear();
        _matrix.Columns.Clear();
        _diagnostics.Columns.Clear();
        _percent.Text = "—";
        _score.Text = "Sonuç bekleniyor";
        _ring.Value = _bar.Value = 0;
        _detail.Text = _scoreDetail.Text = _matrixSub.Text = "";
        _checklistTitle.Text = "DEĞERLENDİRME LİSTESİ";
        _diagTitle.Text = "TANILAMA";
        _statusText.Text = "Proje değişti. Güncel sonuçlar için F8 ile tekrar çalıştırın.";
    }

    public async void RunSuite()
    {
        InvalidateReport();
        using var run = new CancellationTokenSource();
        _running = run;
        var token = run.Token;
        _statusText.Text = "Kurallar ve uçtan uca erişim sınanıyor…";
        try
        {
            var snapshot = NsimJsonSerializer.Serialize(_project);
            var report = await Task.Run(() => AssessmentEngine.Run(NsimJsonSerializer.Deserialize(snapshot), token), token);
            if (IsDisposed || token.IsCancellationRequested) return;
            DisplayReport(report);
            _report = report;
            _family.Items.AddRange(report.Matrices.Select(m => m.Protocol).ToArray());
            _family.Enabled = report.Matrices.Count > 1;
            _family.SelectedIndex = 0;
            _archive.Enabled = _pdf.Enabled = _csv.Enabled = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !token.IsCancellationRequested)
                _statusText.Text = $"Değerlendirme tamamlanamadı. {ex.Message}";
        }
        finally
        {
            if (_running == run) _running = null;
        }
    }

    private void DisplayReport(AssessmentReport r)
    {

        bool hasRules = r.MaxScore > 0;
        int passedCount = r.Results.Count(x => x.Passed);
        _percent.Text = hasRules ? $"%{r.Percent}" : "—";
        _ring.Value = r.Percent;
        _ring.RingColor = r.Percent == 100 ? ThemePalette.LinkUp : r.Percent >= 50 ? ThemePalette.LinkWarn : ThemePalette.LinkDown;
        _score.Text = hasRules ? $"Puan: {r.Score} / {r.MaxScore}" : "Serbest çalışma";
        _scoreDetail.Text = hasRules ? $"{passedCount}/{r.Results.Count} kural geçti • {r.Diagnostics.Count} sorun" : "Puanlama kuralı yok.";
        _bar.Value = r.Percent;
        _checklistTitle.Text = hasRules ? $"DEĞERLENDİRME LİSTESİ ({passedCount} / {r.Results.Count} GEÇTİ)" : "DEĞERLENDİRME LİSTESİ";
        _diagTitle.Text = $"TANILAMA VE ÖNERİLEN DÜZELTMELER ({r.Diagnostics.Count} SORUN)";

        var summary = hasRules ? $"{r.Score} / {r.MaxScore} puan (%{r.Percent})" : $"{r.Diagnostics.Count} sorun";
        _statusText.Text = $"Değerlendirme tamamlandı  •  {summary}  •  Son tam test {r.ExecutedAt:HH:mm:ss}  •  Yerel test motoru";

        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        foreach (var group in r.Results.GroupBy(x => x.Rule.Category))
        {
            int got = group.Where(x => x.Passed).Sum(x => x.Rule.Points), max = group.Sum(x => x.Rule.Points);
            var node = _tree.Nodes.Add($"{group.Key}  ({got}/{max})");
            node.Tag = (got, max);
            foreach (var x in group)
                node.Nodes.Add(new TreeNode(x.Rule.Description) { Tag = x, ToolTipText = Lang.T(x.Detail) });
        }
        _tree.EndUpdate();
        _tree.ExpandAll();
        ShowDetail(null);
        if (!hasRules) _detail.Text = "Puanlı bir alıştırma için Dosya menüsünden Başlangıç Merkezi’ni açın ve bir laboratuvar seçin.";

        _diagnostics.Columns.Clear();
        _diagnostics.Rows.Clear();
        foreach (var (name, header, weight) in new[] { ("Severity", "Önem", 82), ("Device", "Cihaz", 62), ("Category", "Kategori", 94), ("Issue", "Sorun", 190), ("Hint", "Kök Neden ve Öneri", 185), ("Action", "İşlem", 115) })
            _diagnostics.Columns[_diagnostics.Columns.Add(name, header)].FillWeight = weight;
        _diagnostics.Columns["Severity"]!.MinimumWidth = Px(95);
        _diagnostics.Columns["Device"]!.MinimumWidth = Px(77);
        _diagnostics.Columns["Action"]!.MinimumWidth = Px(140);
        _diagnostics.Columns["Category"]!.MinimumWidth = Px(94);
        _diagnostics.Columns["Issue"]!.DefaultCellStyle.WrapMode = _diagnostics.Columns["Hint"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _diagnostics.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        foreach (var d in r.Diagnostics)
            _diagnostics.Rows[_diagnostics.Rows.Add(SeverityText(d.Severity), d.Hostname, d.Category, d.Message, d.Hint, "Cihaza Git →")].Tag = d;
        if (r.Diagnostics.Count == 0) _diagnostics.Rows.Add("BİLGİ", "-", "-", "Sorun bulunamadı.", "", "");
        _matrix.ClearSelection();
        _diagnostics.ClearSelection();
    }

    private void DisplayMatrix(ReachabilityMatrix matrix)
    {
        _currentMatrix = matrix;
        _matrixSub.Text = matrix.Hosts.Count == 0 ? "Henüz IP adresi olan bir uç cihaz yok."
            : $"{matrix.Protocol}   •   {matrix.Hosts.Count} uç cihaz   •   {matrix.Cells.Count(c => c.Success)} / {matrix.Cells.Count} başarılı";
        _matrix.Columns.Clear();
        _matrix.RowHeadersWidth = Px(matrix.Ipv6 ? 212 : 150);
        foreach (var host in matrix.Hosts)
        {
            int width = Math.Clamp(TextRenderer.MeasureText(host, _matrix.ColumnHeadersDefaultCellStyle.Font).Width + Px(28), Px(98), Px(280));
            _matrix.Columns.Add(new DataGridViewTextBoxColumn { Name = host, HeaderText = host, MinimumWidth = width, SortMode = DataGridViewColumnSortMode.NotSortable });
        }
        foreach (var src in matrix.Hosts)
        {
            var row = _matrix.Rows[_matrix.Rows.Add()];
            row.HeaderCell.Value = src;
            for (int c = 0; c < matrix.Hosts.Count; c++)
            {
                var result = matrix.Cell(src, matrix.Hosts[c]);
                row.Cells[c].Value = result is null ? "—" : result.Success ? "GEÇTİ" : "KALDI";
                row.Cells[c].ToolTipText = Lang.T(result?.Message ?? "");
            }
        }
        _matrix.ClearSelection();
    }

    internal override void LanguageChanged()
    {
        if (_report is null) return;
        foreach (TreeNode group in _tree.Nodes)
            foreach (TreeNode node in group.Nodes)
                if (node.Tag is RuleResult rule) node.ToolTipText = Lang.T(rule.Detail);
        if (_report.MaxScore > 0) ShowDetail(_tree.SelectedNode?.Tag as RuleResult);
        if (_currentMatrix is { } matrix)
            foreach (DataGridViewRow row in _matrix.Rows)
                foreach (DataGridViewCell cell in row.Cells)
                    cell.ToolTipText = Lang.T(matrix.Cell(matrix.Hosts[row.Index], matrix.Hosts[cell.ColumnIndex])?.Message ?? "");
    }

    private void ShowDetail(RuleResult? x) =>
        _detail.Text = x is null
            ? Lang.T("Bir kurala tıklayın; çift tıklayınca hedef cihaz açılır.")
            : $"{Lang.T(x.Passed ? "GEÇTİ" : "KALDI")} — {Lang.T(x.Detail)}{(x.Passed ? "" : $"{Environment.NewLine}{Lang.T("Öneri")}: {Lang.T(x.Rule.RemediationHint)}")}";

    private void Jump(int row)
    {
        if (row >= 0 && _diagnostics.Rows[row].Tag is Diagnostic { Hostname: not "-" } d) JumpToDevice?.Invoke(d.Hostname);
    }

    private string? AskPath(string filter, string extension)
    {
        using var dlg = new SaveFileDialog { Filter = filter, FileName = $"{_project.ProjectName} - {Lang.T("Sonuç Kontrolü")}{extension}" };
        return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
    }

    private void ExportCsv()
    {
        if (_report is null || AskPath("CSV (*.csv)|*.csv", ".csv") is not { } path) return;
        try { File.WriteAllText(path, AssessmentEngine.ToCsv(_report, Lang.T), new System.Text.UTF8Encoding(true)); } // BOM: Excel Türkçe karakterleri doğru açar
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Lang.Alert(this, ex.Message, "Kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void ExportPdf()
    {
        if (_report is null) return;
        if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter))
        {
            Lang.Alert(this, $"'{PdfPrinter}' yazıcısı bulunamadı. Windows Özellikleri'nden etkinleştirin ya da CSV kullanın.", "PDF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (AskPath("PDF (*.pdf)|*.pdf", ".pdf") is not { } path) return;
        try { PrintPdf(_report, path); }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception or IOException)
        {
            Lang.Alert(this, ex.Message, "PDF oluşturulamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>Raporu Windows'un yerleşik PDF yazıcısıyla dosyaya basar (ek kütüphane yok, Unicode metin).</summary>
    public static void PrintPdf(AssessmentReport r, string path)
    {
        // Print in points independently of the screen DPI.
        using var title = new Font("Segoe UI", 16f, FontStyle.Bold);
        using var section = new Font("Segoe UI", 12f, FontStyle.Bold);
        using var body = new Font("Segoe UI", 9.5f);
        using var mono = new Font("Cascadia Mono", 8.5f);
        var lines = new List<(string Text, Font Font, Color Color)>
        {
            (Lang.T("TopoKurgu — Doğrulama ve Sonuç Kontrolü"), title, Color.Black),
            ($"{r.ProjectName}   •   {r.ExecutedAt:dd.MM.yyyy HH:mm}", body, Color.DimGray),
            (r.MaxScore > 0 ? $"{Lang.T("Puan")}: {r.Score} / {r.MaxScore}  ({Lang.T($"%{r.Percent}")})" : Lang.T("Değerlendirme kuralı yok."), section, Color.Black),
            ("", body, Color.Black),
            (Lang.T("Değerlendirme Listesi"), section, Color.Black),
        };
        foreach (var x in r.Results)
        {
            lines.Add(($"{Lang.T(x.Passed ? "✔ GEÇTİ" : "✘ KALDI")}  [{Lang.T(x.Rule.Category)}] {Lang.T(x.Rule.Description)} ({(x.Passed ? x.Rule.Points : 0)}/{x.Rule.Points})", body, x.Passed ? Color.ForestGreen : Color.Firebrick));
            lines.Add(($"      {Lang.T(x.Detail)}{(x.Passed ? "" : $"  {Lang.T("Öneri")}: {Lang.T(x.Rule.RemediationHint)}")}", body, Color.DimGray));
        }
        lines.Add(("", body, Color.Black));
        foreach (var matrix in r.Matrices)
        {
            lines.Add(($"{matrix.Protocol} {Lang.T("Ping Matrisi (satır=kaynak)")}", section, Color.Black));
            int w = Math.Max(6, matrix.Hosts.Select(h => h.Length).DefaultIfEmpty(6).Max() + 1);
            foreach (var columns in matrix.Hosts.Chunk(Math.Max(1, 88 / w - 1)))
            {
                lines.Add(("".PadRight(w) + string.Concat(columns.Select(h => h.PadRight(w))), mono, Color.Black));
                foreach (var src in matrix.Hosts)
                    lines.Add((src.PadRight(w) + string.Concat(columns.Select(dst => (src == dst ? "-" : matrix.Cell(src, dst)!.Success ? "OK" : Lang.T("KALDI")).PadRight(w))), mono, Color.Black));
            }
        }
        lines.Add(("", body, Color.Black));
        lines.Add((Lang.T("Tanılama"), section, Color.Black));
        if (r.Diagnostics.Count == 0) lines.Add((Lang.T("Sorun bulunamadı."), body, Color.ForestGreen));
        foreach (var d in r.Diagnostics)
            lines.Add(($"{Lang.T(SeverityText(d.Severity))}  {d.Hostname}  [{Lang.T(d.Category)}]  {Lang.T(d.Message)}  → {Lang.T(d.Hint)}", body, d.Severity <= Severity.High ? Color.Firebrick : Color.DarkOrange));

        using var doc = new PrintDocument { DocumentName = Lang.T("TopoKurgu Sonuç Kontrolü"), PrintController = new StandardPrintController() };
        doc.PrinterSettings.PrinterName = PdfPrinter;
        doc.PrinterSettings.PrintToFile = true;
        doc.PrinterSettings.PrintFileName = path;
        int next = 0;
        doc.PrintPage += (_, e) =>
        {
            var area = e.MarginBounds;
            float y = area.Top;
            while (next < lines.Count)
            {
                var (text, font, color) = lines[next];
                var size = e.Graphics!.MeasureString(text.Length == 0 ? " " : text, font, area.Width);
                if (y + size.Height > area.Bottom && y > area.Top) break;
                using var brush = new SolidBrush(color);
                e.Graphics.DrawString(text, font, brush, new RectangleF(area.Left, y, area.Width, size.Height));
                y += size.Height + 2;
                next++;
            }
            e.HasMorePages = next < lines.Count;
        };
        doc.Print();
    }
}
