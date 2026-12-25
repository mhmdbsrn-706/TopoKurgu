using NetSim.Core.Enums;
using LinkState = NetSim.Core.Enums.LinkState;

namespace NetSim.UI.Theme;

public static class ThemePalette
{
    public static readonly Color Canvas = Color.FromArgb(248, 250, 252);
    public static readonly Color Panel = Color.FromArgb(241, 245, 249);
    public static readonly Color Nav = Color.FromArgb(15, 23, 42);
    public static readonly Color Accent = Color.FromArgb(37, 99, 235);
    public static readonly Color Text = Color.FromArgb(30, 41, 59);
    public static readonly Color LinkUp = Color.FromArgb(22, 163, 116);
    public static readonly Color LinkWarn = Color.FromArgb(234, 88, 12);
    public static readonly Color LinkDown = Color.FromArgb(220, 38, 38);
    public static readonly Color Header = Color.FromArgb(39, 71, 107); // lacivert pencere başlığı
    public static readonly Color Border = Color.FromArgb(197, 209, 221);
    public static readonly Color Muted = Color.FromArgb(100, 116, 139);
    public static readonly Color AccentSoft = Color.FromArgb(219, 234, 254);
    public static readonly Color SuccessSoft = Color.FromArgb(220, 252, 231);
    public static readonly Color WarnSoft = Color.FromArgb(254, 243, 199);
    public static readonly Color DangerSoft = Color.FromArgb(254, 226, 226);
    public static readonly Color Warn = Color.FromArgb(180, 83, 9);
    public static readonly Color Success = Color.FromArgb(21, 128, 61);

    public static Color ForDevice(DeviceType t) => t switch
    {
        DeviceType.Router => Color.FromArgb(62, 105, 145),
        DeviceType.SwitchL2 => Color.FromArgb(74, 120, 160),
        DeviceType.SwitchL3 => Color.FromArgb(46, 139, 110),
        DeviceType.Hub or DeviceType.AccessPoint => Color.FromArgb(100, 116, 139),
        DeviceType.Firewall => Color.FromArgb(200, 60, 50),
        DeviceType.Server => Color.FromArgb(80, 98, 122),
        _ => Color.FromArgb(88, 110, 138),
    };

    public static Color ForProtocol(ProtocolType p) => p switch
    {
        ProtocolType.Arp => Color.FromArgb(250, 204, 21),
        ProtocolType.Icmp or ProtocolType.IcmpV6 => Color.FromArgb(79, 211, 199),
        ProtocolType.Dns => Color.FromArgb(56, 189, 248),
        ProtocolType.Dhcp => Color.FromArgb(251, 146, 60),
        ProtocolType.Tcp => Color.FromArgb(74, 222, 128),
        ProtocolType.Ndp => Color.FromArgb(110, 231, 183),
        ProtocolType.Tftp or ProtocolType.Ftp => Color.FromArgb(196, 181, 253),
        ProtocolType.Aaa or ProtocolType.Ppp => Color.FromArgb(253, 186, 116),
        ProtocolType.Smtp or ProtocolType.Pop3 => Color.FromArgb(249, 168, 212),
        ProtocolType.Ntp or ProtocolType.Syslog => Color.FromArgb(165, 243, 252),
        ProtocolType.Http => Color.FromArgb(96, 165, 250),
        _ => Color.Silver,
    };

    public static string Abbrev(DeviceType t) => t switch
    {
        DeviceType.Router => "R", DeviceType.SwitchL2 => "SW", DeviceType.SwitchL3 => "L3",
        DeviceType.Hub => "HUB", DeviceType.Firewall => "FW", DeviceType.AccessPoint => "AP",
        DeviceType.Pc => "PC", DeviceType.Laptop => "LT", DeviceType.Printer => "PRN", _ => "SRV",
    };

