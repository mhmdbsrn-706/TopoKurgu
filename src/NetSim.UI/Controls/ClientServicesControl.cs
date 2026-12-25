using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.UI.Theme;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Controls;

internal sealed class ClientServicesControl : UserControl
{
    public ClientServicesControl(Device device, Project project, SimulationEngine engine, string initial,
        Action changed, Action<IReadOnlyList<SimulationEvent>> traffic)
    {
        Dock = DockStyle.Fill;
        var form = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = Space(16), BackColor = Color.White };
        var log = ConsoleBox();
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        split.Controls.Add(form, 0, 0);
        split.Controls.Add(log, 1, 0);
        Controls.Add(split);
        var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(310), AccessibleName = "İstemci hizmeti" };
        picker.Items.AddRange(["E-posta", "Çevirmeli Ağ", "Kablosuz", "FTP", "TFTP", "SYSLOG", "AAA", "NTP", "Yazıcı"]);
        var host = new TextBox { PlaceholderText = "Sunucu IPv4, IPv6 veya DNS adı", Width = Px(315), AccessibleName = "Sunucu" };
        var user = new TextBox { Width = Px(315), AccessibleName = "Kullanıcı", PlaceholderText = "Laboratuvar hesabı" };
        var password = new TextBox { Width = Px(315), AccessibleName = "Parola", UseSystemPasswordChar = true };
        var name = new TextBox { Width = Px(315), AccessibleName = "Hedef" };
        var subject = new TextBox { Width = Px(315), AccessibleName = "Konu" };
        var data = new TextBox { Width = Px(315), Height = Px(95), Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, AccessibleName = "İçerik" };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(135)));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var heading = new Label { Dock = DockStyle.Top, Height = Px(44), Font = UiFont("Segoe UI", 13f, FontStyle.Bold), ForeColor = Header };
        form.Controls.Add(buttons);
        form.Controls.Add(table);
        form.Controls.Add(heading);
        void ShowResult(ServiceResult r)
        {
            log.AppendText($"\n{(r.Success ? "✓" : "×")}  {r.Message}\n");
            log.ScrollToCaret();
            if (r.Success) changed();
            if (r.Events.Count > 0) traffic(r.Events);
        }
        void SelectService()
        {
            string mode = picker.Text;
            form.SuspendLayout();
            foreach (Control c in table.Controls.OfType<Label>().ToArray()) c.Dispose();
            table.Controls.Clear();
            while (buttons.Controls.Count != 0) buttons.Controls[0].Dispose();
            int row = 0;
            void Field(string caption, Control control)
            {
                table.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = Space(0, 8, 4, 5) }, 0, row);
                control.Margin = Space(0, 4, 0, 6);
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                table.Controls.Add(control, 1, row++);
            }
            void ActionButton(string caption, Func<ServiceResult> action)
            {
                var size = UiSize(146, 38);
                EventHandler click = (_, _) => ShowResult(action());
                buttons.Controls.Add(buttons.Controls.Count == 0 ? PrimaryButton(caption, size, click) : FlatButton(caption, size, click));
            }
            ServiceResult Send(ProtocolType type, string op) =>
                engine.Request(device, host.Text.Trim(), new(type, op, user.Text.Trim(), password.Text, name.Text.Trim(), data.Text, subject.Text));
            heading.Text = mode + " • İstemci";
            log.Text = "TopoKurgu • " + mode + "\n";
            name.Clear(); data.Clear(); subject.Clear(); password.Clear();
            Field("Hizmet", picker);
            if (mode is "Çevirmeli Ağ" or "Kablosuz")
            {
                bool wifi = mode == "Kablosuz";
                var type = wifi ? CableType.Wireless : CableType.DialUp;
                Field(wifi ? "SSID" : "Numara", name);
                if (!wifi) Field("Kullanıcı", user);
                Field(wifi ? "Anahtar" : "Parola", password);
                ActionButton("Bağlan", () => wifi ? engine.JoinWifi(device, name.Text.Trim(), password.Text)
                    : engine.Dial(device, name.Text.Trim(), user.Text.Trim(), password.Text));
                ActionButton("Bağlantıyı kes", () => engine.Disconnect(device, type));
                log.AppendText(wifi ? "Erişim noktasında Ayarlar bölümünden SSID belirleyin.\n" : "Sunucuda PPP servisini açıp bir numara ve hesap tanımlayın.\n");
                foreach (var link in project.LinksOf(device).Where(l => l.CableType == type))
                {
                    var local = device.Interfaces.First(i => link.Touches(i.InterfaceId));
                    var peer = project.FindInterfaceOwner(link.PeerOf(local.InterfaceId));
                    log.AppendText($"Bağlantı • {peer?.Device.Hostname}  {peer?.Interface.IpAddress}\n");
                }
            }
            else
            {
                if (mode != "Yazıcı" || device.Type != DeviceType.Printer) Field("Sunucu", host);
                if (mode is "E-posta" or "FTP" or "AAA")
                {
                    Field("Kullanıcı", user);
                    Field("Parola", password);
                    log.AppendText("Yalnızca deneme hesabı kullanın.\n");
                }
                switch (mode)
                {
                    case "E-posta":
                        Field("Alıcı", name); Field("Konu", subject); Field("İleti", data);
                        ActionButton("Gönder", () => Send(ProtocolType.Smtp, "SEND"));
                        ActionButton("Gelen kutusu", () => Send(ProtocolType.Pop3, "RETR"));
                        break;
                    case "FTP": case "TFTP":
                        var protocol = mode == "FTP" ? ProtocolType.Ftp : ProtocolType.Tftp;
                        Field("Dosya adı", name); Field("İçerik", data);
                        ActionButton("İndir", () => { var r = Send(protocol, "GET"); if (r.Success) data.Text = r.Body; return r; });
                        ActionButton("Yükle", () => Send(protocol, "PUT"));
                        if (mode == "FTP") ActionButton("Listele", () => Send(protocol, "LIST"));
                        break;
                    case "AAA": ActionButton("Doğrula", () => Send(ProtocolType.Aaa, "LOGIN")); break;
                    case "NTP":
                        log.AppendText($"Cihaz saati • {DateTimeOffset.UtcNow.AddSeconds(device.ClockOffsetSeconds):u}\n");
                        ActionButton("Saati eşitle", () => Send(ProtocolType.Ntp, "SYNC")); break;
                    case "SYSLOG":
                        Field("Günlük", data);
                        ActionButton("Kaydı gönder", () => Send(ProtocolType.Syslog, "LOG")); break;
                    case "Yazıcı" when device.Type == DeviceType.Printer:
                        log.AppendText(string.Join("\n", device.PrintQueue));
                        ActionButton("Sıradakini işle", () =>
                        {
                            if (device.PrintQueue.Count == 0 || !device.PowerOn) return new(false, "Kuyruk boş veya yazıcı kapalı.", []);
                            var job = device.PrintQueue[0];
                            device.PrintQueue.RemoveAt(0);
                            return new(true, $"İş tamamlandı • {job}", []);
                        });
                        break;
                    case "Yazıcı":
                        Field("Belge", data);
                        ActionButton("Yazdır", () => Send(ProtocolType.Print, "PRINT")); break;
                }
            }
            form.ResumeLayout(true);
        }
        picker.SelectedIndexChanged += (_, _) => SelectService();
        picker.SelectedItem = initial;
        Disposed += (_, _) =>
        {
            foreach (Control c in new Control[] { host, user, password, name, subject, data }) c.Dispose();
        };
    }
}
