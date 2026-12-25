global using NetSim.UI.Theme;
global using static NetSim.UI.Theme.UiScale;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using NetSim.UI.Controls;

namespace NetSim.UI.Theme;

public class StudioForm : Form
{
    public StudioForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        Icon = ApplicationIcon.Value;
    }

    private static readonly Lazy<Icon?> ApplicationIcon = new(() => Icon.ExtractAssociatedIcon(Application.ExecutablePath));

    internal virtual void LanguageChanged() { }

    protected override void OnLoad(EventArgs e)
    {
        var work = Screen.FromControl(this).WorkingArea.Size;
        MinimumSize = new Size(Math.Min(work.Width, MinimumSize.Width), Math.Min(work.Height, MinimumSize.Height));
        if (WindowState == FormWindowState.Normal)
            Size = new Size(Math.Min(work.Width, Width), Math.Min(work.Height, Height));
        base.OnLoad(e);
        StudioLook.Apply(this);
    }
}

public static class UiScale
{
    // The original hand-built controls use a 120 DPI design grid. Fonts already use points.
    private static readonly int SystemDpi = GetDpiForSystem();
    [DllImport("user32.dll")] private static extern int GetDpiForSystem();
    public static int Dpi { get; internal set; } = SystemDpi;
    public static int Px(int pixels) => (int)Math.Round(pixels * Dpi / 120d);
    public static Size UiSize(int width, int height) => new(Px(width), Px(height));
    public static Padding Space(int all) => new(Px(all));
    public static Padding Space(int l, int t, int r, int b) => new(Px(l), Px(t), Px(r), Px(b));
    internal static Font UiFont(string name, float points, FontStyle style = FontStyle.Regular)
        => new(name, points * Dpi / SystemDpi, style);
}

public static class Lang
{
    private static readonly Dictionary<string, string> Words = Load();
    private static readonly (Regex Pattern, string Output)[] Templates = Words
        .Where(x => x.Key.Contains("{0}")).Select(x => (
            new Regex("^" + Regex.Replace(Regex.Escape(x.Key), @"\\\{\d+}", "(.+?)") + "$",
                RegexOptions.CultureInvariant | RegexOptions.NonBacktracking), x.Value)).ToArray();

    private static Dictionary<string,string> Load()
    {
        using var stream = typeof(Lang).Assembly.GetManifestResourceStream("NetSim.English")!;
        return JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!;
    }

    public static string T(string source)
    {
        if (!StudioLook.English || string.IsNullOrWhiteSpace(source)) return source;
        var key = source.Trim();
        if (Words.TryGetValue(key, out var result)) return source.Replace(key, result, StringComparison.Ordinal);
        if (key.Length > 1 && key[0] == '%' && int.TryParse(key.AsSpan(1), out _)) return key[1..] + "%";
        if (key.StartsWith("⌄   ") || key.StartsWith("›   ")) return key[..4] + T(key[4..]);
        if (key.StartsWith("LAB-") && key.Length > 7 && Words.TryGetValue(key[7..], out var lab)) return key[..7] + lab;
        if (key.Contains("Başlamak için ENTER tuşuna basın.") && key.Contains('\n'))
            return string.Join("\n", source.Split('\n').Select(T));
        if (key.StartsWith("1. ") && key.Contains('\n'))
            return string.Join(Environment.NewLine, key.Replace("\r","").Split('\n').Select(line =>
                line.IndexOf(". ") is int n && n > 0 ? line[..(n+2)] + T(line[(n+2)..]) : line));
        if (key.StartsWith("Ethernet başlığı • HEX\n") || key.StartsWith("DNS Kayıtları (A)\n"))
            return T(key[..key.IndexOf('\n')]) + key[key.IndexOf('\n')..];
        if (key.Length > 1024) return source;
        foreach (var (regex, output) in Templates)
        {
            var match = regex.Match(key);
            if (match.Success)
            {
                var values = match.Groups.Cast<Group>().Skip(1).Select(g => (object)g.Value).ToArray();
                if (key.StartsWith("Değerlendirme tamamlandı")) values[0] = T((string)values[0]);
                return string.Format(output, values);
            }
        }
        return source;
    }