    public static string DeviceName(DeviceType t) => t switch
    {
        DeviceType.Router => "Yönlendirici", DeviceType.SwitchL2 => "Anahtar", DeviceType.SwitchL3 => "L3 Anahtar", DeviceType.Hub => "Hub",
        DeviceType.Firewall => "Güvenlik Duvarı", DeviceType.Pc => "Bilgisayar", DeviceType.Laptop => "Dizüstü", DeviceType.Server => "Sunucu", DeviceType.Printer => "Yazıcı",
        DeviceType.AccessPoint => "Erişim Noktası", _ => t.ToString(),
    };

    public static string CableName(CableType c) => c switch
    {
        CableType.CopperStraightThrough => "Düz kablo", CableType.CopperCrossOver => "Çapraz kablo", CableType.SerialDCE => "Seri DCE",
        CableType.SerialDTE => "Seri DTE", CableType.Fiber => "Fiber", CableType.Console => "Konsol", CableType.Wireless => "Kablosuz", _ => c.ToString(),
    };

    public static string LinkName(LinkState s) => s switch
    {
        LinkState.Up => "Açık", LinkState.Down => "Kapalı", LinkState.MediaMismatch => "Yanlış kablo/ortam", LinkState.NativeVlanMismatch => "Native VLAN uyuşmazlığı", _ => s.ToString(),
    };

    public static string ShortPort(string name) =>
        name.Replace("GigabitEthernet", "Gi").Replace("FastEthernet", "Fa").Replace("Serial", "Se");

