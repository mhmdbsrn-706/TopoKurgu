using System.Drawing.Drawing2D;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.UI.Theme;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

/// <summary>Alt Alan 6: PDU Information — OSI Model (In/Out katmanları) ve cihazın karar adımları.</summary>
public sealed class PduInspectorForm : StudioForm
{
    private readonly Project _project;
    private readonly IReadOnlyList<SimulationEvent> _events;
    private readonly TableLayoutPanel _layers = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, BackColor = Color.White, Padding = Space(0, 4, 0, 8) };
    private readonly Label _summary = new() { Dock = DockStyle.Top, AutoSize = true, MaximumSize = UiSize(1100, 0), ForeColor = Muted, Padding = Space(0, 0, 0, 8) };
    private readonly Label _decisions = new() { AutoSize = true, MaximumSize = UiSize(1060, 0), ForeColor = ThemePalette.Text, Margin = Space(0, 4, 0, 0) };
    private int _layer;
    private readonly Pill _packet = new("", Color.White, Color.Teal) { Font = UiFont("Segoe UI", 10f, FontStyle.Bold), Padding = Space(10, 4, 10, 4), Margin = Space(0, 15, 0, 0) };
    private Label _title = null!;
    private int _index;
    private readonly TabStrip _tabs = new("OSI Modeli", "Gelen PDU Ayrıntıları", "Giden PDU Ayrıntıları");
    private readonly RichTextBox _details = ConsoleBox();
    private readonly Label _hex = new() { Dock = DockStyle.Fill, Font = UiFont("Consolas", 9f), ForeColor = Color.White, BackColor = Nav, Padding = Space(10, 6, 6, 4), AutoEllipsis = true };

    public PduInspectorForm(Project project, IReadOnlyList<SimulationEvent> events, int index)
    {
        _project = project;
        _events = events;
        Size = UiSize(1110, 1010);
        MinimumSize = UiSize(900, 640);
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 9.5f);
        BackColor = Color.White;
        foreach (var percent in new[] { 43f, 14f, 43f }) _layers.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, percent));

        var header = HeaderBar("", out _title, 60);
        var badge = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, BackColor = Header, WrapContents = false };
        Button EventButton(string text, int delta)
        {
            var button = FlatButton(text, UiSize(36, 34), (_, _) => Show(_index + delta));
            button.AccessibleName = delta < 0 ? "Önceki Olay" : "Sonraki Olay";
            button.Margin = Space(6, 13, 0, 0);
            return button;
        }
        badge.Controls.Add(_packet);
        badge.Controls.Add(EventButton("◀", -1));
        badge.Controls.Add(EventButton("▶", 1));
        header.Controls.Add(badge);

        var decisionsCard = new Card { Dock = DockStyle.Top, AutoSize = true, Padding = Space(16, 12, 16, 14) };
        var decisionsBody = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        decisionsBody.Controls.Add(Heading("Paket İşleme Kararları", 11.5f));
        decisionsBody.Controls.Add(_decisions);
        decisionsCard.Controls.Add(decisionsBody);

        var content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = Space(24, 14, 24, 14), BackColor = Color.White };
        content.Controls.Add(decisionsCard);
        content.Controls.Add(_layers);
        content.Controls.Add(_summary);

        var nav = new Panel { Dock = DockStyle.Bottom, Height = Px(80), Padding = Space(24, 8, 24, 8), BackColor = Color.White };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, Width = Px(380), WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Padding = Space(0, 8, 0, 0) };
        nav.Controls.Add(_hex);
        nav.Controls.Add(buttons);
        nav.Paint += (_, e) => { using var pen = new Pen(Border); e.Graphics.DrawLine(pen, 0, 0, nav.Width, 0); };
        var next = PrimaryButton("Sonraki Katman ▶", UiSize(170, 38), (_, _) => Step(1));
        var previous = OutlineButton("◀ Önceki Katman", UiSize(166, 38), (_, _) => Step(-1), ThemePalette.Text);
        buttons.Controls.Add(next);
        buttons.Controls.Add(previous);
        void Step(int direction)
        {
            if (_tabs.Index != 0) Show(_index + direction);
            else SelectLayer(_layer == 0 ? (direction > 0 ? 1 : 7) : (_layer - 1 + direction + 7) % 7 + 1);
        }

        _tabs.UseFilledSelection(true);
        _tabs.Selected += index =>
        {
            next.Text = index == 0 ? "Sonraki Katman ▶" : "Sonraki Olay ▶";
            previous.Text = index == 0 ? "◀ Önceki Katman" : "◀ Önceki Olay";
            content.Visible = index == 0;
            _details.Visible = index != 0;
            Show(_index);
        };
        _details.Font = UiFont("Consolas", 11f);
        _details.BackColor = Canvas;
        _details.ForeColor = ThemePalette.Text;
        Controls.Add(_details);
        Controls.Add(content);
        Controls.Add(_tabs);
        Controls.Add(header);
        Controls.Add(nav);
        _index = index;
        _tabs.Select(0);
    }

    private void Show(int index)
    {
        if (index < 0 || index >= _events.Count) return;
        _index = index;
        var r = OsiAnalyzer.Analyze(_project, _events, index);
        Text = $"PDU Bilgisi — Cihaz: {r.AtDevice} (olay {index + 1}/{_events.Count})";
        _title.Text = $"PDU Bilgisi — Cihaz: {r.AtDevice}";
        _summary.Text = $"{r.FromDevice} → {r.AtDevice}   |   {r.Summary}";

        var current = _events[index];
        var outgoing = OsiAnalyzer.NextTransmission(_events, index);
        var chosen = _tabs.Index == 2 ? outgoing : current;
        var id = chosen?.Frame is { } f ? "#" + f.Id.ToString("N")[..6].ToUpperInvariant() : "";
        _packet.Text = $"Paket {chosen?.Protocol.ToString().ToUpperInvariant()} {id}   •   Olay {index + 1}/{_events.Count}";
        _hex.Text = HeaderHex(chosen);
        if (_tabs.Index != 0)
        {
            var layers = _tabs.Index == 1 ? r.InLayers : r.OutLayers;
            _details.Text = chosen == null || layers == null ? "\n   Bu cihazdan iletilen bir PDU yok." :
                $"\n   {chosen.FromDevice}  →  {chosen.AtDevice}   |   {chosen.Time:0.000} ms   |   {chosen.Protocol}\n\n   {chosen.Info}\n\n" +
                string.Join("\n\n", layers.Where(l => l.Detail.Length > 0).Select(l => $"   {Lang.T(l.Name)}\n      {Lang.T(l.Detail)}")) +
                $"\n\n   {Lang.T("Çerçeve kimliği")}\n      {chosen.Frame?.Id}";
            return;
        }
        _layers.SuspendLayout();
        while (_layers.Controls.Count > 0) _layers.Controls[0].Dispose();
        _layers.RowStyles.Clear();
        _layers.Controls.Add(ColumnTitle("↓  Giriş Katmanları (In)"), 0, 0);
        _layers.Controls.Add(ColumnTitle(r.OutLayers is null ? "" : "↑  Çıkış Katmanları (Out)"), 2, 0);
        for (int i = 0; i < 7; i++)
        {
            var incoming = new LayerCard(r.InLayers[i]);
            _layers.Controls.Add(incoming, 0, i + 1);
            if (r.OutLayers is { } outs) _layers.Controls.Add(new LayerCard(outs[i]), 2, i + 1);
            else _layers.SetColumnSpan(incoming, 3);
        }
        if (r.OutLayers is not null)
        {
            var decision = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            decision.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int w = decision.Width;
                int[] heights = _layers.GetRowHeights();
                int y = heights[5] / 2;
                var box = new Rectangle(w / 7, 1, w - 2 * (w / 7), heights[5] - 6);
                using var arrow = new Pen(Muted, 1.6f) { EndCap = LineCap.ArrowAnchor };
                using var border = new Pen(Border, 1.5f);
                using var path = Ui.Rounded(box, 6);
                g.DrawPath(border, path);
                g.DrawLine(arrow, 0, y, box.Left, y);
                g.DrawLine(arrow, box.Right, y, w, y);
                for (int row = 6; row <= 7; row++)
                {
                    int yy = heights[5..row].Sum() + heights[row] / 2;
                    int x = w / (row == 6 ? 3 : 4);
                    g.DrawLines(arrow, new Point[] { new(0, yy), new(x, yy), new(x, box.Bottom) });
                    g.DrawLines(arrow, new Point[] { new(w - x, box.Bottom), new(w - x, yy), new(w, yy) });
                }
                using var labelFont = UiFont("Segoe UI", 8f, FontStyle.Bold);
                TextRenderer.DrawText(g, Lang.T("İşleme\nKararı"), labelFont, box, StudioLook.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            };
            _layers.Controls.Add(decision, 1, 5);
            _layers.SetRowSpan(decision, 3);
        }
        foreach (var card in _layers.Controls.OfType<LayerCard>())
        {
            card.Cursor = Cursors.Hand;
            card.Click += (_, _) => SelectLayer(card.Number);
        }
        _layers.ResumeLayout();
        SelectLayer(_layer);
        _decisions.Text = string.Join(Environment.NewLine, r.Decisions);
    }

    private void SelectLayer(int number)
    {
        _layer = number;
        foreach (var card in _layers.Controls.OfType<LayerCard>())
        {
            card.Highlight(number == card.Number);
            if (card.Number == number && _layers.Parent is ScrollableControl parent)
                parent.ScrollControlIntoView(card);
        }
    }

    // Motor tam ham çerçeveyi saklamaz. Yalnız modellenmiş Ethernet başlığını göster.
    private static string HeaderHex(SimulationEvent? ev)
    {
        if (ev?.Frame is not { } frame || ev.InPort?.StartsWith("Serial") == true) return "Ethernet başlığı yok";
        string mac = (frame.DstMac + frame.SrcMac).Replace(":", "");
        if (mac.Length != 24 || !mac.All(Uri.IsHexDigit)) return "MAC bilgisi yok";
        var tag = frame.Vlan is int v ? $"8100{v:X4}" : "";
        var bytes = Convert.FromHexString(mac + tag + (frame.Ip6 != null ? "86DD" : frame.Arp == null ? "0800" : "0806"));
        return "Ethernet başlığı • HEX\n" + string.Join(" ", bytes.Select(b => b.ToString("X2")));
    }

    private static Label ColumnTitle(string text) => new() { Text = text, AutoSize = true, Font = UiFont("Segoe UI", 12f, FontStyle.Bold), ForeColor = ThemePalette.Text, Margin = Space(0, 4, 0, 8) };

    /// <summary>Katman kartı: L1 amber, L2 mavi, L3 yeşil, L4-7 mor; cihazın çalışmadığı katman gri.</summary>
    private sealed class LayerCard : Control
    {
        private readonly OsiLayer _layer;
        private bool _selected;
        public int Number => _layer.Number;
        public void Highlight(bool selected) { _selected = selected; Invalidate(); }

        public LayerCard(OsiLayer layer)
        {
            _layer = layer;
            Dock = DockStyle.Fill;
            Margin = Space(0, 0, 0, 5);
            Font = UiFont("Segoe UI", 8.5f);
            Height = Font.Height * (layer.Detail.Length > 52 && layer.Active ? 3 : 2) + 20;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        private (Color Strong, Color Soft) Colors() => !_layer.Active ? (Color.FromArgb(203, 213, 225), Color.FromArgb(248, 250, 252)) : _layer.Number switch
        {
            1 => (Color.FromArgb(217, 119, 6), Color.FromArgb(255, 251, 235)),
            2 => (Accent, Color.FromArgb(239, 246, 255)),
            3 => (Color.FromArgb(16, 150, 105), Color.FromArgb(236, 253, 245)),
            _ => (Color.FromArgb(124, 58, 237), Color.FromArgb(245, 243, 255)),
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(StudioLook.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var (strong, soft) = Colors();
            using (var path = Ui.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 8))
            {
                using var fill = new SolidBrush(StudioLook.Dark ? StudioLook.Raised : soft);
                using var pen = new Pen(_selected ? Accent : strong, _selected ? 3f : _layer.Active ? 1.6f : 1f);
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
            using var bold = new Font(Font, FontStyle.Bold);
            var pillSize = TextRenderer.MeasureText(Lang.T(_layer.Name), bold);
            var pill = new Rectangle(10, 5, pillSize.Width + 8, pillSize.Height + 4);
            Ui.FillPill(g, pill, _layer.Active ? strong : Color.FromArgb(226, 232, 240));
            TextRenderer.DrawText(g, Lang.T(_layer.Name), bold, pill, _layer.Active ? Color.White : ThemePalette.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var detail = _layer.Active && _layer.Detail.Length > 0 ? _layer.Detail : _layer.Active ? "" : "Uygulanmaz";
            TextRenderer.DrawText(g, Lang.T(detail), Font, new Rectangle(14, pill.Bottom + 2, Width - 26, Height - pill.Bottom - 4), _layer.Active ? StudioLook.Ink : StudioLook.Hint,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }
}
