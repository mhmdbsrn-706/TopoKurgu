using NetSim.Core.Models;
using NetSim.Core.Validation;
using NetSim.UI.Theme;

namespace NetSim.UI.Controls;

internal static class DeviceOverview
{
    public static Control Build(Device device, Project project, bool physical, Action changed)
    {
        var body = new Panel { Dock = DockStyle.Fill, Padding = Space(18), BackColor = ThemePalette.Canvas };
        var top = new Card { Dock = DockStyle.Top, Height = Px(145), Padding = Space(180, 12, 16, 12) };
        top.Paint += (_, e) => Ui.DrawDevice(e.Graphics, new RectangleF(28, 24, 124, 92), device.Type, device.PowerOn);
        var power = new ToggleSwitch { Checked = device.PowerOn };
        power.CheckedChanged += (_, _) => { device.PowerOn = power.Checked; top.Invalidate(); changed(); };
        var host = new TextBox { Width = Px(330), Text = device.Hostname };
        ThemePalette.OnCommit(host, () =>
        {
            if (device.Hostname == host.Text.Trim()) return;
            if (TopologyValidator.CheckHostname(project, device, host.Text) is { } error)
            {
                Lang.Alert(body, error, "Cihaz adı");
                host.Text = device.Hostname;
                return;
            }
            device.Hostname = host.Text.Trim();
            changed();
        });
        top.Controls.Add(ThemePalette.FieldTable($"{ThemePalette.DeviceName(device.Type)}   •   {device.ModelCode}",
            [("Cihaz Adı", host), ("Güç", power)]));
        var grid = ThemePalette.StyleGrid(new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect
        });
        void RefreshGrid()
        {
            if (physical)
                grid.DataSource = device.Interfaces.Where(i => i.ParentInterfaceName == null).Select(i =>
                {
                    var link = project.FindLink(i.InterfaceId);
                    return new { Port = i.Name, Ortam = i.Media, Hız = $"{i.BandwidthMbps} Mbps",
                        Kablo = link == null ? "—" : ThemePalette.CableName(link.CableType),
                        KarşıCihaz = link == null ? "—" : project.FindInterfaceOwner(link.PeerOf(i.InterfaceId))?.Device.Hostname,
                        Durum = link == null ? "Boş" : ThemePalette.LinkName(CableCompatibility.EvaluateLink(project, link)) };
                }).ToList();
            else grid.DataSource = device.Interfaces.Select(i => new { Port = i.Name, MAC = i.MacAddress, IPv4 = i.IpAddress, IPv6 = i.Ipv6Address == null ? "—" : $"{i.Ipv6Address}/{i.Ipv6Prefix}", Maske = i.SubnetMask, AğGeçidi = i.DefaultGateway, VLAN = i.EncapsulationVlan?.ToString() ?? (device.IsSwitch ? i.AccessVlanId.ToString() : "—") }).ToList();
        }
        RefreshGrid();
        power.CheckedChanged += (_, _) => RefreshGrid();
        body.Controls.Add(grid);
        body.Controls.Add(new Label { Text = physical ? "Fiziksel Portlar" : "Arayüz Öznitelikleri", Dock = DockStyle.Top, Height = Px(48), TextAlign = ContentAlignment.MiddleLeft, Font = UiFont("Segoe UI", 12, FontStyle.Bold) });
        body.Controls.Add(top);
        return body;
    }
}