    public static RichTextBox ConsoleBox() => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, WordWrap = false,
        BackColor = Nav, ForeColor = Color.FromArgb(226, 232, 240), Font = UiFont("Cascadia Mono", 9.5f),
    };

    /// <summary>Başlık + "etiket | kontrol" satırlarından oluşan form bölümü.</summary>
    public static TableLayoutPanel FieldTable(string title, IEnumerable<(string Label, Control Control)> rows, string? subtitle = null)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = Space(0, 0, 0, 14) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(170)));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var header = new Label { Text = title, AutoSize = true, Font = UiFont("Segoe UI", 13f, FontStyle.Bold), ForeColor = Text, Margin = new Padding(3, 3, 3, subtitle is null ? 12 : 2) };
        t.Controls.Add(header, 0, 0);
        t.SetColumnSpan(header, 2);
        int row = 1;
        if (subtitle is not null)
        {
            var sub = new Label { Text = subtitle, AutoSize = true, ForeColor = Muted, Margin = Space(3, 0, 3, 12) };
            t.Controls.Add(sub, 0, row);
            t.SetColumnSpan(sub, 2);
            row++;
        }
        foreach (var (label, control) in rows)
        {
            if (control is Card)
            {
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                t.Controls.Add(control, 0, row++);
                t.SetColumnSpan(control, 2);
                continue;
            }
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = Space(3, 7, 3, 3) }, 0, row);
            control.Anchor = AnchorStyles.Left;
            t.Controls.Add(control, 1, row++);
        }
        return t;
    }

    /// <summary>Metin kutusu odaktan çıkınca veya Enter'a basılınca uygular.</summary>
    public static void OnCommit(TextBox box, Action commit)
    {
        box.Validated += (_, _) => commit();
        box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; commit(); } };
    }

    public static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static Button PrimaryButton(string text, Size size, EventHandler onClick, Color? color = null)
    {
        var b = FlatButton(text, size, onClick);
        b.BackColor = color ?? Accent;
        b.ForeColor = Color.White;
        b.FlatAppearance.BorderColor = b.BackColor;
        b.Font = UiFont("Segoe UI", 9.5f, FontStyle.Bold);
        return b;
    }

    /// <summary>Renkli kenarlı ikincil buton (Auto-Assign mavi, Detect Conflicts turuncu...).</summary>
    public static Button OutlineButton(string text, Size size, EventHandler onClick, Color color)
    {
        var b = FlatButton(text, size, onClick);
        b.ForeColor = color;
        b.FlatAppearance.BorderColor = color;
        return b;
    }

    /// <summary>Tasarım tablosu: düz başlık, yatay çizgiler, ferah satırlar, açık mavi seçim.</summary>
    public static T StyleGrid<T>(T g) where T : DataGridView
    {
        g.BorderStyle = BorderStyle.None;
        g.BackgroundColor = Color.White;
        // Otomatik sütun adları ("AğGeçidi", "MaxKullanıcı") okunur başlığa çevrilir
        g.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewColumn c in g.Columns)
                c.HeaderText = System.Text.RegularExpressions.Regex.Replace(c.HeaderText, @"(\p{Ll})(\p{Lu})", "$1 $2");
        };
        g.EnableHeadersVisualStyles = false;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.GridColor = Border;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = Px(36);
        g.RowTemplate.Height = Px(32);
        g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Panel, ForeColor = Text, Font = UiFont("Segoe UI", 9.5f, FontStyle.Bold),
            Padding = Space(6, 0, 0, 0), SelectionBackColor = Panel, SelectionForeColor = Text,
        };
        g.DefaultCellStyle.Padding = Space(6, 0, 0, 0);
        g.DefaultCellStyle.ForeColor = Text;
        g.DefaultCellStyle.SelectionBackColor = AccentSoft;
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.RowHeadersDefaultCellStyle.BackColor = Color.White;
        g.RowHeadersDefaultCellStyle.SelectionBackColor = AccentSoft;
        g.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        return g;
    }

    /// <summary>Tasarımdaki gibi bölümleri dikey çizgiyle ayrılmış durum çubuğu.</summary>
    public static StatusStrip StatusBar(params ToolStripStatusLabel[] items)
    {
        var strip = new StatusStrip { BackColor = Panel, SizingGrip = false, Padding = Space(8, 2, 8, 2), Font = UiFont("Segoe UI", 9f) };
        for (int i = 0; i < items.Length; i++)
        {
            items[i].Margin = Space(8, 3, 8, 2);
            if (i > 0) { items[i].BorderSides = ToolStripStatusLabelBorderSides.Left; items[i].BorderStyle = Border3DStyle.Etched; }
        }
        strip.Items.AddRange(items);
        return strip;
    }

    /// <summary>Lacivert pencere içi başlık şeridi (PDU Information, Desktop...).</summary>
    public static Panel HeaderBar(string title, out Label titleLabel, int height = 56)
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = Px(height), BackColor = Header, Padding = Space(20, 0, 20, 0) };
        titleLabel = new Label { Text = title, Dock = DockStyle.Fill, ForeColor = Color.White, Font = UiFont("Segoe UI", 14f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        bar.Controls.Add(titleLabel);
        return bar;
    }

    public static Label Heading(string text, float size = 13f) => new()
    {
        Text = text, AutoSize = true, Font = UiFont("Segoe UI", size, FontStyle.Bold), ForeColor = Text, Margin = Space(0, 0, 0, 2),
    };

    public static Label Subtle(string text) => new() { Text = text, AutoSize = true, ForeColor = Muted, Margin = Space(0, 0, 0, 8) };

    /// <summary>Zorluk rozeti renkleri: Beginner yeşil, Intermediate amber, Advanced mor.</summary>
    public static (Color Fore, Color Back) DifficultyColors(string difficulty) =>
        difficulty.StartsWith("Advanced") ? (Color.FromArgb(109, 40, 217), Color.FromArgb(237, 233, 254))
        : difficulty.StartsWith("Intermediate") ? (Warn, WarnSoft)
        : difficulty.Length == 0 ? (Muted, Panel)
        : (Success, SuccessSoft);

    public static Button FlatButton(string text, Size size, EventHandler onClick)
    {
        var b = new StudioButton
        {
            Text = text, Size = size, FlatStyle = FlatStyle.Flat, BackColor = Color.White,
            ForeColor = Text, Margin = Space(4), Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        b.Click += onClick;
        return b;
    }
}
