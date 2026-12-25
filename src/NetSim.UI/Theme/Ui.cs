using System.ComponentModel;
using System.Drawing.Drawing2D;
using NetSim.Core.Enums;

namespace NetSim.UI.Theme;

internal sealed class StudioButton : Button
{
    private bool _over;
    protected override void OnMouseEnter(EventArgs e) { _over = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _over = false; base.OnMouseLeave(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.White);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Ui.Rounded(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 6);
        var color = _over && Enabled ? BackColor == Color.White ? ThemePalette.Panel : ControlPaint.Light(BackColor, .13f) : BackColor;
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
        if (FlatAppearance.BorderSize > 0)
        {
            using var border = new Pen(FlatAppearance.BorderColor);
            g.DrawPath(border, path);
        }
        var bounds = new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical);
        TextRenderer.DrawText(g, Text, Font, bounds, Enabled ? ForeColor : StudioLook.Hint,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            (TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4));
        OnOverlay(e);
    }
    public event PaintEventHandler? Overlay;
    private void OnOverlay(PaintEventArgs e) => Overlay?.Invoke(this, e);
}

/// <summary>Beyaz, ince kenarlıklı, köşesi yuvarlatılmış kart.</summary>
public sealed class Card : Panel
{
    public Card()
    {
        BackColor = Color.White;
        Padding = Space(16, 12, 16, 12);
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = ThemePalette.Border;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? ThemePalette.Canvas);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Ui.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8);
        using var fill = new SolidBrush(BackColor);
        using var pen = new Pen(BorderColor);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>Durum rozeti: "PASS", "Valid", "Beginner"...</summary>
public sealed class Pill : Label
{
    public Pill(string text, Color fore, Color back)
    {
        Text = text;
        ForeColor = fore;
        BackColor = back;
        AutoSize = true;
        Padding = Space(6, 2, 6, 2);
        Margin = Space(0, 4, 6, 4);
        Font = UiFont("Segoe UI", 8.5f, FontStyle.Bold);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Color.White);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Ui.FillPill(e.Graphics, ClientRectangle, BackColor);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>ON/OFF anahtarı (CheckBox davranışı, klavye erişimi korunur).</summary>
public sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        AutoSize = false;
        Size = UiSize(76, 28);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.White);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = new Rectangle(1, 2, Width - 3, Height - 5);
        Ui.FillPill(g, track, Checked ? ThemePalette.LinkUp : Color.FromArgb(203, 213, 225));
        int d = track.Height - 4;
        var knob = new Rectangle(Checked ? track.Right - d - 2 : track.Left + 2, track.Top + 2, d, d);
        g.FillEllipse(Brushes.White, knob);
        var label = Checked ? new Rectangle(track.Left + 6, track.Top, track.Width - d - 8, track.Height) : new Rectangle(knob.Right, track.Top, track.Right - knob.Right - 4, track.Height);
        TextRenderer.DrawText(g, Lang.T(Checked ? "AÇIK" : "KAPALI"), UiFont("Segoe UI", 8f, FontStyle.Bold), label, Checked ? Color.White : ThemePalette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
}

/// <summary>Altı çizili sekme şeridi; seçili sekme Accent rengi + alt çizgi.</summary>
public sealed class TabStrip : FlowLayoutPanel
{
    private readonly List<Button> _tabs = new();
    public event Action<int>? Selected;
    public int Index { get; private set; } = -1;

    private bool _filled;
    private bool _stretch;

    public void UseFilledSelection(bool stretch = false)
    {
        _filled = true;
        _stretch = stretch;
        if (!stretch) return;
        Padding = Space(16, 5, 16, 3);
        WrapContents = false;
        void Fit()
        {
            foreach (var b in _tabs)
            {
                b.AutoSize = false;
                b.Padding = Padding.Empty;
                b.Margin = Padding.Empty;
                b.Size = new Size(Math.Max(1, (ClientSize.Width - Padding.Horizontal) / _tabs.Count), Height - Padding.Vertical);
            }
        }
        SizeChanged += (_, _) => Fit();
        Fit();
    }

