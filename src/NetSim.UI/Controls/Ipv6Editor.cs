using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.UI.Theme;

namespace NetSim.UI.Controls;

internal static class Ipv6Editor
{
    public static Card Build(Device device, NetworkInterface nic, SimulationEngine engine, Action changed,
        Action<IReadOnlyList<SimulationEvent>> traffic)
    {
        var card = new Card { AutoSize = true, Padding = Space(10, 6, 10, 6), BackColor = ThemePalette.Canvas };
        var auto = new RadioButton { Text = "Otomatik", AutoSize = true, Checked = nic.Ipv6Auto };
        var manual = new RadioButton { Text = "Statik", AutoSize = true, Checked = !nic.Ipv6Auto && nic.Ipv6Address != null };
        var off = new RadioButton { Text = "Atanmamış", AutoSize = true, Checked = nic.Ipv6Address == null && !nic.Ipv6Auto };
        var address = new TextBox { Width = Px(300), PlaceholderText = "2001:db8:1::10/64", AccessibleName = "IPv6 adresi ve öneki" };
        var gateway = new TextBox { Width = Px(300), PlaceholderText = "İsteğe bağlı", AccessibleName = "IPv6 ağ geçidi" };
        var status = new Label { Dock = DockStyle.Top, AutoSize = true, MaximumSize = UiSize(410, 0) };
        void RefreshFields()
        {
            address.Text = nic.Ipv6Address == null ? "" : $"{nic.Ipv6Address}/{nic.Ipv6Prefix}";
            gateway.Text = nic.Ipv6Gateway ?? "";
        }
        RefreshFields();
        address.ReadOnly = gateway.ReadOnly = !manual.Checked;
        manual.CheckedChanged += (_, _) => address.ReadOnly = gateway.ReadOnly = !manual.Checked;
        var save = ThemePalette.FlatButton("IPv6 Uygula", UiSize(125, 32), (_, _) =>
        {
            string? error = null;
            if (off.Checked) Ipv6.Clear(nic);
            else if (manual.Checked) error = engine.Configure6(device, nic, address.Text, gateway.Text.Trim());
            else
            {
                var result = engine.AutoConfigure6(device, nic);
                if (result.Events.Count > 0) traffic(result.Events);
                if (!result.Success) error = result.Message;
            }
            status.ForeColor = error == null ? ThemePalette.Success : ThemePalette.LinkDown;
            status.Text = error ?? "IPv6 ayarları kaydedildi.";
            if (error == null) { RefreshFields(); changed(); }
        });
        FlowLayoutPanel Line(string label, params Control[] fields)
        {
            var line = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
            line.Controls.Add(new Label { Text = label, Width = Px(105), Height = Px(30), TextAlign = ContentAlignment.MiddleLeft });
            line.Controls.AddRange(fields);
            return line;
        }
        card.Controls.Add(status);
        card.Controls.Add(Line("Ağ Geçidi", gateway));
        card.Controls.Add(Line("Adres / Önek", address));
        var modes = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
        modes.Controls.AddRange([new Label { Text = "IPv6", AutoSize = true, Font = UiFont("Segoe UI", 10f, FontStyle.Bold) }, auto, manual, off, save]);
        card.Controls.Add(modes);
        return card;
    }
}
