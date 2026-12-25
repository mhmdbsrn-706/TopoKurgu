using System.Drawing.Drawing2D;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.UI.Theme;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Controls;

/// <summary>Her kabinde üstte dağıtım panelleri, altta güç grubu, ortada projenin cihazları.</summary>
internal sealed class PhysicalWorkspace : UserControl
{
    private readonly TopologyCanvasControl _canvas;
    private readonly RackSurface _rack = new();
    private readonly Label _details = new() { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly Label _title = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly List<List<Device>> _cabinets = [];
    private int _page;
    private int? _fixture;
    private string _description = "";
    private readonly List<(RectangleF Bounds, string Info)> _portHints = [];
    private float _zoom = 1;
    public float Zoom => _zoom;
    public void ZoomBy(float factor)
    {
        _zoom = factor == 0 ? 1 : Math.Clamp(_zoom * factor, .75f, 2.5f);
        LayoutRack();
    }

    private void LayoutRack()
    {
        if (_rack.Parent is not Panel host) return;
        host.AutoScrollPosition = Point.Empty;
        _rack.Size = new Size(Math.Max(560, (int)((host.Width - 24) * Math.Max(_zoom, 1))), Math.Max(610, (int)((host.Height - 10) * _zoom)));
        _rack.Invalidate();
    }
    private static int Units(Device d) => RackState.Units(d);
    private RackState Supply => _canvas.Project?.RackStates.GetValueOrDefault(_page) ?? new RackState();
    private static Color Wire(CableType c) => c switch
    {
        CableType.CopperStraightThrough => Color.DodgerBlue, CableType.CopperCrossOver => Color.Goldenrod,
        CableType.Fiber => Color.DarkOrange, CableType.Console => Color.DarkTurquoise, _ => Color.IndianRed
    };

    public PhysicalWorkspace(TopologyCanvasControl canvas, Action<Device> open)
    {
        _canvas = canvas;
        Dock = DockStyle.Fill;
        BackColor = Canvas;
        Padding = Space(14);
        var side = new Panel { Dock = DockStyle.Left, Width = Px(380), Padding = Space(0, 0, 16, 0) };
        var inventory = Box("Fiziksel Envanter", DockStyle.Fill);
        var search = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Cihaz veya model ara…" };
        var items = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
        var groups = new (string Name, DeviceType[] Types)[]
        {
            ("Kabinler", []),
            ("Yönlendiriciler ve güvenlik", [DeviceType.Router, DeviceType.Firewall]),
            ("Anahtarlar", [DeviceType.SwitchL2, DeviceType.SwitchL3]),
            ("Dağıtım ve kablosuz ağ", [DeviceType.Hub, DeviceType.AccessPoint]),
            ("Uç cihazlar", [DeviceType.Pc, DeviceType.Laptop]),
            ("Sunucular ve yazıcılar", [DeviceType.Server, DeviceType.Printer]),
            ("Dağıtım panelleri", []),
            ("Güç ve UPS", [])
        };
        foreach (var (name, types) in groups.Reverse())
        {
            var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(46), WrapContents = false, Visible = name is not ("Uç cihazlar" or "Dağıtım ve kablosuz ağ") };
            var group = FlatButton("⌄   " + name, UiSize(0, 29), (_, _) => row.Visible = !row.Visible);
            row.VisibleChanged += (_, _) => group.Text = (row.Visible ? "⌄   " : "›   ") + name;
            group.Dock = DockStyle.Top;
            group.TextAlign = ContentAlignment.MiddleLeft;
            group.BackColor = Canvas;
            group.FlatAppearance.BorderSize = 0;
            void Fixture(string caption, int start, string description)
            {
                var b = FlatButton(caption, UiSize(154, 39), (_, _) =>
                {
                    _fixture = start;
                    _canvas.SetTool(CanvasTool.Select);
                    if (start == -1) ZoomBy(0);
                    RefreshRack();
                    if (start >= 0)
                    {
                        _details.Text = _description = description + "\n" + FixtureStatus();
                        if (_rack.Parent is Panel host)
                            host.AutoScrollPosition = new Point(0, Math.Max(0, (int)(_rack.Height * start / 42f) - host.Height / 2));
                    }
                });
                b.FlatAppearance.BorderSize = 0;
                b.ForeColor = Header;
                b.Font = UiFont("Segoe UI", 8.5f);
                b.Padding = Space(35, 0, 0, 0);
                b.TextAlign = ContentAlignment.MiddleLeft;
                ((StudioButton)b).Overlay += (_, e) =>
                {
                    int rows = start == -1 ? 4 : start == 38 ? 2 : 1;
                    for (int k = 0; k < rows; k++)
                    {
                        int top = 19 - rows * 4 + k * 8;
                        e.Graphics.FillRectangle(Brushes.DarkSlateGray, 4, top, 26, 7);
                        e.Graphics.FillRectangle(Brushes.LawnGreen, 25, top + 2, 3, 3);
                        for (int j = 0; j < 4; j++) e.Graphics.FillRectangle(Brushes.Silver, 6 + 4 * j, top + 2, 2, 3);
                    }
                };
                row.Controls.Add(b);
            }
            if (name == "Kabinler") Fixture("19″ • 42U", -1, "");
            if (name == "Dağıtım panelleri")
            {
                Fixture("Fiber • 24", 0, "Fiber dağıtım paneli • 24 port • 42U–41U");
                Fixture("Cat6 • 24", 2, "Cat6 dağıtım paneli • 24 port • 40U–39U");
            }
            if (name == "Güç ve UPS")
            {
                Fixture("UPS 3000 VA", 38, "Kesintisiz güç kaynağı • 3000 VA • 4U–2U");
                Fixture("Kabin PDU", 41, "Güç dağıtım birimi • 12 çıkış • 1U");
            }
            foreach (var type in types)
            {
                var model = DeviceFactory.Create(type, new Project(), 0, 0).ModelCode;
                var b = FlatButton(model, UiSize(154, 39), (_, _) =>
                {
                    _fixture = null;
                    _canvas.RackAdd(type);
                    if (_canvas.Project?.Devices.LastOrDefault() is { } added)
                        _page = _cabinets.FindIndex(c => c.Contains(added));
                    RefreshRack();
                });
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = Space(44, 0, 0, 0);
                b.Font = UiFont("Segoe UI", 8.5f);
                b.FlatAppearance.BorderSize = 0;
                b.AccessibleName = DeviceName(type);
                ((StudioButton)b).Overlay += (_, e) => Ui.DrawDevice(e.Graphics, new RectangleF(3, 5, 38, 29), type);
                row.Controls.Add(b);
            }
            search.TextChanged += (_, _) =>
            {
                int count = 0;
                foreach (Control b in row.Controls)
                {
                    bool match = $"{name} {b.Text} {b.AccessibleName}".Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase);
                    b.Visible = match;
                    if (match) count++;
                }
                row.Visible = group.Visible = count > 0;
            };
            items.Controls.Add(row);
            items.Controls.Add(group);
        }
        inventory.Controls.Add(items);
        inventory.Controls.Add(search);
        var wires = Box("Kablo Seçim Aracı", DockStyle.Bottom, 220);
        var cableList = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        wires.Controls.Add(cableList);
        foreach (var c in new[] { CableType.Console, CableType.SerialDCE, CableType.Fiber, CableType.CopperCrossOver, CableType.CopperStraightThrough })
        {
            var b = FlatButton(CableName(c), UiSize(0, 34), (_, _) =>
            {
                _fixture = null;
                _canvas.BeginCable(c);
                foreach (var button in cableList.Controls.OfType<Button>())
                    button.BackColor = button.Text == Lang.T(CableName(c)) ? Color.FromArgb(222, 236, 255) : Color.White;
                _details.Text = _description = $"{CableName(c)} • Bağlanacak iki cihazı seçin.";
            });
            b.Dock = DockStyle.Top;
            b.Padding = Space(46, 0, 0, 0);
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.FlatAppearance.BorderSize = 0;
            ((StudioButton)b).Overlay += (_, e) => { using var pen = new Pen(Wire(c), 5); e.Graphics.DrawLine(pen, 6, 17, 38, 17); };
            cableList.Controls.Add(b);
        }
        var detail = Box("Cihaz ve Port Durumu", DockStyle.Bottom, 112);
        detail.Controls.Add(_details);
        side.Controls.Add(inventory);
        side.Controls.Add(wires);
        side.Controls.Add(detail);
        var rackBox = Box("", DockStyle.Fill);
        var bar = new Panel { Dock = DockStyle.Top, Height = Px(42), BackColor = ThemePalette.Panel };
        bar.Controls.Add(_title);
        void Tool(string text, int width, Action click)
        {
            var b = FlatButton(text, UiSize(width, 34), (_, _) => click());
            b.Dock = DockStyle.Right;
            bar.Controls.Add(b);
        }
        void CancelCable()
        {
            _canvas.SetTool(CanvasTool.Select);
            foreach (var b in cableList.Controls.OfType<Button>()) b.BackColor = Color.White;
            RefreshRack();
        }
        void WithDevice(Action<Device> act)
        {
            if (Selection() is { } d) act(d);
            else _details.Text = _description = "Önce kabindeki bir cihazı seçin.";
        }
        Tool("‹", 38, () => { _fixture = null; _page--; RefreshRack(); });
        Tool("›", 38, () => { _fixture = null; _page++; RefreshRack(); });
        Tool("Güç", 66, () =>
        {
            var s = Supply;
            if (_fixture is 0 or 2 or 38 or 41)
                _canvas.SetRackState(_page, _fixture switch
                {
                    0 => s with { Fiber = !s.Fiber },
                    2 => s with { Copper = !s.Copper },
                    38 => s with { Ups = !s.Ups },
                    _ => s with { Pdu = !s.Pdu }
                });
            else WithDevice(_canvas.TogglePower);
        });
        Tool("Şebeke", 90, () => { _fixture = 38; _canvas.SetRackState(_page, Supply with { Mains = !Supply.Mains }); });
        Tool("+5 dk", 70, () => { _fixture = 38; _canvas.SetRackState(_page, Supply.Advance(RackState.Load(_cabinets[_page]))); });
        Tool("Yapılandır", 100, () => WithDevice(open));
        Tool("Kabloyu bırak", 125, CancelCable);
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        viewport.Controls.Add(_rack);
        viewport.Resize += (_, _) => LayoutRack();
        rackBox.Controls.Add(viewport);
        rackBox.Controls.Add(bar);
        Controls.Add(rackBox);
        Controls.Add(side);
        _rack.Paint += (_, e) => DrawRack(e.Graphics);
        _rack.MouseMove += (_, e) =>
        {
            var hint = _portHints.FirstOrDefault(h => h.Bounds.Contains(e.Location));
            _details.Text = hint.Info ?? _description;
        };
        _rack.MouseLeave += (_, _) => _details.Text = _description;
        _rack.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right) { CancelCable(); return; }
            var device = _hits.FirstOrDefault(x => x.Bounds.Contains(e.Location)).Device;
            if (device is null) return;
            _fixture = null;
            if (e.Clicks == 2 && _canvas.Tool == CanvasTool.Select) open(device);
            else _canvas.RackClick(device, _rack, e.Location);
            if (_canvas.Tool != CanvasTool.Cable) foreach (var b in cableList.Controls.OfType<Button>()) b.BackColor = Color.White;
            RefreshRack();
        };
        Resize += (_, _) => { wires.Height = Px(220); detail.Height = Px(105);
            // Leave enough vertical space to scroll the inventory even on a small display.
            if (Height < Px(595)) { wires.Height = Px(126); detail.Height = Px(92); }
            wires.AutoScroll = true; };
    }

    private static Card Box(string title, DockStyle dock, int height = 0)
    {
        var card = new Card { Dock = dock, Height = Px(height), Padding = Space(10, title == "" ? 6 : 40, 10, 6) };
        if (title != "") card.Paint += (_, e) =>
        {
            using var brush = new SolidBrush(StudioLook.Raised);
            e.Graphics.FillRectangle(brush, 2, 3, card.Width - 4, Px(32));
            using var font = UiFont("Segoe UI", 9.5f, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, Lang.T(title), font, new Point(Px(12), Px(7)), StudioLook.Ink);
        };
        return card;
    }

    private Device? Selection() => _fixture is null && _canvas.Selected is { } d && _cabinets[_page].Contains(d) ? d : null;
    private string FixtureStatus()
    {
        var s = Supply;
        return _fixture switch
        {
            0 => $"Fiber panel • {(s.Fiber ? "Bağlı" : "Ayrıldı")} • Güç ile değiştir",
            2 => $"Cat6 panel • {(s.Copper ? "Bağlı" : "Ayrıldı")} • Güç ile değiştir",
            41 => $"Kabin PDU • {(s.Pdu ? "Açık" : "Kapalı")} • Güç ile değiştir",
            _ => $"Şebeke {(s.Mains ? "var" : "yok")} • UPS {(s.Ups ? "açık" : "kapalı")} • %{s.Battery / 300}\nYük {RackState.Load(_cabinets[_page])} / 3000 VA"
        };
    }

    public void RefreshRack()
    {
        if (_canvas.Project is not { } project) return;
        _cabinets.Clear();
        _cabinets.AddRange(RackState.Layout(project));
        _page = Math.Clamp(_page, 0, _cabinets.Count - 1);
        _title.Text = $"  KABİN {_page + 1} / {_cabinets.Count}   ›   19″   •   {8 + _cabinets[_page].Sum(Units)}/42U";
        _details.Text = _description = _fixture == -1
            ? $"19″ ekipman kabini • 42U • {_cabinets[_page].Count} cihaz • {project.Links.Count} proje bağlantısı"
            : _fixture != null ? FixtureStatus()
            : Selection() is { } selected
            ? $"{selected.Hostname}   •   {selected.ModelCode}   •   {(selected.Powered ? "Açık" : "Kapalı")}\n{project.LinksOf(selected).Count()} kablo   /   {selected.Interfaces.Count(i => i.ParentInterfaceName == null)} fiziksel port"
            : "Envanterden cihaz ekleyin. Yapılandırmak için kabindeki cihaza çift tıklayın.";
        _rack.Invalidate();
    }

    private readonly List<(RectangleF Bounds, Device Device)> _hits = [];
    private void DrawRack(Graphics g)
    {
        if (_canvas.Project is not { } p || _cabinets.Count == 0) return;
        _hits.Clear();
        _portHints.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float unit = Math.Min((_rack.Height - 54) / 42f, (_rack.Width - 180) / 22f);
        if (unit < 4) return;
        float w = 21 * unit, x = Math.Max(25, (_rack.Width - w) / 2f - 28), y = 24;
        using var small = new Font("Segoe UI", Math.Clamp(unit * .58f, 7, 11), GraphicsUnit.Pixel);
        using var label = new Font("Segoe UI", Math.Clamp(unit * .88f, 10, 16), GraphicsUnit.Pixel);
        using var steel = new LinearGradientBrush(new RectangleF(x, 0, w, 1), Color.FromArgb(77, 89, 99), Color.FromArgb(41, 52, 64), 0f);
        g.FillRectangle(steel, x - 21, y - 17, w + 42, 42 * unit + 34);
        g.FillRectangle(Brushes.White, x + 12, y, w - 24, 42 * unit);
        for (int n = 0; n < 42; n++)
        {
            float top = y + n * unit;
            foreach (var edge in new[] { x, x + w - 12 })
            {
                g.FillEllipse(Brushes.Black, edge + 3, top + unit * .35f, 5, 5);
                g.DrawEllipse(Pens.Gray, edge + 3, top + unit * .35f, 5, 5);
            }
            g.DrawString((42 - n) + "U", small, Brushes.WhiteSmoke, x - 21, top);
            g.DrawString((42 - n) + "U", small, Brushes.WhiteSmoke, x + w, top);
        }
        var ports = new Dictionary<Guid, PointF>();
        void Module(int start, int height, string caption, Device? device, int count)
        {
            float top = y + start * unit, h = height * unit - 1;
            var r = new RectangleF(x + 8, top, w - 16, h);
            if (device != null) _hits.Add((new RectangleF(x, top, _rack.Width - x, h), device));
            using var face = new LinearGradientBrush(r, Color.FromArgb(102, 114, 125), Color.FromArgb(47, 58, 68), 90f);
            g.FillRectangle(face, r);
            using var edge = new Pen(_fixture == start || (device != null && device == Selection()) ? Color.DeepSkyBlue : Color.FromArgb(30, 39, 47), _fixture == start ? 4 : 2);
            g.DrawRectangle(edge, r);
            using var captionBrush = new SolidBrush(StudioLook.Ink);
            g.DrawString(Lang.T(caption), label, captionBrush, new RectangleF(x + w + 34, top + h / 2 - label.Height / 2f, _rack.Width - x - w - 36, h));
            var interfaces = device?.Interfaces.Where(i => i.ParentInterfaceName == null).ToArray();
            count = interfaces?.Length ?? count;
            bool server = device?.Type == DeviceType.Server;
            float left = r.X + (count > 10 ? 14 : r.Width * .55f);
            if (count <= 10)
            {
                g.DrawString(device?.ModelCode ?? caption, small, Brushes.WhiteSmoke, r.X + 9, top + 3);
                for (int k = 0; k < 16; k++)
                    g.FillRectangle(Brushes.Black, r.X + 10 + k * 4, top + h * .62f, 2, h * .24f);
            }
            if (server)
                for (int k = 0; k < 4; k++)
                {
                    float xx = r.X + 13 + k * r.Width * .12f;
                    g.FillRectangle(Brushes.Black, xx, top + h * .33f, r.Width * .11f, h * .54f);
                    g.DrawRectangle(Pens.Gray, xx + 2, top + h * .35f, r.Width * .11f - 4, h * .50f);
                    g.FillRectangle(Brushes.YellowGreen, xx + 4, top + h * .4f, 4, 2);
                }
            float step = Math.Max(3, Math.Min(29, (r.Right - left - 12) / Math.Max(1, count)));
            for (int k = 0; k < count; k++)
            {
                float xx = left + k * step, yy = top + h * .53f;
                if (h > 36 && count > 10)
                {
                    g.FillRectangle(Brushes.SlateGray, xx, yy - 13, step - 2, 3);
                    g.FillRectangle(Brushes.Black, xx, yy + 8, step - 2, 4);
                }
                g.FillRectangle(Brushes.Black, xx, yy - 4, step - 2, 9);
                g.DrawRectangle(Pens.LightSlateGray, xx, yy - 4, step - 2, 9);
                if (h > 26) g.DrawString((k + 1).ToString(), small, Brushes.WhiteSmoke, xx - 1, yy - 5 - small.Height);
                if (interfaces != null)
                {
                    var port = interfaces[k];
                    ports[port.InterfaceId] = new PointF(xx + step / 2, yy);
                    var link = p.FindLink(port.InterfaceId);
                    var peer = link == null ? null : p.FindInterfaceOwner(link.PeerOf(port.InterfaceId));
                    var dest = peer is { } target ? $"{target.Device.Hostname} • {target.Interface.Name}" : "Bağlı değil";
                    _portHints.Add((new RectangleF(xx, yy - 8, step, 18), $"{device!.Hostname} • {port.Name}\n{dest}"));
                    if (link != null)
                        g.FillRectangle(device!.Powered && port.AdminUp ? Brushes.LawnGreen : Brushes.Red, xx, yy + 5, 4, 2);
                }
            }
            if (start == 38)
            {
                g.FillRectangle(Brushes.Black, r.X + 84, top + 6, r.Width * .25f, h - 12);
                g.DrawString("UPS", label, Brushes.LightGreen, r.X + 90, top + h / 2 - label.Height / 2f);
            }
            bool active = device?.Powered ?? start switch
            {
                0 => Supply.Fiber, 2 => Supply.Copper, 38 => Supply.Ups && (Supply.Mains || Supply.Battery > 0),
                _ => Supply.Supplies(RackState.Load(_cabinets[_page]))
            };
            g.FillEllipse(!active ? Brushes.Red : Brushes.LawnGreen, r.Right - 9, top + h / 2, 4, 4);
        }
        Module(0, 2, "Fiber panel • 24", null, 24);
        Module(2, 2, "Cat6 panel • 24", null, 24);
        int pos = 4;
        foreach (var d in _cabinets[_page])
        {
            Module(pos, Units(d), d.Hostname, d, 0);
            pos += Units(d);
        }
        Module(38, 3, "UPS 3000 VA", null, 5);
        Module(41, 1, "PDU", null, 12);
        int lane = 0;
        foreach (var l in p.Links)
        {
            bool a = ports.TryGetValue(l.SourceInterfaceId, out var start);
            bool b = ports.TryGetValue(l.TargetInterfaceId, out var end);
            if (!a && !b || l.CableType is CableType.Wireless or CableType.DialUp) continue;
            var patch = new PointF(x + 28 + lane % 24 * (w - 44) / 24, y + (l.CableType == CableType.Fiber ? 1 : 3) * unit);
            if (!a) start = patch;
            if (!b) end = patch;
            float via = x + 21 + lane++ % 12 * 6;
            using var line = new GraphicsPath();
            line.AddBezier(start, new PointF(start.X, start.Y + unit), new PointF(via, start.Y + unit), new PointF(via, (start.Y + end.Y) / 2));
            line.AddBezier(line.GetLastPoint(), new PointF(via, end.Y + unit), new PointF(end.X, end.Y + unit), end);
            using var halo = new Pen(Color.FromArgb(200, 21, 32, 48), 5);
            using var pen = new Pen(Wire(l.CableType), 2.7f);
            g.DrawPath(halo, line);
            g.DrawPath(pen, line);
        }
    }

    private sealed class RackSurface : Panel
    {
        public RackSurface() { DoubleBuffered = true; ResizeRedraw = true; }
    }
}