    public static DialogResult Alert(IWin32Window? owner, string message, string title = "TopoKurgu",
        MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        => MessageBox.Show(owner, T(message), T(title), buttons, icon);
}

public static class StudioLook
{
    public static bool Dark { get; private set; }
    public static bool English { get; private set; }
    private static string? settings;
    private sealed record Preferences(bool Dark, bool English);

    public static void Load(string path)
    {
        settings = path;
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path));
            if (p != null) (Dark, English) = (p.Dark, p.English);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
    }

    public static void Set(bool dark, bool english)
    {
        bool changed = English != english;
        (Dark, English) = (dark, english);
        foreach (var form in Application.OpenForms.OfType<StudioForm>().ToArray())
        {
            Apply(form);
            if (changed && !form.IsDisposed) form.LanguageChanged();
        }
        if (settings == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
            string temp = settings + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new Preferences(dark, english)));
            File.Move(temp, settings, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Lang.Alert(null, ex.Message, "Kaydedilemedi");
        }
    }

    public static void AddMenu(ToolStripMenuItem parent)
    {
        var dark = new ToolStripMenuItem("Koyu tema") { Name = "darkMode", ShortcutKeys = Keys.Control | Keys.Shift | Keys.D };
        dark.Click += (_, _) => Set(!Dark, English);
        var language = new ToolStripMenuItem("Dil") { Name = "languages" };
        foreach (bool en in new[] { false, true })
        {
            var option = new ToolStripMenuItem(en ? "English" : "Türkçe") { Name = en ? "langEn" : "langTr" };
            option.Click += (_, _) => Set(Dark, en);
            language.DropDownItems.Add(option);
        }
        parent.DropDownItems.AddRange([dark, language]);
    }

    public static Color Surface => Dark ? Color.FromArgb(30, 41, 59) : Color.White;
    public static Color Paper => Dark ? ThemePalette.Nav : ThemePalette.Canvas;
    public static Color Raised => Dark ? Color.FromArgb(42, 56, 77) : ThemePalette.Panel;
    public static Color Ink => Dark ? Color.FromArgb(230, 238, 249) : ThemePalette.Text;
    public static Color Hint => Dark ? Color.FromArgb(174, 191, 215) : ThemePalette.Muted;
    public static Color Selected => Dark ? Color.FromArgb(36, 69, 115) : ThemePalette.AccentSoft;
    public static Color Line => Dark ? Color.FromArgb(68, 87, 113) : ThemePalette.Border;

    private static Color Background(Color c)
    {
        if (!Dark || c.A == 0) return c;
        if (c == ThemePalette.Border) return Line;
        if (c.ToArgb() == ThemePalette.Canvas.ToArgb()) return Paper;
        if (c == SystemColors.Control || c == ThemePalette.Panel) return Raised;
        if (c == ThemePalette.AccentSoft) return Selected;
        if (c.GetBrightness() < .70f) return c;
        if (c.R == c.G && c.G == c.B) return Surface;
        return Color.FromArgb(30 + c.R / 20, 37 + c.G / 20, 51 + c.B / 20);
    }

    private static Color Foreground(Color c)
    {
        if (!Dark || c.A == 0 || c.GetBrightness() > .67f) return c;
        if (c == ThemePalette.Muted || c == SystemColors.GrayText) return Hint;
        if (c == ThemePalette.Text || c.GetSaturation() < .25f) return Ink;
        if (c.R > c.B && c.R > c.G) return c.G > 60 ? Color.FromArgb(255,193,107) : Color.FromArgb(255,137,143);
        if (c.G > c.B) return Color.FromArgb(100,225,175);
        return Color.FromArgb(146,196,255);
    }

    // Preserve the original caption and colors, including changes made by page and selection handlers.
    private sealed class View
    {
        public bool Busy, Bound;
        public string? Source, Rendered, Placeholder, Accessible;
        public Color Bg, Fg, DrawnBg, DrawnFg;
        public string Translate(string current)
        {
            if (Source == null || current != Rendered) Source = current;
            return Rendered = Lang.T(Source);
        }
    }
    private static readonly ConditionalWeakTable<object, View> State = new();
    private static readonly ConditionalWeakTable<Control, Action> Tips = new();
    internal static void BindTip(ToolTip tip, Control control, string text)
    {
        void RefreshTip() => tip.SetToolTip(control, Lang.T(text));
        Tips.Add(control, RefreshTip);
        RefreshTip();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    internal static void Apply(Control root)
    {
        if (root.IsDisposed) return;
        root.SuspendLayout();
        try
        {
            if (root is Form form && form.IsHandleCreated)
            {
                int flag = Dark ? 1 : 0;
                DwmSetWindowAttribute(form.Handle, 20, ref flag, sizeof(int));
            }
            var v = State.GetOrCreateValue(root);
            if (!v.Bound)
            {
                v.Bound = true;
                root.ControlAdded += (_, e) => { if (e.Control != null) Apply(e.Control); };
                root.BackColorChanged += (_, _) => Colors(root, v);
                root.ForeColorChanged += (_, _) => Colors(root, v);
                if (Caption(root)) root.TextChanged += (_, _) => Translate(root, v);
                if (root is DataGridView grid)
                {
                    grid.ColumnAdded += (_, e) => Header(e.Column);
                    grid.DataBindingComplete += (_, _) => { foreach (DataGridViewColumn c in grid.Columns) Header(c); };
                }
                if (root is ComboBox box && box.DropDownStyle == ComboBoxStyle.DropDownList && box.DrawMode == DrawMode.Normal)
                {
                    // Draw the translated caption only. Preserve SelectedItem and Text as protocol/model values.
                    box.FlatStyle = FlatStyle.Flat;
                    box.DrawMode = DrawMode.OwnerDrawFixed;
                    box.ItemHeight = Math.Max(Px(20), box.Font.Height + 1);
                    box.DrawItem += (_, e) =>
                    {
                        bool selected = e.State.HasFlag(DrawItemState.Selected);
                        using var fill = new SolidBrush(selected ? Selected : Surface);
                        e.Graphics.FillRectangle(fill, e.Bounds);
                        if (e.Index < 0 || e.Index >= box.Items.Count) return;
                        var caption = box.GetItemText(box.Items[e.Index]) ?? "";
                        TextRenderer.DrawText(e.Graphics, Lang.T(caption), box.Font, e.Bounds, box.Enabled ? Ink : Hint,
                            TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                        e.DrawFocusRectangle();
                    };
                }
            }
            Colors(root, v);
            Translate(root, v);
            if (Tips.TryGetValue(root, out var tip)) tip();
            if (root is ToolStrip strip) StyleStrip(strip);
            if (root.ContextMenuStrip is { } context) StyleStrip(context);
            if (root is DataGridView g) StyleTable(g);
            if (root is Button b && b.FlatStyle == FlatStyle.Flat)
            {
                b.FlatAppearance.BorderColor = b.ForeColor == Color.White ? b.BackColor : Line;
                b.FlatAppearance.MouseOverBackColor = b.BackColor == Surface ? Raised : ControlPaint.Light(b.BackColor, .08f);
            }
            if (root is Card card) card.BorderColor = Line;
            if (root is ComboBox combo) combo.Refresh();
            foreach (Control c in root.Controls) Apply(c);
        }
        finally { root.ResumeLayout(true); }
        root.Invalidate();
    }

    private static bool Caption(Control c) => c is Label or ButtonBase or Form or GroupBox or IconButton or TabPage;

    private static void Translate(Control c, View v)
    {
        if (v.Busy || c.IsDisposed) return;
        v.Busy = true;
        try
        {
            if (Caption(c)) c.Text = v.Translate(c.Text);
            if (c.AccessibleName != null) c.AccessibleName = Lang.T(v.Accessible ??= c.AccessibleName);
            if (c is TextBox box) box.PlaceholderText = Lang.T(v.Placeholder ??= box.PlaceholderText);
        }
        finally { v.Busy = false; }
    }

    private static void Colors(Control c, View v)
    {
        if (v.Busy || c.IsDisposed || c is DataGridView) return;
        v.Busy = true;
        try
        {
            if (v.Bg.IsEmpty || v.DrawnBg != c.BackColor) v.Bg = c.BackColor;
            if (v.Fg.IsEmpty || v.DrawnFg != c.ForeColor) v.Fg = c.ForeColor;
            c.BackColor = v.DrawnBg = c is TopologyCanvasControl ? Paper : Background(v.Bg);
            c.ForeColor = v.DrawnFg = Foreground(v.Fg);
        }
        finally { v.Busy = false; }
    }

    private static void Header(DataGridViewColumn c)
    {
        var v = State.GetOrCreateValue(c);
        if (c.Name == "Başlangıç") c.HeaderText = English ? "Start IP" : "Başlangıç";
        else c.HeaderText = v.Translate(c.HeaderText);
    }

    private static void StyleTable(DataGridView grid)
    {
        grid.EnableHeadersVisualStyles = false;
        grid.BackgroundColor = Surface;
        grid.GridColor = Line;
        foreach (var style in new[] {grid.DefaultCellStyle, grid.ColumnHeadersDefaultCellStyle, grid.RowHeadersDefaultCellStyle})
        {
            style.BackColor = style == grid.DefaultCellStyle ? Surface : Raised;
            style.ForeColor = style.SelectionForeColor = Ink;
            style.SelectionBackColor = Selected;
        }
        foreach (DataGridViewColumn col in grid.Columns) Header(col);
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Raised;
        public override Color ImageMarginGradientMiddle => Raised;
        public override Color ImageMarginGradientEnd => Raised;
        public override Color MenuItemSelected => Selected;
        public override Color MenuItemSelectedGradientBegin => Selected;
        public override Color MenuItemSelectedGradientEnd => Selected;
        public override Color MenuItemPressedGradientBegin => Selected;
        public override Color MenuItemPressedGradientMiddle => Selected;
        public override Color MenuItemPressedGradientEnd => Selected;
        public override Color MenuBorder => Line;
        public override Color MenuStripGradientBegin => Surface;
        public override Color MenuStripGradientEnd => Surface;
        public override Color StatusStripGradientBegin => Raised;
        public override Color StatusStripGradientEnd => Raised;
    }

    internal static void StyleStrip(ToolStrip strip)
    {
        strip.Renderer = new ToolStripProfessionalRenderer(new MenuColors());
        foreach (ToolStripItem item in strip.Items)
        {
            var state = State.GetOrCreateValue(item);
            if (!state.Bound)
            {
                state.Bound = true;
                item.TextChanged += (_, _) => { if (item.Text != null) item.Text = state.Translate(item.Text); };
            }
            if (item.Text != null) item.Text = state.Translate(item.Text);
            item.ForeColor = Ink;
            if (item is ToolStripStatusLabel link) link.LinkColor = Dark ? Color.LightSkyBlue : ThemePalette.Accent;
            if (item is ToolStripMenuItem m)
            {
                m.Checked = m.Name switch { "darkMode" => Dark, "langEn" => English, "langTr" => !English, _ => m.Checked };
                if (m.HasDropDownItems) StyleStrip(m.DropDown);
            }
        }
    }
}
