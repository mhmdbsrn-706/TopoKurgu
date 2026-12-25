using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Simulation;
using NetSim.UI.Forms;

internal static partial class Program
{
    static void CheckStage6(Action<Form, string, Action> capture)
    {
        void Node(Form form, string text)
        {
            var tree = Children(form).OfType<TreeView>().Single(x => x.Visible);
            tree.SelectedNode = tree.Nodes.Cast<TreeNode>().SelectMany(n => n.Nodes.Cast<TreeNode>()).Single(n => n.Text == text);
            Application.DoEvents();
        }
        T Field<T>(Form form, string label) where T : Control =>
            Children(form).OfType<T>().Single(x => x.Visible && x.AccessibleName == label);
        var p = LabSeedFactory.Lab03();
        var r = p.FindDevice("R1");
        var pc = p.FindDevice("SRV-CORE");
        var engine = new SimulationEngine(p);
        using var config = new DeviceConfigForm(r, p, engine);
        capture(config, "acl", () =>
        {
            Node(config, "Erişim listeleri");
            Field<TextBox>(config, "Yeni ACL").Text = "WEB";
            Click(config, "Liste oluştur", true);
            Click(config, "Ekle", true);
            Field<ComboBox>(config, "ACL kararı").SelectedItem = "deny";
            Field<ComboBox>(config, "ACL protokolü").SelectedItem = "tcp";
            Field<TextBox>(config, "Port").Text = "80";
            Click(config, "Ekle", true);
            Click(config, "Bağla", true);
            bool Reachable() => engine.TcpConnect(pc, 0xc0a81414, 80).Success;
            if (!Reachable() || r.AccessLists.Single().Entries.Count != 2) throw new Exception("ACL oluşturma başarısız.");
            Click(config, "↑ Yukarı", true);
            if (Reachable() || engine.LastDropReason == null) throw new Exception("ACL sırası uygulanmadı.");
            var cli = new TerminalSession(r, p, engine);
            cli.Execute("en");
            cli.Execute("wr");
            cli.Execute("reload");
            if (Reachable() || !cli.Execute("show access-lists").Output.Contains("10 deny tcp any any eq 80"))
                throw new Exception("ACL yeniden başlatmada kayboldu.");
            Click(config, "Ayır", true);
            if (!Reachable()) throw new Exception("ACL ayrılmadı.");
            Click(config, "Bağla", true);
            Console.WriteLine("OK • Grafik ACL sırası, bağlama, ayırma, NVRAM ve CLI");
        });
        capture(config, "rip", () =>
        {
            Node(config, "RIP");
            Field<TextBox>(config, "Duyurulan ağlar").Text = "192.168.10.50";
            Children(config).OfType<CheckBox>().Single(x => x.Visible && x.Text.Contains("otomatik özetle")).Checked = true;
            Field<CheckedListBox>(config, "Pasif arayüzler").SetItemChecked(0, true);
            Click(config, "Uygula", true);
            if (r.Rip?.Networks.Single() != "192.168.10.0" || !r.Rip.AutoSummary || !r.Rip.Passive(r.Interfaces[0]))
                throw new Exception("RIP yapılandırma hatası.");
            Console.WriteLine("OK • RIP v2 özetleme, pasif arayüz ve ağ normalleştirme");
        });
        capture(config, "ospf", () =>
        {
            Node(config, "OSPF");
            Field<TextBox>(config, "Duyurulan ağlar").Lines = ["192.168.10.0 0.0.0.255 area 0", "192.168.20.0 0.0.0.255 area 2"];
            Field<TextBox>(config, "Router ID").Text = "1.2.3.4";
            Field<NumericUpDown>(config, "Referans bant genişliği").Value = 1000;
            Field<ComboBox>(config, "Varsayılan rota").SelectedIndex = 2;
            Click(config, "Uygula", true);
            if (r.Ospf?.Networks.Count != 2 || !r.Ospf.AlwaysDefault || r.Ospf.ReferenceBandwidth != 1000 || r.Ospf.RouterId != "1.2.3.4")
                throw new Exception("OSPF yapılandırma hatası.");
            Field<TextBox>(config, "Router ID").Text = "bozuk";
            Click(config, "Uygula", true);
            if (r.Ospf.RouterId != "1.2.3.4") throw new Exception("Geçersiz kimlik uygulandı.");
            Field<TextBox>(config, "Router ID").Text = "1.2.3.4";
            Click(config, "Uygula", true);
            Console.WriteLine("OK • Çok alanlı OSPF, varsayılan rota ve kimlik doğrulama");
        });
        capture(config, "terminal-settings", () =>
        {
            Node(config, "Uzak terminal");
            Field<TextBox>(config, "Terminal kullanıcısı").Text = "ders";
            Field<TextBox>(config, "Terminal parolası").Text = "test-demo";
            Click(config, "Erişimi uygula", true);
            if (r.RemoteAccount?.User != "ders" || Field<TextBox>(config, "Terminal parolası").TextLength != 0)
                throw new Exception("Uzak terminal yapılandırması başarısız.");
        });
        using var client = new PcDesktopForm(pc, p, engine);
        capture(client, "remote", () =>
        {
            Click(client, "Masaüstü", true);
            Click(client, "Terminal", true);
            Click(client, "Uzak terminal", true);
            Field<TextBox>(client, "Hedef IPv4").Text = "192.168.10.1";
            Field<TextBox>(client, "Kullanıcı adı").Text = "ders";
            var secret = Field<TextBox>(client, "Deneme parolası");
            secret.Text = "hatalı";
            Click(client, "Bağlan", true);
            if (!Children(client).OfType<Label>().Any(l => l.Visible && l.Text.Contains("reddedildi")))
                throw new Exception("Hatalı uzak erişim.");
            secret.Text = "test-demo";
            Click(client, "Bağlan", true);
            if (!Children(client).OfType<RichTextBox>().Any(b => b.Visible && b.Text.Contains("İzleyici")) || secret.TextLength != 0)
                throw new Exception("Terminal oturumu kurulamadı.");
            Console.WriteLine("OK • Uzak terminal giriş reddi ve izleyici oturumu");
        });
        Click(client, "Bağlantıyı kes", true);
    }
}
