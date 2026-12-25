using NetSim.UI.Controls;
using NetSim.UI.Theme;

namespace NetSim.UI.Forms;

public sealed class ClusterForm : StudioForm
{
    public ClusterForm(TopologyCanvasControl canvas)
    {
        var project = canvas.Project!;
        Text = "Cihaz kümeleri";
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 10f);
        Size = UiSize(590, 575);
        MinimumSize = UiSize(530, 440);
        BackColor = Color.White;
        Padding = Space(18, 12, 18, 10);
        var choice = new ComboBox { AccessibleName = "Küme seçimi", DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(235) };
        var title = new TextBox { AccessibleName = "Küme adı", PlaceholderText = "Küme adı", Width = Px(213), MaxLength = 36 };
        var members = new CheckedListBox { Dock = DockStyle.Fill, AccessibleName = "Küme üyeleri", CheckOnClick = true,
            BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
        var status = new Label { Dock = DockStyle.Bottom, Height = Px(55), ForeColor = ThemePalette.Muted, TextAlign = ContentAlignment.MiddleLeft };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(54) };
        top.Controls.AddRange([choice, title]);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(48) };
        var names = project.Devices.Select(d => d.ClusterName).OfType<string>().Distinct().Order().ToArray();
        choice.Items.Add("Yeni küme");
        choice.Items.AddRange(names);
        void UpdateHint(int count)
        {
            status.ForeColor = ThemePalette.Muted;
            status.Text = $"{count} cihaz seçildi. Başka bir kümedeki cihazlar listelenmez.";
        }
        members.ItemCheck += (_, e) => UpdateHint(members.CheckedItems.Count + (e.NewValue == CheckState.Checked ? 1 : -1));
        title.TextChanged += (_, _) => UpdateHint(members.CheckedItems.Count);
        string? Existing() => choice.SelectedIndex > 0 ? names[choice.SelectedIndex - 1] : null;
        void Apply(bool remove)
        {
            try
            {
                canvas.SetCluster(Existing(), remove ? null : title.Text,
                    remove ? [] : members.CheckedItems.Cast<string>().Select(item => project.FindDevice(item)!));
                DialogResult = DialogResult.OK;
            }
            catch (ArgumentException ex) { status.ForeColor = Color.Firebrick; status.Text = ex.Message; }
        }
        var save = ThemePalette.PrimaryButton("Kümeyi uygula", UiSize(160, 37), (_, _) => Apply(false));
        var ungroup = ThemePalette.FlatButton("Kümeyi çöz", UiSize(142, 37), (_, _) => Apply(true));
        var cancel = ThemePalette.FlatButton("Vazgeç", UiSize(114, 37), (_, _) => DialogResult = DialogResult.Cancel);
        bar.Controls.AddRange([save, ungroup, cancel]);
        choice.SelectedIndexChanged += (_, _) =>
        {
            var existing = Existing();
            ungroup.Enabled = existing != null;
            members.Items.Clear();
            title.Text = existing ?? "";
            foreach (var d in project.Devices.Where(d => d.ClusterName == null || d.ClusterName == existing))
                members.Items.Add(d.Hostname, existing != null ? d.ClusterName == existing : d == canvas.Selected);
            UpdateHint(members.CheckedItems.Count);
        };
        choice.SelectedIndex = Array.IndexOf(names, canvas.Selected?.ClusterName) + 1;
        Controls.AddRange([members, top, status, bar]);
        AcceptButton = save;
        CancelButton = cancel;
    }
}
