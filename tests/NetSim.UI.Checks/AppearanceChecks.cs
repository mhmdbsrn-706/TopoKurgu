using NetSim.Core.Assessment;
using NetSim.Core.Enums;
using NetSim.Core.Simulation;
using NetSim.Data;
using NetSim.Data.Serialization;
using NetSim.UI.Controls;
using NetSim.UI.Forms;
using NetSim.UI.Theme;

internal static partial class Program
{
    static void CheckNativeDpi(string folder, Action<Form,string,Action> capture, int expected)
    {
        int system = UiScale.Dpi;
        var screens = new Dictionary<string,int>();
        void Record(string status) => File.WriteAllText(Path.Combine(folder, $"native-{expected}.json"),
            System.Text.Json.JsonSerializer.Serialize(new { status, expected, system, screens, utc = DateTime.UtcNow },
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Record("incomplete");
        if (system != expected)
        {
            Console.Error.WriteLine($"BLOCKED • Windows {system} DPI, expected {expected} DPI");
            Record("blocked");
            Environment.ExitCode = 2;
            return;
        }
        CheckAppearance(folder, (form, name, setup) =>
        {
            capture(form, name, setup);
            if (form.DeviceDpi != expected) throw new Exception($"{name} {form.DeviceDpi} DPI");
            screens.Add(name, form.DeviceDpi);
        }, false, expected);
        if (screens.Count < 17) throw new Exception("Missing screens");
        Record("passed");
    }

    static void CheckAppearance(string folder, Action<Form,string,Action> capture, bool windows96, int? native = null)
    {
        if (windows96 && UiScale.Dpi != 96) throw new Exception("Windows 96 DPI modu başlatılamadı.");
        var settings = Path.Combine(folder, "preferences-test.json");
        File.WriteAllText(settings, "{broken");
        StudioLook.Load(settings);
        void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
        void Pick(Form f, string name)
        {
            var menu = Children(f).OfType<MenuStrip>().Single();
            ((ToolStripMenuItem)menu.Items.Find(name, true).Single()).PerformClick();
            Application.DoEvents();
        }
        void Check(Form form, string key, Action setup = null)
        {
            capture(form, key, () =>
            {
                setup?.Invoke();
                Application.DoEvents();
                foreach (Control c in Children(form).Where(x => x.Visible))
                {
                    if (c is Label or Button && !c.Text.Contains("Merkez Kampüs ve Şube") && c.Text.IndexOfAny("ıİğĞÜüŞşÇçÖö".ToCharArray()) >= 0)
                        throw new Exception("Çevrilmeyen alan " + key + " " + c.Text);
                    if (c is Button b && b.Text.Length > 0 && b.Height < b.Font.Height)
                        throw new Exception($"{key} • {b.Text} yüksekliği {b.Height}/{b.Font.Height}");
                    if (c is DataGridView g)
                        Assert(g.BackgroundColor.GetBrightness() < .5f && g.DefaultCellStyle.ForeColor.GetBrightness() > .5f, key + " grid");
                    if (c is Panel or Button or TextBoxBase or TreeView or ListBox or ComboBox)
                        Assert(c.BackColor.GetBrightness() < .82f || c.BackColor.A == 0, $"{key} • {c.GetType()} {c.Name} {c.BackColor}");
                }
            });
        }
        var tmp = new LocalProjectStore(Path.Combine(folder, "test-library"));
        foreach (var dpi in native.HasValue ? new[] {native.Value} : windows96 ? new[] {96} : new[] {96, 120, 144})
        {
            if (!native.HasValue) typeof(UiScale).GetProperty("Dpi").SetValue(null, dpi);
            string id = "scale-" + dpi + "-";
            StudioLook.Set(false, false);
            using var hub = new StartHubForm(tmp) { WindowState = FormWindowState.Normal, Size = UiScale.UiSize(1490,870) };
            Check(hub, id + "home", () =>
            {
                Assert(hub.Text.Contains("Başlangıç Merkezi"), "TR");
                Pick(hub,"langEn");
                Assert(hub.Text.Contains("Start Center"), "EN");
                Pick(hub,"darkMode");
                Assert(StudioLook.Dark && StudioLook.English, "tema");
                var search = Children(hub).OfType<TextBox>().Single(x => x.PlaceholderText.Contains("Ctrl+K"));
                search.Text = "Single-area OSPF";
                Assert(Children(hub).OfType<Label>().Any(l => l.Visible && l.Text == search.Text), "EN lab");
                search.Clear();
            });
            string saved = File.ReadAllText(settings);
            StudioLook.Set(false, false);
            File.WriteAllText(settings, saved);
            StudioLook.Load(settings);
            Assert(StudioLook.Dark && StudioLook.English, "Tercihler");
            var p = CampusExample.Build();
            var engine = new SimulationEngine(p);
            var source = p.FindDevice("HQ-PC-01");
            var router = p.FindDevice("Core-Router-01");
            var events = engine.Ping(source, 0xac100a0a).Events;
            using var main = new MainWorkspaceForm(p, null, store: tmp) { WindowState = FormWindowState.Normal };
            main.Size = main.MinimumSize;
            var canvas = Children(main).OfType<TopologyCanvasControl>().Single();
            Check(main, id + "workspace", () =>
            {
                Assert(canvas.DarkCanvas, "tuval");
                var buttons = Children(main).OfType<Button>().Where(b => b.Visible && b.Text.Contains("Logical")).ToList();
                Assert(buttons.Count == 1 && buttons[0].Parent.ClientRectangle.Contains(buttons[0].Bounds), "Mantıksal düğme");
            });
            Check(main, id+"rack", () => Click(main,"Physical"));
            Check(main, id+"sim", () => {Click(main,"Logical");Click(main,"Simulation");
                foreach (var button in Children(main).OfType<Button>().Where(x => x.Visible && (x.Text == "Reset" || x.Text == "Connections")))
                    Assert(button.Parent.ClientRectangle.Contains(button.Bounds), "Kesilen düğme " + button.Text);});
            using var device = new DeviceConfigForm(router, p, engine);
            Check(device, id+"router", () => {
                var tree = Children(device).OfType<TreeView>().Single(t => t.Visible);
                tree.SelectedNode = tree.Nodes.Cast<TreeNode>().SelectMany(n => n.Nodes.Cast<TreeNode>()).Single(n => n.Text == "Erişim listeleri");
                var acl = Children(device).OfType<TextBox>().Single(b=> b.AccessibleName == "New ACL");
                acl.Text = "Kaydet";
                Pick(main,"langTr");
                Assert(acl.Text == "Kaydet" && device.Text.Contains("Yapılandırma"), "Dil geçişi");
                Pick(main,"langEn");
                Assert(acl.Text == "Kaydet" && device.Text.Contains("Configuration"), "EN yapılandırma");
                Pick(main,"darkMode");
                Assert(!canvas.DarkCanvas && acl.BackColor.GetBrightness() > .7, "Açık tema");
                Pick(main,"darkMode");
            });
            using var pc = new PcDesktopForm(source, p, engine);
            Check(pc,id+"desktop",()=>Click(pc,"Desktop"));
            using var server = new PcDesktopForm(p.FindDevice("DNS-Server-01"),p,engine);
            Check(server,id+"services",()=>Click(server,"Services",true));
            using var results = new CheckResultsForm(LabSeedFactory.Lab07());
            Check(results, id+"report", () =>
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (!results.HasReport && timer.Elapsed.TotalSeconds < 10) {Application.DoEvents();Thread.Sleep(10);}
                Assert(results.HasReport, "F8");
            });
            using var planner = new IpVlanPlannerForm(p);
            Check(planner,id+"planner");
            using var editor = new AssignmentForm(p);
            Check(editor,id+"lesson");
            using var inspector = new InspectForm(router,p,engine);
            Check(inspector,id+"inspect");
            using var pdu = new PduInspectorForm(p,events,events.ToList().FindIndex(e => e.AtDevice == router.Hostname && e.Protocol == ProtocolType.Icmp));
            Check(pdu,id+"pdu");
            using var vlsm = new VlsmPlannerForm();
            Check(vlsm,id+"vlsm");
            using var history = new ReportHistoryForm(p);
            Check(history,id+"history");
            using var copies = new LocalCopiesForm(tmp,true);
            Check(copies,id+"recovery");
            using var library = new ProjectLibraryForm(p, new SqlProjectLibrary(temporary: true));
            Check(library, id+"library", () => Assert(library.Text.StartsWith("SQL Express library"), "SQL EN"));
            using var clusters = new ClusterForm(canvas);
            Check(clusters,id+"clusters");
            Console.WriteLine($"OK • {dpi} tasarım DPI • TR/EN, koyu/açık, kalıcılık ve formlar");
        }
    }
}
