using System.Text;
using NetSim.Core.Validation;
using NetSim.UI.Theme;

namespace NetSim.UI.Forms;

/// <summary>Bonus: VLSM Planner. Ana ağ + (ad, host sayısı) listesi → hizalı alt ağlar.</summary>
public sealed class VlsmPlannerForm : StudioForm
{
    private readonly TextBox _base = new() { Text = "192.168.10.0/24", Width = Px(180), Margin = Space(3, 8, 12, 3) };
    private readonly DataGridView _input = ThemePalette.StyleGrid(new DataGridView
    {
        Dock = DockStyle.Fill, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
    });
    private readonly DataGridView _output = ThemePalette.StyleGrid(new DataGridView
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
    });
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = Px(30), Padding = Space(16, 7, 0, 0), BackColor = ThemePalette.Panel };
    private List<VlsmSubnet> _result = new();

    public VlsmPlannerForm()
    {
        Text = "VLSM Planlayıcı";
        Size = UiSize(1320, 600);
        MinimumSize = UiSize(760, 420);
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 9.5f);

        _input.Columns.Add("Name", "Alt ağ adı");
        _input.Columns.Add("Hosts", "Host sayısı");
        foreach (var (name, hosts) in new[] { ("LAN-A", 100), ("LAN-B", 50), ("LAN-C", 20), ("WAN", 2) }) _input.Rows.Add(name, hosts);

        BackColor = ThemePalette.Canvas;
        _base.Font = UiFont("Segoe UI", 11f);
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(64), Padding = Space(16, 12, 16, 8), BackColor = Color.White };
        top.Paint += (_, e) => { using var pen = new Pen(ThemePalette.Border); e.Graphics.DrawLine(pen, 0, top.Height - 1, top.Width, top.Height - 1); };
        top.Controls.Add(new Label { Text = "VLSM Alt Ağ Planlayıcı", AutoSize = true, Font = UiFont("Segoe UI", 14f, FontStyle.Bold), ForeColor = ThemePalette.Text, Margin = Space(0, 6, 28, 0) });
        top.Controls.Add(new Label { Text = "Ana ağ (CIDR):", AutoSize = true, Margin = Space(3, 11, 3, 3) });
        top.Controls.Add(_base);
        top.Controls.Add(ThemePalette.PrimaryButton("Hesapla", UiSize(110, 36), (_, _) => Calculate()));
        top.Controls.Add(ThemePalette.FlatButton("⤓  CSV Olarak Kaydet", UiSize(130, 36), (_, _) => ExportCsv()));

        var split = new SplitContainer { Size = UiSize(960, 440), SplitterDistance = Px(320), FixedPanel = FixedPanel.Panel1, Dock = DockStyle.Fill, BackColor = ThemePalette.Canvas, SplitterWidth = 14 };
        split.Panel1.Controls.Add(Section("Gereksinimler", "Satır ekleyebilirsiniz", _input));
        split.Panel2.Controls.Add(Section("Ayrılan Alt Ağlar", "Büyükten küçüğe, sınıra hizalı", _output));
        var body = new Panel { Dock = DockStyle.Fill, Padding = Space(16) };
        body.Controls.Add(split);

        Controls.Add(body);
        Controls.Add(top);
        Controls.Add(_status);
        Calculate();
    }

    private static Card Section(string title, string subtitle, Control content)
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = Space(16, 12, 16, 12) };
        var head = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Padding = Space(0, 0, 0, 8) };
        head.Controls.Add(ThemePalette.Heading(title, 12f));
        head.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = ThemePalette.Muted });
        card.Controls.Add(content);
        card.Controls.Add(head);
        return card;
    }

    private void Calculate()
    {
        _input.EndEdit();
        var requirements = new List<VlsmRequirement>();
        foreach (DataGridViewRow row in _input.Rows)
        {
            if (row.IsNewRow) continue;
            var name = row.Cells[0].Value?.ToString()?.Trim() ?? "";
            var hostsText = row.Cells[1].Value?.ToString() ?? "";
            if (name.Length == 0 && hostsText.Length == 0) continue;
            if (!int.TryParse(hostsText, out var hosts)) { Show($"'{name}': host sayısı tam sayı olmalı.", error: true); return; }
            requirements.Add(new VlsmRequirement(name, hosts));
        }
        if (VlsmPlanner.Plan(_base.Text, requirements, out _result) is { } message) { Show(message, error: true); return; }

        _output.DataSource = _result.Select(s => new
        {
            Ad = s.Name, İstenen = s.RequestedHosts, Kullanılabilir = s.UsableHosts, Ağ = s.Cidr, Maske = IpMath.FormatIpv4(s.Mask),
            İlk_Host = s.FirstHost, Son_Host = s.LastHost, Broadcast = IpMath.FormatIpv4(s.Broadcast),
        }).ToList();
        long used = _result.Sum(s => (long)s.UsableHosts + 2);
        Show($"{_result.Count} alt ağ ayrıldı; ana ağın {used} adresi kullanıldı.", error: false);
    }

    private void Show(string text, bool error)
    {
        if (error) { _output.DataSource = null; _result = new(); }
        _status.Text = text;
        _status.ForeColor = error ? ThemePalette.LinkDown : ThemePalette.Text;
    }

    private void ExportCsv()
    {
        if (_result.Count == 0) return;
        using var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "vlsm.csv" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(dlg.FileName, VlsmPlanner.ToCsv(_result, Lang.T), new UTF8Encoding(true)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Lang.Alert(this, ex.Message, "Kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
