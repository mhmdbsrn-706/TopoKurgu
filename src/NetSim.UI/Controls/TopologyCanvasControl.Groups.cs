using System.Drawing.Drawing2D;
using NetSim.Core.Models;
using NetSim.UI.Theme;

namespace NetSim.UI.Controls;

public sealed partial class TopologyCanvasControl
{
    private Dictionary<Device, PointF> _moving = [];
    public bool DarkCanvas => BackColor == ThemePalette.Nav;
    private Color CableColor => DarkCanvas ? Color.FromArgb(172, 191, 217) : Color.FromArgb(51, 65, 85);
    private Brush Ink => DarkCanvas ? Brushes.WhiteSmoke : Brushes.Black;

    public void ToggleCanvasColor()
    {
        BackColor = DarkCanvas ? ThemePalette.Canvas : ThemePalette.Nav;
        Invalidate();
    }

    private IEnumerable<Device> Members(Device d) => d.ClusterName == null ? [d] :
        _project!.Devices.Where(x => x.ClusterName == d.ClusterName);

    public void SetCluster(string? existing, string? title, IEnumerable<Device> devices)
    {
        if (_project == null) return;
        var selected = devices.ToHashSet();
        if (title != null)
        {
            title = title.Trim();
            if (title.Length is 0 or > 36 || selected.Count < 2)
                throw new ArgumentException("En az iki cihaz ve 1–36 karakterlik bir küme adı gerekli.");
            if (_project.Devices.Any(d => d.ClusterName != existing && string.Equals(d.ClusterName, title, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Küme adı zaten kullanılıyor.");
            if (selected.Any(d => !_project.Devices.Contains(d) || d.ClusterName != null && d.ClusterName != existing))
                throw new ArgumentException("Başka kümeye bağlı bir cihaz seçtiniz.");
        }
        else if (existing == null) return;
        var previous = _project.Devices.Where(d => selected.Contains(d) || existing != null && d.ClusterName == existing)
            .ToDictionary(d => d, d => d.ClusterName);
        Run(title == null ? "Kümeyi çöz" : "Cihaz kümesi",
            () => { foreach (var d in previous.Keys) d.ClusterName = selected.Contains(d) ? title : null; },
            () => { foreach (var (d, old) in previous) d.ClusterName = old; });
    }

    private void RecordMovement(Dictionary<Device, PointF> before)
    {
        var after = before.Keys.ToDictionary(d => d, Center);
        static void Apply(Dictionary<Device, PointF> positions)
        {
            foreach (var (d, position) in positions) { d.PosX = position.X; d.PosY = position.Y; }
        }
        Run(before.Count == 1 ? "Cihazı taşı" : "Kümeyi taşı", () => Apply(after), () => Apply(before));
    }

    public void FocusDevices()
    {
        Focus();
        SetTool(CanvasTool.Select);
        if (_project is not { Devices.Count: > 0 }) { Status("Tuval boş."); return; }
        SelectDevice(Selected != null && _project.Devices.Contains(Selected) ? Selected : _project.Devices[0]);
    }

    private void SelectDevice(Device d)
    {
        Selected = d;
        AccessibleName = $"Mantıksal ağ • {d.Hostname}";
        Status($"{d.Hostname}  •  Oklar ile seçin, Enter ile açın, Shift ve oklarla taşıyın.");
        float x = _pan.X + d.PosX * _zoom, y = _pan.Y + d.PosY * _zoom;
        if (x < 65 || x > Width - 65 || y < 45 || y > Height - 55)
            _pan = new PointF(Width / 2f - d.PosX * _zoom, Height / 2f - d.PosY * _zoom);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Up or Keys.Right or Keys.Down or Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_project == null || _drag != null || _dragNote != null) return;
        if (e.KeyCode == Keys.Escape) { SetTool(CanvasTool.Select); Selected = null; Invalidate(); return; }
        if (e.Control || e.Alt || _project.Devices.Count == 0) return;
        if (e.KeyCode == Keys.Enter && Selected != null && _project.Devices.Contains(Selected))
        {
            e.SuppressKeyPress = true;
            DeviceActivated?.Invoke(Selected);
            return;
        }
        if (e.KeyCode is not (Keys.Left or Keys.Up or Keys.Right or Keys.Down)) return;
        e.SuppressKeyPress = true;
        var devices = _project.Devices;
        if (Selected == null || !devices.Contains(Selected)) { FocusDevices(); return; }
        int delta = e.KeyCode is Keys.Left or Keys.Up ? -1 : 1;
        if (!e.Shift)
        {
            SelectDevice(devices[(devices.IndexOf(Selected) + delta + devices.Count) % devices.Count]);
            return;
        }
        var before = Members(Selected).ToDictionary(d => d, Center);
        foreach (var d in before.Keys)
        {
            if (e.KeyCode is Keys.Left or Keys.Right) d.PosX += 10 * delta;
            else d.PosY += 10 * delta;
        }
        RecordMovement(before);
        SelectDevice(Selected);
    }

    private void DrawClusters(Graphics g)
    {
        foreach (var group in _project!.Devices.Where(d => !string.IsNullOrEmpty(d.ClusterName)).GroupBy(d => d.ClusterName))
        {
            var area = RectangleF.FromLTRB(group.Min(d => d.PosX) - 69, group.Min(d => d.PosY) - 59,
                group.Max(d => d.PosX) + 69, group.Max(d => d.PosY) + 55);
            bool active = Selected != null && group.Contains(Selected);
            var accent = DarkCanvas ? Color.FromArgb(125, 211, 252) : Color.FromArgb(29, 78, 175);
            using var border = new Pen(accent, active ? 2 : 1.3f) { DashStyle = DashStyle.Dash };
            using var tint = new SolidBrush(Color.FromArgb(active ? 28 : 14, accent));
            using var frame = Ui.Rounded(area, 12);
            g.FillPath(tint, frame);
            g.DrawPath(border, frame);
            var label = new RectangleF(area.X + 10, area.Y + 5, area.Width - 20, 24);
            _captions.Add(($"{group.Key}  •  {group.Count()}", label, accent));
            _occupied.Add(label);
        }
    }

    private readonly List<(string Text, RectangleF Bounds, Color Color)> _captions = [];

    private void DrawClusterTitles(Graphics g)
    {
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var backing = new SolidBrush(BackColor);
        foreach (var (caption, bounds, accent) in _captions)
        {
            using var text = new SolidBrush(accent);
            var size = g.MeasureString(caption, LabelFont);
            g.FillRectangle(backing, bounds.X, bounds.Y, Math.Min(bounds.Width, size.Width), size.Height);
            g.DrawString(caption, LabelFont, text, bounds, format);
        }
    }
}
