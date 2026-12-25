using NetSim.UI.Forms;

namespace NetSim.UI;

internal static class Program
{
    private static readonly string CrashLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetSimStudio", "crash.log");

    [STAThread]
    private static void Main(string[] args)
    {
        // Kritik çökme yok: UI hataları kaydedilir, kullanıcı uyarılır, uygulama açık kalır (proje kaydedilebilir).
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Log(e.Exception);
            Lang.Alert(null, $"Beklenmeyen bir hata oluştu; uygulama çalışmaya devam ediyor.\n\n{e.Exception.Message}\n\nAyrıntılar: {CrashLog}",
                "TopoKurgu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log(ex); };

        ApplicationConfiguration.Initialize();
        StudioLook.Load(Path.Combine(Path.GetDirectoryName(CrashLog)!, "preferences.json"));
        (NetSim.Core.Models.Project Project, string Path)? startup = null;
        try { startup = NetSim.Data.Serialization.NsimJsonSerializer.LoadStartupFile(args); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Lang.Alert(null, ex.Message, "Dosya açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        if (startup is { } file)
        {
            Application.Run(new MainWorkspaceForm(file.Project, file.Path));
            return;
        }
        using var hub = new StartHubForm(offerRecovery: true);
        if (hub.ShowDialog() != DialogResult.OK || hub.SelectedProject is null) return;
        Application.Run(new MainWorkspaceForm(hub.SelectedProject, hub.SelectedPath, hub.FromLibrary, hub.Copy));
    }

    private static void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLog)!);
            File.AppendAllText(CrashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException) { } // günlük yazılamazsa asıl hatayı gölgelemesin
        catch (UnauthorizedAccessException) { }
    }
}
