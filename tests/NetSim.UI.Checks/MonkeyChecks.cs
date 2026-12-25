using System.Reflection;
using System.Runtime.InteropServices;
using NetSim.Core.Assessment;
using NetSim.Core.Models;
using NetSim.Data;
using NetSim.Data.Serialization;
using NetSim.UI.Controls;
using NetSim.UI.Forms;

internal static partial class Program
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, System.Text.StringBuilder text, int size);

    /// <summary>
    /// Pencerelerdeki denetimleri tekrarlanabilir rastgele sırayla kullanır. İstisna çıkmamalı ve proje her adımda kaydedilebilmeli.
    /// Kullanıcı verisine dokunmaz: dosya kutuları iptal edilir, SQL kitaplığı, yazdırma ve son projeler kullanılmaz.
    /// </summary>
    static void CheckMonkey(int seed, int seconds)
    {
        var random = new Random(seed);
        var log = new List<string>();
        var store = Directory.CreateTempSubdirectory("NetSim-monkey-");
        MainWorkspaceForm main = null;
        int modalSteps = 0;
        string[] texts = ["", " ", "abc", "10.0.0.1", "255.255.255.0", "999.1.1.1", "10-20,30", "0", "-1", "70000", "2001:db8::1/64", "Şube Ofisi", "ping 10.10.10.10", "show ip route", new string('x', 300)];

        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        List<IntPtr> Windows()
        {
            var found = new List<IntPtr>();
            EnumThreadWindows(GetCurrentThreadId(), (h, _) => { if (IsWindowVisible(h)) found.Add(h); return true; }, IntPtr.Zero);
            return found;
        }
        TopologyCanvasControl Canvas() => Children(main).OfType<TopologyCanvasControl>().Single();
        void Open()
        {
            main?.Dispose();
            main = new MainWorkspaceForm(random.Next(2) == 0 ? ServiceExample.Build() : LabSeedFactory.Lab05(), null, store: new LocalProjectStore(store.FullName))
                { ShowInTaskbar = false, WindowState = FormWindowState.Normal, StartPosition = FormStartPosition.Manual, Location = new Point(-6000, 0) };
            main.Show();
        }
        bool Allowed(string text) => !new[] { "Yardım", "Help", "Kılavuz", "Guide", "Çıkış", "Exit", "Başlangıç Merkezi" }.Any(text.Contains);
        IEnumerable<ToolStripItem> Items(ToolStripItemCollection items) => items.Cast<ToolStripItem>()
            .SelectMany(i => i is ToolStripDropDownItem { HasDropDownItems: true } d && Allowed(i.Text ?? "") ? Items(d.DropDownItems) : [i]);

        void Poke(Form form)
        {
            var controls = Children(form).Where(c => c.Visible && c.Enabled && (c is Button or CheckBox or RadioButton or ComboBox or NumericUpDown or TextBox
                or TreeView or TabControl or DataGridView or ListBox or ToolStrip or TopologyCanvasControl || c.GetType().Name == "PhysicalWorkspace")).ToList();
            if (controls.Count == 0) return;
            var control = Pick(controls);
            log.Add($"{form.GetType().Name} {control.GetType().Name} '{(control.AccessibleName ?? control.Text).Split('\n')[0]}'");
            switch (control)
            {
                case Button b when Allowed(b.Text + b.AccessibleName): b.PerformClick(); break;
                case CheckBox c: c.Checked = !c.Checked; break;
                case RadioButton r: r.PerformClick(); break;
                case ComboBox { Items.Count: > 0 } c: c.SelectedIndex = random.Next(c.Items.Count); log[^1] += " → " + c.Text; break;
                case NumericUpDown n: n.Value = Pick([n.Minimum, n.Maximum, Math.Clamp(random.Next(1, 200), n.Minimum, n.Maximum)]); log[^1] += " → " + n.Value; break;
                case TextBox { ReadOnly: false } t:
                    t.Focus();
                    t.Text = Pick(texts);
                    log[^1] += " → " + t.Text[..Math.Min(20, t.TextLength)];
                    SendMessage(t.Handle, 0x100, (IntPtr)Keys.Enter, IntPtr.Zero);
                    if (!t.IsDisposed) typeof(Control).GetMethod("OnValidated", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(t, [EventArgs.Empty]);
                    break;
                case TreeView { Nodes.Count: > 0 } t:
                    static IEnumerable<TreeNode> Nodes(TreeNodeCollection n) => n.Cast<TreeNode>().SelectMany(x => Nodes(x.Nodes).Prepend(x));
                    t.SelectedNode = Pick(Nodes(t.Nodes).ToList());
                    log[^1] += " → " + t.SelectedNode?.Text;
                    break;
                case TabControl { TabCount: > 0 } t: t.SelectedIndex = random.Next(t.TabCount); break;
                case ListBox { Items.Count: > 0 } l: l.SelectedIndex = random.Next(l.Items.Count); break;
                case DataGridView { RowCount: > 0, ColumnCount: > 0 } g:
                    var cell = g[random.Next(g.ColumnCount), random.Next(g.RowCount)];
                    if (cell.Visible) g.CurrentCell = cell;
                    break;
                case ToolStrip s when Items(s.Items).Where(i => i.Enabled && i is ToolStripMenuItem or ToolStripButton && Allowed(i.Text ?? "")).ToList() is { Count: > 0 } items:
                    var item = Pick(items);
                    log[^1] += " → " + item.Text;
                    item.PerformClick();
                    break;
                case Control when control is TopologyCanvasControl || control.GetType().Name == "PhysicalWorkspace":
                    // Gerçek pencere iletileri: sürükleme ve çift tıklama dahil.
                    IntPtr At() => (IntPtr)(random.Next(Math.Max(1, control.Height)) << 16 | random.Next(Math.Max(1, control.Width)));
                    var from = At();
                    SendMessage(control.Handle, 0x200, 0, from);
                    SendMessage(control.Handle, random.Next(4) == 0 ? 0x203 : 0x201, 1, from);
                    if (!control.IsDisposed && random.Next(2) == 0) SendMessage(control.Handle, 0x200, 1, from = At());
                    if (!control.IsDisposed) SendMessage(control.Handle, 0x202, 0, from);
                    break;
            }
        }

        // Kipli pencerede birkaç adım atar, sonra iptal eder; aksi halde ShowDialog hiç dönmezdi.
        var closer = new System.Windows.Forms.Timer { Interval = 15 };
        closer.Tick += (_, _) =>
        {
            foreach (var window in Windows())
            {
                var name = new System.Text.StringBuilder(32);
                GetClassName(window, name, 32);
                if (name.ToString() != "#32770") continue;
                PostMessage(window, 0x10, 0, 0);     // Kapat / İptal
                PostMessage(window, 0x111, 7, 0);    // İptali olmayan Evet/Hayır kutusunda Hayır
                return;
            }
            if (Windows().Select(Control.FromHandle).OfType<Form>().FirstOrDefault(f => f.Modal) is not { } modal) return;
            if (modal is AssignmentForm or ClusterForm or IpVlanPlannerForm or VlsmPlannerForm or ReportHistoryForm && modalSteps++ % 7 != 6) Poke(modal);
            else modal.Close();
        };
        closer.Start();
        try
        {
            Open();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int steps = 0;
            for (; clock.Elapsed.TotalSeconds < seconds; steps++)
            {
                if (main.IsDisposed || !main.Visible || Canvas().Project.Devices.Count < 3) Open();
                var project = Canvas().Project;
                if (random.Next(12) == 0)
                {
                    foreach (var extra in Application.OpenForms.Cast<Form>().Where(f => f != main && !f.Modal).ToList()) extra.Close();
                    var device = Pick(project.Devices);
                    log.Add($"AÇ {device.Hostname}");
                    typeof(MainWorkspaceForm).GetMethod("OpenDeviceWindow", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(main, [device]);
                }
                var menu = Windows().Select(Control.FromHandle).OfType<ContextMenuStrip>().FirstOrDefault(m => m.Items.Count > 0);
                if (menu != null) { log.Add("Bağlam menüsü"); Pick(menu.Items.Cast<ToolStripItem>().ToList()).PerformClick(); }
                else
                {
                    var forms = Application.OpenForms.Cast<Form>().Where(f => f.Visible && !f.Modal).ToList();
                    var form = forms.Count > 1 && random.Next(3) > 0 ? Pick(forms.Where(f => f != main).ToList()) : main;
                    form.Location = new Point(-6000, 0);
                    Poke(form);
                }
                Application.DoEvents();
                if (!main.IsDisposed) NsimJsonSerializer.Serialize(Canvas().Project);
            }
            Console.WriteLine($"OK • Rastgele kullanım {seed}: {steps} adım, {log.Select(l => l.Split(' ')[0]).Distinct().Count()} pencere türü");
        }
        catch (Exception ex)
        {
            throw new Exception($"Rastgele kullanım {seed}, son adımlar:\n  {string.Join("\n  ", log.TakeLast(12))}", ex is TargetInvocationException { InnerException: { } inner } ? inner : ex);
        }
        finally
        {
            closer.Dispose();
            foreach (var form in Application.OpenForms.Cast<Form>().ToList()) form.Dispose();
            main?.Dispose();
            try { store.Delete(true); } catch (IOException) { }
        }
    }
}
