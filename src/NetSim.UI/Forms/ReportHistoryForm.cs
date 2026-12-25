using NetSim.Core.Models;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

public sealed class ReportHistoryForm : StudioForm
{
    private readonly Action refreshDetails;
    internal override void LanguageChanged() => refreshDetails();

    public ReportHistoryForm(Project project)
    {
        Text = "Geçmiş raporlar";
        Size = UiSize(920, 600);
        MinimumSize = UiSize(680, 440);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.White;
        Padding = Space(18, 12, 18, 12);
        Font = UiFont("Segoe UI", 10f);
        var list = new ListBox { Dock = DockStyle.Top, Height = Px(150), AccessibleName = "Kayıtlı raporlar", HorizontalScrollbar = true };
        var heading = Heading(project.Reports.Count == 0 ? "F8 sonuçlarında Geçmişe ekle seçeneğini kullanın." : "Değerlendirme geçmişi", 13f);
        heading.Dock = DockStyle.Top;
        heading.AutoSize = false;
        heading.Height = Px(45);
        var details = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None,
            BackColor = NetSim.UI.Theme.ThemePalette.Panel, ForeColor = NetSim.UI.Theme.ThemePalette.Text, Font = Font, DetectUrls = false, AccessibleName = "Rapor ayrıntısı" };
        foreach (var report in project.Reports) list.Items.Add(report.Summary());
        refreshDetails = () =>
        {
            if (list.SelectedIndex < 0) return;
            var report = project.Reports[list.SelectedIndex];
            var rows = new List<string> { report.SourceVersion == null ? "Yerel proje" : $"Kaynak SQL sürümü • {report.SourceVersion}", "" };
            foreach (var rule in report.Rules)
            {
                rows.Add($"{(rule.Passed ? "✓" : "×")}  {Lang.T(rule.Description)}   •   {(rule.Passed ? rule.Points : 0)} / {rule.Points}");
                rows.Add($"     {Lang.T(rule.Detail)}");
            }
            if (report.Diagnostics.Count > 0) { rows.Add(""); rows.Add("Tanılama"); rows.AddRange(report.Diagnostics.Select(line =>
                line.IndexOf(" • ", StringComparison.Ordinal) is int pos && pos >= 0 ? line[..(pos+3)] + Lang.T(line[(pos+3)..]) : Lang.T(line))); }
            details.Lines = rows.Select(Lang.T).ToArray();
        };
        list.SelectedIndexChanged += (_, _) => refreshDetails();
        if (list.Items.Count > 0) list.SelectedIndex = 0;
        var close = FlatButton("Kapat", UiSize(100, 38), (_, _) => Close());
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(49), FlowDirection = FlowDirection.RightToLeft };
        bar.Controls.Add(close);
        CancelButton = close;
        Controls.AddRange([details, list, heading, bar]);
    }
}
