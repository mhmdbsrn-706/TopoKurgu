using NetSim.Core.Assessment;
using NetSim.Data;
using NetSim.Data.Serialization;
using NetSim.Core.Enums;
using NetSim.Core.Simulation;
using NetSim.UI.Controls;
using NetSim.UI.Forms;

internal static partial class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        if (args.Contains("--windows96")) Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        ApplicationConfiguration.Initialize();
        if (args.Length == 2 && args[0] == "--abandoned")
        {
            // Gerçek 15 saniyelik otomatik kayıt ve normal kapanış olmadan süreç çıkışı.
            var workspace = new MainWorkspaceForm(LabSeedFactory.Lab01(), null, store: new LocalProjectStore(args[1]))
                { ShowInTaskbar = false, WindowState = FormWindowState.Normal, StartPosition = FormStartPosition.Manual, Location = new Point(-6000, 0) };
            workspace.Shown += (_, _) => Children(workspace).OfType<TopologyCanvasControl>().Single().RackAdd(DeviceType.Laptop);
            var stop = new System.Windows.Forms.Timer { Interval = 18000 };
            stop.Tick += (_, _) => Environment.Exit(workspace.Text.EndsWith("*") ? 0 : 2);
            stop.Start();
            Application.Run(workspace);
            return;
        }
        Control.CheckForIllegalCrossThreadCalls = true;
        Application.Idle += Start;
        Application.Run();

        void Start(object sender, EventArgs e)
        {
            Application.Idle -= Start;
            try { RunChecks(args); }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            finally { Application.ExitThread(); }
        }
    }

    static void RunChecks(string[] args)
    {
        string folder = Path.GetFullPath(args.FirstOrDefault() ?? Path.Combine(AppContext.BaseDirectory, "screens"));
        Directory.CreateDirectory(folder);

        void Capture(Form form, string name, Action setup = null)
        {
            form.ShowInTaskbar = false;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-6000, 0);
            form.Show();
            Application.DoEvents();
            setup?.Invoke();
            Application.DoEvents();
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            using var preview = new Bitmap(bitmap, 920, bitmap.Height * 920 / bitmap.Width);
            preview.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            Console.WriteLine($"{name}   {form.Width} x {form.Height}   {form.DeviceDpi} DPI");
        }

        static void WaitUntil(Func<bool> ready, string step)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!ready())
            {
                if (timer.Elapsed.TotalSeconds > 15) throw new TimeoutException(step);
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }

        if (args.Length >= 2 && args[1] == "--profile")
        {
            if (args.Length != 4) throw new ArgumentException("--profile WithSql|WithoutSql sample.nsim");
            Task.Run(() => CheckProfile(folder, args[2], args[3])).GetAwaiter().GetResult();
            return;
        }
        int monkey = Array.IndexOf(args, "--monkey");
        if (monkey >= 0)
        {
            CheckMonkey(int.Parse(args[monkey + 1]), int.Parse(args[monkey + 2]));
            return;
        }
        if (args.Contains("--language"))
        {
            CheckLanguage(folder, Capture, args.Contains("--pdf"));
            return;
        }
        int native = Array.IndexOf(args, "--native-dpi");
        if (native >= 0)
        {
            if (args.Contains("--windows96") || !int.TryParse(args.ElementAtOrDefault(native+1), out int target) ||
                target is not (96 or 120 or 144)) throw new ArgumentException("--native-dpi 96|120|144");
            CheckNativeDpi(folder, Capture, target);
            return;
        }
        if (args.Contains("--appearance"))
        {
            CheckAppearance(folder, Capture, args.Contains("--windows96"));
            return;
        }
        CheckCanvas(Capture);
        if (args.Contains("--only-canvas")) return;
        CheckStage6(Capture);
        using (var searchHub = new StartHubForm())
        {
            Capture(searchHub, "keyboard", () =>
            {
                var searchField = Children(searchHub).OfType<TextBox>().Single(t => t.PlaceholderText.Contains("Ctrl+K"));
                void Key(Control target, Keys key) => typeof(Control).GetMethod("OnKeyDown",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(target, [new KeyEventArgs(key)]);
                Key(searchHub, Keys.Control | Keys.K);
                searchField.Text = "LAB-0";
                Key(searchField, Keys.Enter);
                if (searchHub.SelectedProject != null) throw new Exception("Belirsiz arama açıldı.");
                Key(searchField, Keys.Escape);
                if (searchField.TextLength > 0) throw new Exception("Arama temizlenmedi.");
                searchField.Text = "LAB-07";
                Key(searchField, Keys.Enter);
                if (searchHub.SelectedProject?.ProjectName.StartsWith("LAB-07") != true) throw new Exception("Enter ile ders açılmadı.");
            });
        }
        Console.WriteLine("OK • Ctrl+K, çoklu sonuç, Escape ve LAB-07 açılışı");
        var lesson = LabSeedFactory.Lab03();
        lesson.AssessmentRules.Clear();
        using (var editor = new AssignmentForm(lesson))
        {
            Capture(editor, "assignment", () =>
            {
                T Box<T>(string label) where T : Control => Children(editor).OfType<T>().Single(x => x.AccessibleName == label);
                Box<TextBox>("Ödev başlığı").Text = "Yönlendirici ve web erişimi";
                Box<TextBox>("Kural açıklaması").Text = "R1 LAN portu çalışıyor";
                Box<ComboBox>("Kural cihazı").SelectedItem = "R1";
                Box<ComboBox>("Denetim").SelectedItem = RuleOperator.LinkUp;
                Box<ComboBox>("Kural arayüzü").SelectedItem = "GigabitEthernet0/0";
                Box<NumericUpDown>("Kural puanı").Value = 40;
                Click(editor, "Kural ekle", true);
                Click(editor, "Ödevi uygula", true);
                if (lesson.AssessmentRules.Count != 0) throw new Exception("Eksik puanlı ödev uygulandı.");
                Box<TextBox>("Kural açıklaması").Text = "SRV-CORE web sunucusuna ulaşır";
                Box<ComboBox>("Kural cihazı").SelectedItem = "SRV-CORE";
                Box<ComboBox>("Denetim").SelectedItem = RuleOperator.TcpReachable;
                Box<TextBox>("Değer").Text = "SRV-WEB";
                Box<TextBox>("Beklenen").Text = "80";
                Box<NumericUpDown>("Kural puanı").Value = 60;
                Click(editor, "Kural ekle", true);
            });
            Click(editor, "Ödevi uygula", true);
            if (lesson.AssessmentRules.Count != 2 || AssessmentEngine.Run(lesson).Score != 100) throw new Exception("Ödev puanlama hatası.");
        }
        using (var grading = new CheckResultsForm(lesson))
        {
            Capture(grading, "graded", () => WaitUntil(() => grading.HasReport, "Ödev kontrolü"));
            var archive = Children(grading).OfType<StatusStrip>().Single().Items.OfType<ToolStripStatusLabel>().Single(x => x.Text == "Geçmişe ekle");
            archive.PerformClick();
            if (lesson.Reports.Count != 1 || archive.Enabled) throw new Exception("Rapor arşivi hatalı.");
            using var history = new ReportHistoryForm(lesson);
            Capture(history, "history");
            if (!Children(history).OfType<RichTextBox>().Single().Text.Contains("60 / 60")) throw new Exception("Geçmiş ayrıntısı eksik.");
        }
        Console.WriteLine("OK • Ödev, eksik puan reddi, F8 ve geçmiş raporu");
        if (args.Contains("--only-stage6")) return;
        if (args.Contains("--recovery"))
        {
            var root = Directory.CreateTempSubdirectory("NetSim-Recovery-");
            var store = new LocalProjectStore(root.FullName);
            try
            {
                using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = Environment.ProcessPath, UseShellExecute = false, CreateNoWindow = true,
                    ArgumentList = { "--abandoned", root.FullName }
                });
                if (!child.WaitForExit(45000) || child.ExitCode != 0) throw new Exception("Kesinti denemesi tamamlanamadı.");
                var copy = store.List(true).Single();
                if (store.Open(copy).Devices.Count != 6) throw new Exception("Zamanlayıcı son cihazı kaydetmedi.");
                Console.WriteLine("Otomatik kayıt ve temiz kapanış olmadan süreç çıkışı geçti.");
                using (var cancelled = new LocalCopiesForm(store, true))
                {
                    Capture(cancelled, "recovery");
                    Click(cancelled, "Vazgeç");
                    if (cancelled.SelectedProject != null || store.List(true).Count != 1) throw new Exception("Vazgeç işlemi kaydı kaybetti.");
                }
                using var hub = new StartHubForm(store, offerRecovery: true) { ShowInTaskbar = false };
                using var choose = new System.Windows.Forms.Timer { Interval = 200 };
                choose.Tick += (_, _) =>
                {
                    var picker = Application.OpenForms.OfType<LocalCopiesForm>().FirstOrDefault(f => f.Visible);
                    if (picker == null) return;
                    choose.Stop();
                    Click(picker, "Kopya olarak aç");
                };
                choose.Start();
                if (hub.ShowDialog() != DialogResult.OK || hub.SelectedProject?.Devices.Count != 6 || hub.SelectedPath != null)
                    throw new Exception("Başlangıçta kurtarma başarısız.");
                using (var resumed = new MainWorkspaceForm(hub.SelectedProject, null, copy: hub.Copy, store: store))
                {
                    if (!resumed.Text.EndsWith("*") || store.List(true).Count != 0) throw new Exception("Kurtarma kaydı hatalı.");
                    var canvas = Children(resumed).OfType<TopologyCanvasControl>().Single();
                    if (canvas.Project.Devices.Last().Type != DeviceType.Laptop) throw new Exception("Son cihaz kayboldu.");
                }
                Console.WriteLine("Kurtarma iptali, başlangıçta kurtarma ve yeniden açma geçti.");
                var path = Path.Combine(root.FullName, "test.nsim");
                var selected = LabSeedFactory.Lab08();
                store.Save(selected, path);
                selected.ProjectName = "En yeni sürüm";
                store.Save(selected, path);
                using var versions = new LocalCopiesForm(store, false, selected.ProjectId);
                Capture(versions, "versions");
                Click(versions, "Kopya olarak aç");
                if (versions.SelectedProject?.ProjectName != "LAB-08 DHCP relay" || NsimJsonSerializer.Load(path).ProjectName != selected.ProjectName)
                    throw new Exception("Eski sürüme dönüş başarısız.");
                Console.WriteLine("Sürüm seçimi ve ana dosyanın korunması geçti.");
            }
            finally { root.Delete(true); }
            if (args.Contains("--only-recovery")) return;
        }
        if (args.Contains("--sql"))
        {
            var project = ServiceExample.Build();
            project.ProjectName = "Öğrenci'nin IPv6 laboratuvarı";
            var expected = NsimJsonSerializer.Serialize(project);
            using var library = new ProjectLibraryForm(project, new SqlProjectLibrary(temporary: true));
            var grid = Children(library).OfType<DataGridView>().Single();
            var refresh = Children(library).OfType<Button>().Single(b => b.Text == "Yenile");
            void Ready()
            {
                WaitUntil(() => refresh.Enabled, "SQL bağlantısı");
                var label = Children(library).OfType<Label>().Single();
                Console.WriteLine(label.Text);
                if (label.AccessibleDescription != null) throw new Exception(label.AccessibleDescription);
            }
            Capture(library, "library", () =>
            {
                Ready();
                if (grid.Rows.Count != 0) throw new Exception("Geçici tablo boş olmalı.");
                Click(library, "Yeni sürüm kaydet");
                Ready();
                project.ProjectName = "İkinci sürüm";
                Click(library, "Yeni sürüm kaydet");
                Ready();
                Click(library, "Yenile");
                Ready();
                if (grid.Rows.Count != 2) throw new Exception("İki sürüm bekleniyor.");
                grid.CurrentCell = grid.Rows.Cast<DataGridViewRow>().Single(r =>
                    ((ProjectVersion)r.DataBoundItem).Name.StartsWith("Öğrenci")).Cells[0];
            });
            Click(library, "Seçili sürümü aç");
            WaitUntil(() => library.SelectedProject != null, "SQL projesini açma");
            if (NsimJsonSerializer.Serialize(library.SelectedProject) != expected)
                throw new Exception("SQL kayıt sonrası veri değişti.");
            var selected = library.SelectedProject;
            if (selected.LoadedVersion == null) throw new Exception("SQL kaynak sürümü eksik.");
            Assignments.Archive(selected, AssessmentEngine.Run(selected));
            using var sqlReport = new SqlProjectLibrary(temporary: true);
            var saveReport = sqlReport.SaveAsync(selected);
            WaitUntil(() => saveReport.IsCompleted, "SQL rapor kaydı");
            var readReport = sqlReport.LoadAsync(saveReport.GetAwaiter().GetResult());
            WaitUntil(() => readReport.IsCompleted, "SQL rapor okuma");
            if (readReport.GetAwaiter().GetResult().Reports.Single().SourceVersion != selected.LoadedVersion)
                throw new Exception("Rapor ve SQL sürüm bağı kayboldu.");
            Console.WriteLine("OK • SQL kaynak sürümünün raporla ilişkisi");
            Console.WriteLine("SQL Express sürüm kaydı, listeleme ve eski sürümü açma geçti.");
        }

        if (args.Contains("--sql"))
        {
            using var unavailable = new ProjectLibraryForm(null, new SqlProjectLibrary(true, "NetSimMissingInstance"));
            Capture(unavailable, "offline", () =>
            {
                var status = Children(unavailable).OfType<Label>().Single();
                WaitUntil(() => status.Text.Contains("Dosyadan"), "Çevrimdışı kitaplık uyarısı");
            });
            var path = Path.Combine(folder, "offline.nsim");
            var sample = LabSeedFactory.Lab01();
            NsimJsonSerializer.Save(sample, path);
            if (NsimJsonSerializer.Load(path).ProjectId != sample.ProjectId) throw new Exception("Çevrimdışı dosya");
            Console.WriteLine("SQL erişilemediğinde .nsim kaydetme ve açma geçti.");
        }

        using (var lab = new MainWorkspaceForm(LabSeedFactory.Lab01(), null))
        {
            Capture(lab, "lab");
            var canvas = Children(lab).OfType<TopologyCanvasControl>().Single();
            var menu = Children(lab).OfType<MenuStrip>().Single();
            void Command(Keys keys) => menu.Items.OfType<ToolStripMenuItem>()
                .SelectMany(m => m.DropDownItems.OfType<ToolStripMenuItem>()).Single(m => m.ShortcutKeys == keys).PerformClick();
            Command(Keys.Control | Keys.Z);
            if (lab.Text.EndsWith("*")) throw new Exception("Boş geri alma projeyi değiştirdi.");
            Command(Keys.F8);
            var report = lab.OwnedForms.OfType<CheckResultsForm>().Single();
            WaitUntil(() => report.HasReport, "F8 ilk değerlendirme");
            Capture(report, "report");
            if (Children(report).OfType<TreeView>().Single().Nodes.Count == 0) throw new Exception("F8 boş.");
            int count = canvas.Project.Devices.Count;
            var data = new DataObject();
            data.SetData("NetSimStudio.DeviceType", "Laptop");
            var point = canvas.PointToScreen(new Point(220, 110));
            var drag = new DragEventArgs(data, 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.None);
            void Raise(string name, object e) => typeof(Control).GetMethod(name,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(canvas, [e]);
            Raise("OnDragEnter", drag);
            if (drag.Effect != DragDropEffects.Copy || !canvas.AllowDrop) throw new Exception("Sürükleme kabul edilmedi.");
            Raise("OnDragDrop", drag);
            if (canvas.Project.Devices.Count != count + 1 || canvas.Project.Devices.Last().Type != DeviceType.Laptop
                || report.HasReport || !lab.Text.EndsWith("*")) throw new Exception("Bırakma, F8 veya değişiklik durumu hatalı.");
            Command(Keys.Control | Keys.Z);
            if (canvas.Project.Devices.Count != count || lab.Text.EndsWith("*")) throw new Exception("Geri alma ilk duruma dönmedi.");
            Command(Keys.Control | Keys.Y);
            if (canvas.Project.Devices.Count != count + 1 || !lab.Text.EndsWith("*")) throw new Exception("Yineleme hatalı.");
            Command(Keys.F8);
            Command(Keys.F8);
            WaitUntil(() =>
            {
                string status = Children(report).OfType<StatusStrip>().Single().Items[0].Text;
                if (!report.HasReport && status.Contains("tamamlanamadı")) throw new Exception(status + " / " + lab.OwnedForms.Length);
                return report.HasReport;
            }, "F8 tekrar");
            canvas.BeginPlace(DeviceType.Pc);
            Raise("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 125, 120, 0));
            if (canvas.Project.Devices.Count != count + 2 || canvas.Project.Devices.Last().Type != DeviceType.Pc)
                throw new Exception("Tıklayarak ekleme başarısız.");
            Command(Keys.F8);
            report.Close();
            Application.DoEvents();
            var pc = canvas.Project.FindDevice("PC1");
            pc.PowerOn = false;
            Command(Keys.Control | Keys.Z);
            Command(Keys.Control | Keys.Z);
            if (!lab.Text.EndsWith("*")) throw new Exception("Geri alma cihaz ayarındaki değişikliği gizledi.");
            pc.PowerOn = true;
            Command(Keys.Control | Keys.Y);
            Command(Keys.Control | Keys.Z);
            if (lab.Text.EndsWith("*")) throw new Exception("Şablona dönüş algılanmadı.");
            var hubItem = menu.Items.OfType<ToolStripMenuItem>().SelectMany(m => m.DropDownItems.OfType<ToolStripMenuItem>())
                .Single(m => m.Text.StartsWith("Başlangıç Merkezi"));
            void SelectHub(bool cancel)
            {
                lab.BeginInvoke(() =>
                {
                    var hub = Application.OpenForms.OfType<StartHubForm>().Single(f => f.Visible);
                    if (cancel) hub.Close();
                    else Click(hub, "Yeni Topoloji Oluştur");
                });
                hubItem.PerformClick();
            }
            SelectHub(true);
            if (canvas.Project.FindDevice("PC1") != pc) throw new Exception("İptal edilen şablon seçimi projeyi değiştirdi.");
            SelectHub(false);
            if (canvas.Project.Devices.Count != 0 || canvas.History.CanRedo || canvas.History.CanUndo)
                throw new Exception("Yeni topoloji eski proje geçmişini taşıyor.");
            Console.WriteLine("Şablonlara dönüş, iptal, yeni proje ve değişiklik durumu geçti.");
            Console.WriteLine("F8, sürükle bırak, geri al, yinele ve iptal geçti.");
        }

        var switching = new NetSim.Core.Models.Project();
        var sw = LabSeedFactory.Add(switching, DeviceType.SwitchL3, 200, 150);
        var switchEngine = new SimulationEngine(switching);
        using (var config = new DeviceConfigForm(sw, switching, switchEngine))
        {
            Capture(config, "svi", () =>
            {
                var tree = Children(config).OfType<TreeView>().Single(t => t.Visible);
                tree.SelectedNode = tree.Nodes[0].Nodes.Cast<TreeNode>().Single(n => n.Text == "VLAN arayüzleri");
                Application.DoEvents();
                Children(config).OfType<CheckBox>().Single(x => x.Visible && x.Text.Contains("arasında")).Checked = true;
                Application.DoEvents();
                Click(config, "Arayüzü aç");
                if (!sw.IpRoutingEnabled || sw.FindInterface("Vlan10") == null) throw new Exception("SVI oluşturulamadı.");
            });
        }
        using (var inspect = new InspectForm(sw, switching, switchEngine))
        {
            Capture(inspect, "stp", () => Click(inspect, "STP", true));
            if (!Children(inspect).OfType<TextBox>().Any(t => t.Text.Contains("show spanning-tree") && t.Text.Contains("Gigabit")))
                throw new Exception("STP portları gösterilmedi.");
        }
        var p = CampusExample.Build();
        var engine = new SimulationEngine(p);
        var from = p.FindDevice("HQ-PC-01");
        var ping = engine.Ping(from, 0xac100a0a);
        if (!ping.Success) throw new InvalidOperationException(ping.Message);
        var events = ping.Events;
        int index = events.ToList().FindIndex(e => e.AtDevice == "Core-Router-01" && e.Protocol == ProtocolType.Icmp);
        if (index < 0) throw new InvalidOperationException("ICMP olayı bulunamadı.");
        using var pdu = new PduInspectorForm(p, events, index);
        Capture(pdu, "pdu");
        Click(pdu, "Sonraki Katman");
        Click(pdu, "Önceki Katman");
        Click(pdu, "Gelen PDU");
        Click(pdu, "Giden PDU");
        Click(pdu, "OSI Modeli");
        using var home = new StartHubForm();
        Capture(home, "home");
        var filter = Children(home).OfType<TextBox>().Single(b => b.PlaceholderText.Contains("Ctrl+K"));
        foreach (var template in LabSeedFactory.Templates.Where(t => t.Code != "EMPTY"))
        {
            filter.Text = template.Code;
            Application.DoEvents();
            var found = Children(home).OfType<Label>().Where(l => l.Visible && LabSeedFactory.Templates.Any(t => t.Title == l.Text)).ToList();
            if (found.Count != 1 || found[0].Text != template.Title) throw new Exception($"Arama hatalı {template.Code}");
        }
        filter.Clear();
        Console.WriteLine("Tüm laboratuvarlar kodlarıyla bulundu.");
        var dual = ServiceExample.Build();
        using (var result = new CheckResultsForm(dual))
        {
            Capture(result, "dual", () =>
            {
                WaitUntil(() => result.HasReport, "IPv6 sonuçları");
                var selector = Children(result).OfType<ComboBox>().Single(b => b.AccessibleName == "Ping protokolü");
                if (!selector.Enabled || selector.SelectedItem?.ToString() != "IPv4") throw new Exception("IPv4 matrisi yok.");
                selector.SelectedIndex = 1;
                var matrix = Children(result).OfType<DataGridView>().Single(g => g.RowHeadersVisible);
                if (selector.Text != "IPv6" || matrix.Rows.Count != 9 || matrix.Columns.Count != 9)
                    throw new Exception("IPv6 matrisi eksik.");
            });
            Console.WriteLine("F8 IPv4 / IPv6 matris seçimi geçti.");
        }
        var dualReport = AssessmentEngine.Run(dual);
        File.WriteAllText(Path.Combine(folder, "dual.csv"), AssessmentEngine.ToCsv(dualReport), new System.Text.UTF8Encoding(true));
        if (args.Contains("--pdf") && System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>().Contains("Microsoft Print to PDF"))
        {
            var path = Path.Combine(folder, "dual.pdf");
            CheckResultsForm.PrintPdf(dualReport, path);
            if (!File.ReadAllBytes(path).Take(5).SequenceEqual("%PDF-"u8.ToArray())) throw new Exception("PDF geçersiz.");
            Console.WriteLine("İki protokolün PDF raporu oluşturuldu.");
        }
        using var main = new MainWorkspaceForm(p, null);
        Capture(main, "main", () => Click(main, "Uç Cihazlar"));
        if (!Children(main).OfType<Button>().Any(b => b.Text == "Yazıcı" && b.Visible))
            throw new InvalidOperationException("Yazıcı palete eklenmedi.");
        Capture(main, "rack", () => Click(main, "Fiziksel"));
        Click(main, "UPS 3000");
        Click(main, "Şebeke", true);
        Click(main, "+5 dk", true);
        if (p.RackStates[0].Battery >= 30000) throw new InvalidOperationException("UPS aküsü azalmadı.");
        Click(main, "Şebeke", true);
        Click(main, "Kabin PDU", true);
        Click(main, "Güç", true);
        if (engine.Ping(from, 0xac100a0a).Success) throw new InvalidOperationException("PDU kapalıyken ağ çalışıyor.");
        Click(main, "Güç", true);
        if (!engine.Ping(from, 0xac100a0a).Success) throw new InvalidOperationException("PDU açılmadı.");
        Click(main, "›", true);
        Click(main, "‹", true);
        Capture(main, "sim", () =>
        {
            Click(main, "Simülasyon");
            var panel = Children(main).OfType<SimulationPanel>().Single();
            panel.Load(events, () => { });
            for (int i = 0; i < 12; i++) Click(panel, "Yakala");
        });
        using var desktop = new PcDesktopForm(from, p, engine);
        Capture(desktop, "pc", () => Click(desktop, "Komut İstemi"));
        if (!Children(desktop).OfType<TextBox>().Any(t => t.Visible && t.Text == "10.10.10.11"))
            throw new InvalidOperationException("Komut isteminin yanında IP ayarları görünmüyor.");
        using var server = new PcDesktopForm(p.FindDevice("DNS-Server-01"), p, engine);
        Capture(server, "server");
        var firstOctet = Children(server).OfType<TextBox>().First(t => t.Text == "172" && t.Visible);
        firstOctet.Text = "172.16.10.51";
        Click(server, "Kaydet", true);
        if (p.FindDevice("DNS-Server-01").Services.DhcpPools.Single().StartIp != "172.16.10.51")
            throw new InvalidOperationException("DHCP adresi güncellenmedi.");
        using var router = new DeviceConfigForm(p.FindDevice("Core-Router-01"), p, engine);
        Capture(router, "router");
        using var planner = new IpVlanPlannerForm(p);
        Capture(planner, "planner");
        Capture(planner, "compact", () => planner.Size = planner.MinimumSize);
        var search = Children(planner).OfType<TextBox>().Single(box => box.PlaceholderText.Contains("Alt ağ"));
        search.Text = "DMZ";
        var subnets = Children(planner).OfType<DataGridView>().Single(g => g.Columns.Contains("AltAğAdı"));
        if (subnets.Rows.Count != 1 || subnets[0, 0].Value?.ToString() != "30")
            throw new InvalidOperationException("VLAN araması beklenen ağı döndürmedi.");
        search.Clear();
        var duplicate = CampusExample.Build();
        duplicate.FindDevice("HQ-PC-02").SetIp("FastEthernet0", "10.10.10.11", "255.255.255.0", "10.10.10.1");
        using var conflict = new IpVlanPlannerForm(duplicate);
        Capture(conflict, "conflict");
        Click(conflict, "Düzeltme önerilerini hazırla");

        var serverDevice = p.FindDevice("DNS-Server-01");
        var services = serverDevice.Services;
        var list = Children(server).OfType<ListBox>().Single(x => x.Visible);
        void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            Console.WriteLine("OK • " + message);
        }
        void Input(Control root, string label, string value) =>
            Children(root).OfType<TextBox>().First(x => x.Visible && x.AccessibleName == label).Text = value;
        list.SelectedItem = "HTTP";
        Application.DoEvents();
        Input(server, "Ek TCP portları", "8080, 1433, 8080");
        Click(server, "Portları uygula");
        Check(services.TcpListeners.SequenceEqual(new[] { 1433, 8080 }), "Ek TCP portları");
        Capture(server, "tcp");
        Input(server, "Ek TCP portları", "80, 65536");
        Click(server, "Portları uygula");
        Check(services.TcpListeners.Count == 2, "Geçersiz TCP portuna karşı koruma");
        var ipv6 = Children(router).OfType<RadioButton>().Last(x => x.Visible && x.Text == "Statik");
        ipv6.Checked = true;
        Input(router, "IPv6 adresi ve öneki", "2001:db8:1::1/64");
        Click(router, "IPv6 Uygula");
        Check(p.FindDevice("Core-Router-01").Interfaces[0].Ipv6Address == "2001:db8:1::1", "Router IPv6 statik");
        Children(desktop).OfType<RadioButton>().Single(x => x.Visible && x.Text == "Otomatik").Checked = true;
        Click(desktop, "IPv6 Uygula");
        Check(from.Interfaces[0].Ipv6Auto, "PC IPv6 otomatik");
        Capture(desktop, "ipv6");
        foreach (string service in new[] { "TFTP", "SYSLOG", "AAA", "NTP", "EMAIL", "FTP", "PPP" })
        {
            list.SelectedItem = service;
            Application.DoEvents();
            var toggle = Children(server).OfType<CheckBox>().Single(x => x.Visible && x is NetSim.UI.Theme.ToggleSwitch);
            toggle.Checked = true;
            Check(services.IsEnabled(service), service + " açıldı");
            if (service == "FTP")
            {
                Input(server, "Hesap adı", "demo");
                Input(server, "Hesap parolası", "demo-test");
                Children(server).OfType<CheckBox>().Single(x => x.Visible && x.Text == "FTP yazma izni").Checked = true;
                Click(server, "Ekle / Güncelle");
                Check(services.Accounts.Count == 1, "Deneme hesabı");
            }
            if (service == "PPP")
            {
                Input(server, "PPP ayarı", "123");
                Click(server, "Ayarı kaydet");
                Check(services.DialNumber == "123", "PPP numarası");
            }
            Capture(server, "svc-" + service);
        }
        Click(desktop, "Ağ Servisleri");
        var picker = Children(desktop).OfType<ComboBox>().Single(x => x.Visible && x.AccessibleName == "İstemci hizmeti");
        void Select(string name)
        {
            picker.SelectedItem = name;
            Application.DoEvents();
            foreach (var box in Children(desktop).OfType<TextBox>().Where(x => x.Visible))
            {
                if (box.AccessibleName == "Sunucu") box.Text = "172.16.10.20";
                if (box.AccessibleName == "Kullanıcı") box.Text = "demo";
                if (box.AccessibleName == "Parola") box.Text = "demo-test";
            }
        }
        string Output() => Children(desktop).OfType<RichTextBox>().Single(x => x.Visible).Text;
        foreach (string name in new[] { "FTP", "TFTP" })
        {
            Select(name);
            Input(desktop, "Hedef", name + ".txt");
            Input(desktop, "İçerik", "test-verisi");
            Click(desktop, "Yükle", true);
            Input(desktop, "İçerik", "");
            Click(desktop, "İndir", true);
            Check(Output().Contains("test-verisi"), name + " aktarımı");
        }
        Select("SYSLOG");
        Input(desktop, "İçerik", "bir olay");
        Click(desktop, "Kaydı gönder");
        Check(services.Logs.Any(line => line.Contains("bir olay")), "SYSLOG");
        Select("NTP");
        Click(desktop, "Saati eşitle");
        Check(Output().Contains("Saat eşitlendi"), "NTP");
        Select("AAA");
        Click(desktop, "Doğrula");
        Check(Output().Contains("Access-Accept"), "AAA");
        Click(desktop, "E-posta", true);
        Input(desktop, "Sunucu", "172.16.10.20");
        Input(desktop, "Kullanıcı", "demo");
        Input(desktop, "Parola", "demo-test");
        Input(desktop, "Hedef", "demo@lab.local");
        Input(desktop, "Konu", "TopoKurgu");
        Input(desktop, "İçerik", "Örnek ileti");
        Click(desktop, "Gönder", true);
        Click(desktop, "Gelen kutusu");
        Check(Output().Contains("Örnek ileti"), "E-posta");
        Capture(desktop, "mail");
        Click(desktop, "Çevirmeli Ağ");
        Input(desktop, "Hedef", "123");
        Input(desktop, "Kullanıcı", "demo");
        Input(desktop, "Parola", "demo-test");
        Click(desktop, "Bağlan", true);
        Check(Output().Contains("PPP bağlı"), "Çevirmeli ağ");
        Capture(desktop, "dial");
        Click(desktop, "Bağlantıyı kes");
        Check(!p.Links.Any(l => l.CableType == CableType.DialUp), "PPP bağlantısı kesildi");
        Click(desktop, "Ağ Servisleri");
        Select("Yazıcı");
        Input(desktop, "Sunucu", "192.168.10.12");
        Input(desktop, "İçerik", "örnek");
        Click(desktop, "Yazdır", true);
        Check(p.FindDevice("Branch-Printer").PrintQueue.Count == 1, "Yazıcı");
        var demo = ServiceExample.Build();
        var laptop = demo.FindDevice("Branch-Laptop");
        using var wireless = new PcDesktopForm(laptop, demo, new SimulationEngine(demo));
        Capture(wireless, "wifi", () =>
        {
            Click(wireless, "Ağ Servisleri");
            Children(wireless).OfType<ComboBox>().Single(c => c.Visible).SelectedItem = "Kablosuz";
            Click(wireless, "Bağlantıyı kes");
            Input(wireless, "Hedef", "TopoKurgu-Lab");
            Input(wireless, "Parola", "netsim");
            Click(wireless, "Bağlan", true);
        });
        Check(demo.LinksOf(laptop).Any(l => l.CableType == CableType.Wireless), "Kablosuz");
        NetSim.Data.Serialization.NsimJsonSerializer.Save(demo, Path.Combine(folder, "IPv6-Servisler.nsim"));
    }

    static IEnumerable<Control> Children(Control c) =>
        c.Controls.Cast<Control>().SelectMany(x => Children(x).Prepend(x));

    static void Click(Control parent, string label, bool exact = false)
    {
        var button = Children(parent).OfType<Button>().First(x => x.Visible && (exact ? x.Text == label : x.Text.Contains(label)));
        if (!button.Parent.ClientRectangle.Contains(button.Bounds))
            throw new InvalidOperationException($"Düğme kesiliyor: {label}");
        button.PerformClick();
        Application.DoEvents();
    }
}