    public TabStrip(params string[] names)
    {
        Dock = DockStyle.Top;
        Height = Px(46);
        BackColor = Color.White;
        Padding = Space(12, 6, 0, 0);
        foreach (var name in names)
        {
            var b = new Button { Text = name, AutoSize = true, Height = Px(38), FlatStyle = FlatStyle.Flat, Font = UiFont("Segoe UI", 10f), Margin = Space(0, 0, 8, 0), Padding = Space(10, 0, 10, 0), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = ThemePalette.Panel;
            int i = _tabs.Count;
            b.Click += (_, _) => Select(i);
            b.Paint += (_, e) =>
            {
                if (i != Index) return;
                using var pen = new Pen(_filled && !_stretch ? ThemePalette.LinkUp : ThemePalette.Accent, 3);
                e.Graphics.DrawLine(pen, 0, b.Height - 2, b.Width, b.Height - 2);
            };
            _tabs.Add(b);
            Controls.Add(b);
        }
    }

    public void Select(int index)
    {
        Index = index;
        for (int i = 0; i < _tabs.Count; i++)
        {
            bool dark = _filled && !_stretch && i == index;
            _tabs[i].BackColor = dark ? ThemePalette.Header : _filled && i == index ? Color.FromArgb(232, 242, 255) : Color.White;
            _tabs[i].FlatAppearance.MouseOverBackColor = dark ? ThemePalette.Header : ThemePalette.Panel;
            _tabs[i].ForeColor = dark ? Color.White : i == index ? ThemePalette.Accent : ThemePalette.Text;
            _tabs[i].Font = UiFont("Segoe UI", _stretch ? 9f : 10f, i == index ? FontStyle.Bold : FontStyle.Regular);
            _tabs[i].Invalidate();
        }
        Selected?.Invoke(index);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(ThemePalette.Border);
        e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

/// <summary>Yüzde halkası (Check Results başlığı).</summary>
public sealed class RingProgress : Control
{
    private int _value;

    public RingProgress()
    {
        Size = UiSize(64, 64);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value { get => _value; set { _value = Math.Clamp(value, 0, 100); Invalidate(); } }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color RingColor { get; set; } = ThemePalette.LinkUp;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.White);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(5, 5, Width - 10, Height - 10);
        using var back = new Pen(ThemePalette.Border, 7);
        using var fore = new Pen(RingColor, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawEllipse(back, r);
        if (_value > 0) g.DrawArc(fore, r, -90, 360f * _value / 100);
    }
}

public static class Ui
{
    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillPill(Graphics g, RectangleF r, Color color)
    {
        using var path = Rounded(r, r.Height / 2);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    /// <summary>Tuval, palet ve şablon önizlemesinde ortak vektör cihaz simgeleri.</summary>
    public static void DrawDevice(Graphics g, RectangleF r, DeviceType type, bool powered = true)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        var state = g.Save();
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width / 64, r.Height / 46);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var outline = new Pen(powered ? Color.FromArgb(37, 66, 86) : Color.Gray, 1.35f) { LineJoin = LineJoin.Round };
        using var front = new LinearGradientBrush(new Rectangle(0, 0, 64, 46), powered ? Color.FromArgb(176, 205, 221) : Color.LightGray, powered ? Color.FromArgb(88, 134, 164) : Color.Gray, 65f);
        using var top = new SolidBrush(powered ? Color.FromArgb(169, 198, 215) : Color.Silver);
        using var side = new SolidBrush(powered ? Color.FromArgb(77, 117, 144) : Color.Gray);
        using var glass = new LinearGradientBrush(new Rectangle(0, 0, 42, 27), Color.White, powered ? Color.FromArgb(141, 191, 223) : Color.LightGray, 50f);
        using var arrow = new Pen(Color.White, 2.1f) { CustomEndCap = new AdjustableArrowCap(3, 3) };
        void Poly(Brush brush, params Point[] p) { g.FillPolygon(brush, p); g.DrawPolygon(outline, p); }
        void Box(Brush brush, float x, float y, float w, float h)
        {
            using var path = Rounded(new RectangleF(x, y, w, h), 1.5f);
            g.FillPath(brush, path);
            g.DrawPath(outline, path);
        }
        void Chassis(int x, int y, int w, int h, int depth)
        {
            Poly(top, new(x,y), new(x+depth,y-depth), new(x+w+depth,y-depth), new(x+w,y));
            Poly(side, new(x+w,y), new(x+w+depth,y-depth), new(x+w+depth,y+h-depth), new(x+w,y+h));
            Box(front,x,y,w,h);
        }
        switch (type)
        {
            case DeviceType.Router:
                g.FillEllipse(side, 3, 17, 58, 24);
                g.DrawEllipse(outline, 3, 17, 58, 24);
                g.FillRectangle(side, 3, 16, 58, 13);
                g.DrawLine(outline, 3, 16, 3, 29);
                g.DrawLine(outline, 61, 16, 61, 29);
                g.FillEllipse(top, 3, 4, 58, 24);
                g.DrawEllipse(outline, 3, 4, 58, 24);
                foreach (int dx in new[] { -1, 1 })
                    foreach (int dy in new[] { -1, 1 })
                        g.DrawLine(arrow, 32 + dx * 4, 16 + dy * 2, 32 + dx * 18, 16 + dy * 7);
                using (var f = new Font("Segoe UI", 9, GraphicsUnit.Pixel)) g.DrawString("R100", f, Brushes.White, 20, 27);
                break;
            case DeviceType.SwitchL2 or DeviceType.Hub:
                Chassis(2, 24, 44, 12, 15);
                for (int i = 0; i < 6; i++) g.FillRectangle(side, 6 + i * 6, 28, 4, 4);
                if (type == DeviceType.SwitchL2)
                {
                    g.DrawLine(arrow, 16, 19, 32, 19);
                    g.DrawLine(arrow, 49, 14, 33, 14);
                    g.DrawLine(arrow, 35, 19, 50, 19);
                    g.DrawLine(arrow, 30, 14, 16, 14);
                }
                break;
            case DeviceType.SwitchL3 or DeviceType.Firewall:
                Chassis(10, 9, 36, 35, 8);
                if (type == DeviceType.SwitchL3)
                {
                    for (int i = 0; i < 8; i++)
                        g.DrawLine(arrow, 28, 26, 28 + 15 * MathF.Cos(i * MathF.PI / 4), 26 + 15 * MathF.Sin(i * MathF.PI / 4));
                    g.FillEllipse(Brushes.White, 22, 20, 12, 12);
                }
                else
                {
                    for (int i = 0; i < 3; i++) Box(Brushes.Salmon, 10 + i * 12, 34, 12, 9);
                    g.DrawEllipse(Pens.White, 18, 12, 17, 17);
                    g.DrawLine(arrow, 36, 30, 31, 25);
                    g.DrawLine(arrow, 20, 20, 33, 20);
                }
                break;
            case DeviceType.Server:
                Chassis(16, 10, 21, 34, 9);
                Box(side, 19, 14, 15, 8);
                g.DrawLine(outline, 19, 18, 34, 18);
                g.FillEllipse(powered ? Brushes.LightGreen : Brushes.Gray, 29, 26, 3, 3);
                for (int i = 0; i < 3; i++) g.DrawLine(outline, 20, 33 + i * 3, 32, 33 + i * 3);
                break;
            case DeviceType.AccessPoint:
                using (var wave = new Pen(side, 2.5f))
                    for (int n = 1; n <= 3; n++)
                        foreach (var a in new[] { 140, -40 }) g.DrawArc(wave, 32 - n * 9, 20 - n * 9, 18 * n, 18 * n, a, 80);
                Box(front, 30, 20, 4, 23);
                g.FillEllipse(side, 27, 15, 10, 10);
                break;
            case DeviceType.Printer:
                Chassis(5, 22, 44, 17, 10);
                Box(Brushes.WhiteSmoke, 17, 2, 31, 15);
                for (int i = 0; i < 3; i++) g.DrawLine(Pens.LightSlateGray, 21, 6 + i * 4, 43, 6 + i * 4);
                Box(side, 11, 30, 32, 6);
                Poly(Brushes.White, new(14,33), new(41,33), new(35,44), new(8,44));
                g.FillEllipse(Brushes.LawnGreen, 41, 24, 4, 4);
                break;
            case DeviceType.Laptop:
                Box(front, 11, 3, 42, 28);
                Box(glass, 14, 6, 36, 22);
                Poly(top, new(11,31), new(53,31), new(60,42), new(4,42));
                g.FillRectangle(side, 14, 34, 36, 4);
                break;
            default:
                Box(front, 40, 2, 18, 35);
                Box(side, 44, 6, 10, 4);
                g.DrawLine(outline, 44, 14, 54, 14);
                g.FillEllipse(Brushes.White, 48, 26, 3, 3);
                Box(side, 19, 27, 7, 8);
                Box(front, 5, 6, 38, 24);
                Box(glass, 8, 9, 32, 18);
                Poly(front, new(9,36), new(38,36), new(42,43), new(4,43));
                g.FillEllipse(side, 46, 39, 9, 5);
                break;
        }
        g.Restore(state);
    }
}

/// <summary>Üstte simge (Segoe MDL2 glifi ya da çizim), altta metin; araç çubuğu, uygulama kutucukları ve paletler.</summary>
public sealed class IconButton : Button
{
    public static readonly string IconFont = "Segoe MDL2 Assets";
    private bool _active, _hover;

    public IconButton(string glyph, string text, Size size, EventHandler? onClick = null)
    {
        Glyph = glyph;
        Text = text;
        Size = size;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.White;
        Cursor = Cursors.Hand;
        Font = UiFont("Segoe UI", 8.5f);
        Margin = Space(2);
        if (onClick is not null) Click += onClick;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Glyph { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float GlyphSize { get; set; } = 15f;

    /// <summary>Doluysa glif yerine bu çizilir (cihaz simgeleri).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<Graphics, RectangleF>? DrawIcon { get; set; }

    /// <summary>Kutucuk görünümü: ince kenarlık (PC Desktop uygulamaları, palet).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Bordered { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active { get => _active; set { _active = value; Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.White);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Ui.Rounded(box, 6))
        {
            using var fill = new SolidBrush(_active ? StudioLook.Selected : _hover ? StudioLook.Raised : BackColor);
            g.FillPath(fill, path);
            if (_active || Bordered)
            {
                using var pen = new Pen(_active ? ThemePalette.Accent : ThemePalette.Border, _active ? 2 : 1);
                g.DrawPath(pen, path);
            }
        }
        bool hasText = Text.Length > 0;
        int textH = hasText ? TextRenderer.MeasureText(Text, Font, new Size(Width - 4, 0), TextFormatFlags.WordBreak).Height + 4 : 0;
        var icon = new RectangleF(4, 4, Width - 8, Height - 8 - textH);
        var fore = Enabled ? (_active && !StudioLook.Dark ? ThemePalette.Accent : StudioLook.Ink) : StudioLook.Hint;
        if (DrawIcon is not null) DrawIcon(g, icon);
        else
        {
            using var f = UiFont(IconFont, GlyphSize);
            TextRenderer.DrawText(g, Glyph, f, Rectangle.Round(icon), fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (hasText)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(2, Height - textH - 4, Width - 4, textH), fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -2));
    }
}
