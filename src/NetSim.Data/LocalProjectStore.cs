using NetSim.Core.Models;
using NetSim.Data.Serialization;

namespace NetSim.Data;

public sealed record LocalCopy(Guid Id, Guid ProjectId, string Name, DateTime SavedAt, int Devices,
    bool Recovery, bool Fallback, string Source);

/// <summary>Kurtarmalar oturum, elle kayıt geçmişi ise proje kimliği bazında ayrılır.</summary>
public sealed class LocalProjectStore
{
    private readonly string _root;
    private string RecoveryRoot => Path.Combine(_root, "Recovery");
    private string Versions => Path.Combine(_root, "Versions");
    public const int HistoryLimit = 20;

    public LocalProjectStore(string? root = null) => _root = root ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetSimStudio");

    internal string SessionFolder(Guid id) => Path.Combine(RecoveryRoot, id.ToString("N"));
    private string HistoryFolder(Guid id) => Path.Combine(Versions, id.ToString("N"));

    internal static FileStream Lock(string folder) => new(Path.Combine(folder, "active.lock"),
        FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    public RecoverySession StartSession() => new(this);

    public static bool IsStorageError(Exception e) =>
        e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException;

    public string Save(Project project, string path)
    {
        var json = NsimJsonSerializer.Serialize(project);
        if (File.Exists(path))
        {
            var previous = File.ReadAllText(path);
            if (previous != json)
            {
                // Tanınmayan veya bozuk bir dosya sessizce ezilmez.
                var old = NsimJsonSerializer.Deserialize(previous);
                Remember(old.ProjectId, previous);
            }
        }
        NsimJsonSerializer.WriteAtomically(json, path);
        return json;
    }

    private void Remember(Guid projectId, string json)
    {
        string folder = HistoryFolder(projectId);
        Directory.CreateDirectory(folder);
        using var guard = Lock(folder);
        var versions = new DirectoryInfo(folder).EnumerateFiles("*.nsim")
            .Where(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "N", out _))
            .OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        if (versions.Count > 0 && File.ReadAllText(versions[0].FullName) == json) return;
        NsimJsonSerializer.WriteAtomically(json, Path.Combine(folder, $"{Guid.NewGuid():N}.nsim"));
        foreach (var old in versions.Skip(HistoryLimit - 1)) File.Delete(old.FullName);
    }

    public IReadOnlyList<LocalCopy> List(bool recovery, Guid? projectId = null)
    {
        var items = new List<LocalCopy>();
        var parent = recovery ? RecoveryRoot : Versions;
        if (!Directory.Exists(parent)) return items;
        foreach (string folder in Directory.EnumerateDirectories(parent))
        {
            if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out var id)) continue;
            if (!recovery && projectId != null && id != projectId) continue;
            try
            {
                if (recovery)
                {
                    using var guard = Lock(folder); // Başka bir süreçte açık olan oturumu atla.
                    string source = Path.Combine(folder, "source.txt");
                    string label = File.Exists(source) ? File.ReadAllText(source) : "";
                    foreach (bool fallback in new[] { false, true })
                        if (ReadItem(Path.Combine(folder, fallback ? "previous.nsim" : "current.nsim"),
                            id, true, fallback, label) is { } item)
                        {
                            items.Add(item);
                            break;
                        }
                }
                else
                {
                    foreach (var file in Directory.EnumerateFiles(folder, "*.nsim"))
                        if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var version)
                            && ReadItem(file, version, false, false, "") is { } item && item.ProjectId == id)
                            items.Add(item);
                }
            }
            catch (Exception e) when (IsStorageError(e)) { /* kilitli veya artık mevcut değil */ }
        }
        return items.OrderByDescending(v => v.SavedAt).ToList();
    }

    private static LocalCopy? ReadItem(string file, Guid id, bool recovery, bool fallback, string label)
    {
        if (!File.Exists(file)) return null;
        try
        {
            var project = NsimJsonSerializer.Load(file);
            return new(id, project.ProjectId, project.ProjectName, File.GetLastWriteTime(file),
                project.Devices.Count, recovery, fallback, label);
        }
        catch (Exception e) when (IsStorageError(e)) { return null; }
    }

    // Seçim sırasında gelen proje yalnız bir kopyadır. Dosya yolu kullanıcı onayı olmadan kullanılmaz.
    public Project Open(LocalCopy copy)
    {
        string folder = copy.Recovery ? SessionFolder(copy.Id) : HistoryFolder(copy.ProjectId);
        using var guard = Lock(folder);
        string file = copy.Recovery ? (copy.Fallback ? "previous.nsim" : "current.nsim") : $"{copy.Id:N}.nsim";
        var project = NsimJsonSerializer.Load(Path.Combine(folder, file));
        if (project.ProjectId != copy.ProjectId) throw new InvalidDataException("Kopyanın proje kimliği değişti.");
        return project;
    }

    // Sadece yeni oturumun ilk kaydı başarılı olduktan sonra eski kurtarmayı geçmişe taşı.
    public void ArchiveRecovery(LocalCopy copy)
    {
        if (!copy.Recovery) return;
        string folder = SessionFolder(copy.Id);
        if (!Directory.Exists(folder)) return;
        using (var guard = Lock(folder))
        {
            string json = File.ReadAllText(Path.Combine(folder, copy.Fallback ? "previous.nsim" : "current.nsim"));
            if (NsimJsonSerializer.Deserialize(json).ProjectId != copy.ProjectId)
                throw new InvalidDataException("Kurtarma dosyası değişti.");
            Remember(copy.ProjectId, json);
            Clear(folder);
        }
        TryRemoveEmpty(folder);
    }

    internal static void Clear(string folder)
    {
        foreach (var name in new[] { "previous.nsim", "current.nsim", "source.txt" })
            File.Delete(Path.Combine(folder, name));
    }

    internal static void TryRemoveEmpty(string folder)
    {
        try { Directory.Delete(folder, recursive: false); }
        catch (Exception e) when (IsStorageError(e)) { }
    }
}

public sealed class RecoverySession : IDisposable
{
    private readonly string _folder;
    private FileStream? _guard;
    private string? _last;
    private bool _closed;
    internal RecoverySession(LocalProjectStore store) => _folder = store.SessionFolder(Guid.NewGuid());

    public bool Checkpoint(Project project, string? originalPath)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        var json = NsimJsonSerializer.Serialize(project);
        if (_last == json) return false;
        Directory.CreateDirectory(_folder);
        _guard ??= LocalProjectStore.Lock(_folder);
        if (_last == null && originalPath != null)
            NsimJsonSerializer.WriteAtomically(originalPath, Path.Combine(_folder, "source.txt"));
        NsimJsonSerializer.WriteAtomically(json, Path.Combine(_folder, "current.nsim"), Path.Combine(_folder, "previous.nsim"));
        _last = json;
        return true;
    }

    public void Reset()
    {
        if (_guard == null) return;
        LocalProjectStore.Clear(_folder);
        _last = null;
    }

    public void Complete()
    {
        try { Reset(); }
        finally { Dispose(); }
    }

    // Beklenmedik kapanışta kilit kalkar, kurtarma belgesi yerinde kalır.
    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _guard?.Dispose();
        if (_guard != null) LocalProjectStore.TryRemoveEmpty(_folder);
    }
}
