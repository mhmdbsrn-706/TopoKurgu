using NetSim.Core.Assessment;
using NetSim.Data.Serialization;
using NetSim.UI.Controls;
using NetSim.UI.Forms;

internal static partial class Program
{
    static void CheckCanvas(Action<Form, string, Action> capture)
    {
        var p = LabSeedFactory.Lab01();
        using var main = new MainWorkspaceForm(p, null) { WindowState = FormWindowState.Normal };
        var canvas = Children(main).OfType<TopologyCanvasControl>().Single();
        var menu = Children(main).OfType<MenuStrip>().Single();
        void Command(Keys k) => menu.Items.OfType<ToolStripMenuItem>().SelectMany(m => m.DropDownItems.OfType<ToolStripMenuItem>())
            .Single(m => m.ShortcutKeys == k).PerformClick();
        void Key(Keys k) => typeof(TopologyCanvasControl).GetMethod("OnKeyDown",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(canvas, [new KeyEventArgs(k)]);
        capture(main, "compact-workspace", () =>
        {
            main.Size = main.MinimumSize;
            Command(Keys.Control | Keys.D0);
            Command(Keys.F6);
            Key(Keys.Right);
            if (canvas.Selected?.Hostname != "PC1") throw new Exception("Klavye ile seçim hatalı.");
        });
        using (var dialog = new ClusterForm(canvas))
        {
            capture(dialog, "cluster", () =>
            {
                Children(dialog).OfType<TextBox>().Single().Text = "Öğrenci bilgisayarları";
                var members = Children(dialog).OfType<CheckedListBox>().Single();
                Click(dialog, "Kümeyi uygula");
                if (dialog.DialogResult == DialogResult.OK) throw new Exception("Tek cihaz küme oluşturdu.");
                members.SetItemChecked(2, true);
                members.SetItemChecked(3, true);
            });
            Click(dialog, "Kümeyi uygula");
        }
        if (p.Devices.Count(d => d.ClusterName != null) != 3) throw new Exception("Küme oluşturma hatası.");
        var before = p.Devices.Select(d => d.PosX).ToArray();
        Key(Keys.Shift | Keys.Right);
        if (p.Devices.Where((d, i) => d.PosX != before[i] + (d.ClusterName == null ? 0 : 10)).Any())
            throw new Exception("Toplu taşıma hatası.");
        Command(Keys.Control | Keys.Z);
        if (!p.Devices.Select(d => d.PosX).SequenceEqual(before)) throw new Exception("Küme hareketi geri alınamadı.");
        Command(Keys.Control | Keys.Y);
        var copy = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        if (copy.Devices.Count(d => d.ClusterName == "Öğrenci bilgisayarları") != 3 || copy.Devices[1].PosX != before[1] + 10)
            throw new Exception("Küme kaydı hatalı.");
        capture(main, "dark", () =>
        {
            Command(Keys.Control | Keys.Shift | Keys.D);
            if (!canvas.DarkCanvas) throw new Exception("Koyu tuval açılamadı.");
        });
        Command(Keys.Control | Keys.Shift | Keys.D);
        if (canvas.DarkCanvas) throw new Exception("Koyu tuval kapatılamadı.");
        Key(Keys.Enter);
        Application.DoEvents();
        main.OwnedForms.OfType<PcDesktopForm>().Single().Close();
        canvas.SetCluster(canvas.Selected.ClusterName, null, []);
        if (p.Devices.Any(d => d.ClusterName != null)) throw new Exception("Küme çözülmedi.");
        Command(Keys.Control | Keys.Z);
        if (p.Devices.Count(d => d.ClusterName != null) != 3) throw new Exception("Küme geri alınamadı.");
        CheckCableMenu(p, canvas);
        Console.WriteLine("OK • Tuval klavyesi, küme taşıma, geri alma, yineleme, kayıt, dar pencere ve koyu tuval");
    }

    delegate bool WindowCallback(IntPtr handle, IntPtr state);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnumThreadWindows(uint thread, WindowCallback callback, IntPtr state);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    /// <summary>Kablo, port menüsünden gerçek tıklama yoluyla çekilir; menü kapanırken yok edilirse tıklama kaybolur.</summary>
    static void CheckCableMenu(NetSim.Core.Models.Project p, TopologyCanvasControl canvas)
    {
        canvas.RackAdd(NetSim.Core.Enums.DeviceType.Laptop);
        canvas.RackAdd(NetSim.Core.Enums.DeviceType.Laptop);
        var ends = p.Devices.TakeLast(2).ToArray();
        int links = p.Links.Count;
        canvas.BeginCable(NetSim.Core.Enums.CableType.CopperCrossOver);
        foreach (var end in ends)
        {
            typeof(TopologyCanvasControl).GetMethod("PickCable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(canvas, [end, new Point(20, 20), null]);
            Application.DoEvents();
            ContextMenuStrip ports = null;
            EnumThreadWindows(GetCurrentThreadId(), (handle, _) =>
            {
                if (Control.FromHandle(handle) is ContextMenuStrip { Visible: true } open) ports = open;
                return true;
            }, IntPtr.Zero);
            (ports ?? throw new Exception("Port menüsü açılmadı.")).Items[0].PerformClick();
            Application.DoEvents();
        }
        if (p.Links.Count != links + 1) throw new Exception("Port menüsünden kablo çekilemedi.");
    }
}
