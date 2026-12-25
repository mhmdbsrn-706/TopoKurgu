using NetSim.Core.Cli;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.UI.Theme;

namespace NetSim.UI.Forms;

/// <summary>Packet Tracer Inspect (büyüteç): cihazın ARP / MAC / yönlendirme tablolarını salt okunur gösterir.</summary>
public sealed class InspectForm : StudioForm
{
    public InspectForm(Device device, Project project, SimulationEngine engine)
    {
        Text = $"İncele — {device.Hostname}";
        Size = UiSize(760, 520);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.White;
        Font = UiFont("Segoe UI", 9.5f);

        // Tablolar, CLI'nin show komutlarıyla aynı kaynaktan üretilir (tek doğruluk kaynağı).
        Func<string, string> run;
        (string Title, string Command)[] pages;
        if (device.IsHost)
        {
            var host = new HostCommandSession(device, engine);
            run = c => host.Execute(c).Output;
            pages = [("IP Yapılandırması", "ipconfig /all"), ("ARP Tablosu", "arp -a")];
        }
        else
        {
            var cli = new TerminalSession(device, project, engine);
            cli.Execute("enable");
            run = c => cli.Execute(c).Output;
            pages = device.IsRouter && device.IsSwitch
                ? [("MAC", "show mac address-table"), ("VLAN", "show vlan brief"), ("STP", "show spanning-tree"), ("Rotalar", "show ip route"), ("ARP", "show arp"), ("Arayüzler", "show ip interface brief")]
                : device.IsRouter
                ? [("Yönlendirme Tablosu", "show ip route"), ("ARP Tablosu", "show arp"), ("Arayüzler", "show ip interface brief"), ("Protokoller", "show ip protocols"), ("DHCP", "show ip dhcp binding")]
                : [("MAC Tablosu", "show mac address-table"), ("VLAN", "show vlan brief"), ("STP", "show spanning-tree"), ("Komşular (CDP)", "show cdp neighbors")];
        }

        var box = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
            Font = UiFont("Consolas", 10f), BackColor = Color.White, BorderStyle = BorderStyle.None,
        };
        var tabs = new TabStrip(pages.Select(p => p.Title).ToArray());
        tabs.Selected += i =>
        {
            box.Text = $"{device.Hostname}# {pages[i].Command}\r\n\r\n{run(pages[i].Command).Replace("\n", "\r\n")}";
            box.Select(0, 0); // odaklanınca tüm metin seçili görünmesin
        };
        var refresh = ThemePalette.OutlineButton("⟳  Yenile", UiSize(110, 34), (_, _) => tabs.Select(tabs.Index), ThemePalette.Accent);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(50), FlowDirection = FlowDirection.RightToLeft, Padding = Space(0, 8, 12, 0) };
        bar.Controls.Add(refresh);
        var body = new Panel { Dock = DockStyle.Fill, Padding = Space(14, 10, 14, 0) };
        body.Controls.Add(box);

        Controls.Add(body);
        Controls.Add(tabs);
        Controls.Add(bar);
        tabs.Select(0);
    }
}
