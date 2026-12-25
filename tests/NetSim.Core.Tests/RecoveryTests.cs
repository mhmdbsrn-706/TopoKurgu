using NetSim.Core.Assessment;
using NetSim.Core.Models;
using NetSim.Data;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public sealed class RecoveryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("NetSim-Session-");
    private readonly LocalProjectStore _store;
    private string FileName => Path.Combine(_root.FullName, "Çalışmam.nsim");
    public RecoveryTests() => _store = new(_root.FullName);
    public void Dispose() => _root.Delete(true);

    [Fact]
    public void AutosaveNeverChangesOriginalAndSkipsDuplicateContent()
    {
        var p = ServiceExample.Build();
        var original = _store.Save(p, FileName);
        p.ProjectName = "Deneme";
        using var session = _store.StartSession();
        Assert.True(session.Checkpoint(p, FileName));
        Assert.False(session.Checkpoint(p, FileName));
        Assert.Equal(original, File.ReadAllText(FileName));
        Assert.Empty(_store.List(true));
        session.Dispose();
        var found = Assert.Single(_store.List(true));
        Assert.Equal(FileName, found.Source);
        Assert.Equal(NsimJsonSerializer.Serialize(p), NsimJsonSerializer.Serialize(_store.Open(found)));
    }

    [Fact]
    public void TwoActiveSessionsStayIndependentEvenForSameProject()
    {
        var p = LabSeedFactory.Lab01();
        using var a = _store.StartSession();
        using var b = _store.StartSession();
        a.Checkpoint(p, null);
        p.ProjectName = "İkinci oturum";
        b.Checkpoint(p, null);
        Assert.Empty(_store.List(true));
        a.Dispose();
        var first = Assert.Single(_store.List(true));
        Assert.NotEqual(p.ProjectName, _store.Open(first).ProjectName);
        b.Dispose();
        Assert.Equal(2, _store.List(true).Count);
        _store.ArchiveRecovery(first);
        Assert.Equal(p.ProjectName, Assert.Single(_store.List(true)).Name);
    }

    [Fact]
    public void CleanExitAndExplicitSaveRemoveOnlyThisSession()
    {
        var p = LabSeedFactory.Lab01();
        using var session = _store.StartSession();
        session.Checkpoint(p, null);
        _store.Save(p, FileName);
        session.Reset();
        Assert.DoesNotContain(_root.GetFiles("*.nsim", SearchOption.AllDirectories), f => f.FullName != FileName);
        p.ProjectName = "B";
        session.Checkpoint(p, FileName);
        session.Complete();
        Assert.Empty(_store.List(true));
        Assert.Single(_root.GetFiles("*.nsim", SearchOption.AllDirectories));
    }

    [Fact]
    public void DamagedLastSnapshotFallsBackToValidCopy()
    {
        var p = LabSeedFactory.Lab09();
        using (var s = _store.StartSession())
        {
            foreach (string version in new[] { "Bir", "İki", "Üç" })
            {
                p.ProjectName = version;
                s.Checkpoint(p, null);
            }
        }
        var current = Assert.Single(_root.GetFiles("current.nsim", SearchOption.AllDirectories));
        File.WriteAllText(current.FullName, "{ damaged");
        var copy = Assert.Single(_store.List(true));
        Assert.True(copy.Fallback);
        Assert.Equal("İki", _store.Open(copy).ProjectName);
        File.WriteAllText(Path.Combine(current.DirectoryName!, "previous.nsim"), "{");
        Assert.Empty(_store.List(true));
        Assert.Throws<InvalidDataException>(() => _store.Open(copy));
    }

    [Fact]
    public void RestoreIsNonDestructiveAndKeepsRecoveredVersion()
    {
        var p = LabSeedFactory.Lab06();
        _store.Save(p, FileName);
        p.ProjectName = "Kurtarılacak";
        using (var s = _store.StartSession()) s.Checkpoint(p, FileName);
        var copy = Assert.Single(_store.List(true));
        var restored = _store.Open(copy);
        Assert.Single(_store.List(true));
        using var resumed = _store.StartSession();
        resumed.Checkpoint(restored, null);
        _store.ArchiveRecovery(copy);
        Assert.Empty(_store.List(true));
        Assert.Equal("Kurtarılacak", _store.Open(Assert.Single(_store.List(false))).ProjectName);
        Assert.NotEqual(restored.ProjectName, NsimJsonSerializer.Load(FileName).ProjectName);
        resumed.Complete();
    }

    [Fact]
    public void HistoryIsBoundedAndOpeningOldVersionNeverOverwritesNew()
    {
        var p = LabSeedFactory.Lab03();
        for (int i = 0; i < LocalProjectStore.HistoryLimit + 4; i++)
        {
            p.ProjectName = "V" + i;
            _store.Save(p, FileName);
        }
        _store.Save(p, FileName);
        var history = _store.List(false, p.ProjectId);
        Assert.Equal(LocalProjectStore.HistoryLimit, history.Count);
        Assert.Empty(_store.List(false, Guid.NewGuid()));
        var old = _store.Open(history.First(v => v.Name == "V15"));
        Assert.Equal("V15", old.ProjectName);
        Assert.Equal(p.ProjectName, NsimJsonSerializer.Load(FileName).ProjectName);
        _store.Save(old, FileName);
        Assert.Equal("V15", NsimJsonSerializer.Load(FileName).ProjectName);
        Assert.Contains(_store.List(false), item => item.Name == p.ProjectName);
    }

    [Fact]
    public void LockedSnapshotCanBeRetriedAndOnlyLastTwoVersionsRemain()
    {
        var p = LabSeedFactory.Lab01();
        using (var session = _store.StartSession())
        {
            p.ProjectName = "Bir";
            session.Checkpoint(p, null);
            var latest = _root.GetFiles("current.nsim", SearchOption.AllDirectories).Single();
            p.ProjectName = "İki";
            using (var locked = File.Open(latest.FullName, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.ThrowsAny<IOException>(() => session.Checkpoint(p, null));
            Assert.Equal("Bir", NsimJsonSerializer.Load(latest.FullName).ProjectName);
            Assert.True(session.Checkpoint(p, null));
            p.ProjectName = "Üç";
            Assert.True(session.Checkpoint(p, null));
            Assert.Equal(2, _root.GetFiles("*.nsim", SearchOption.AllDirectories).Length);
            Assert.Equal("İki", NsimJsonSerializer.Load(Path.Combine(latest.DirectoryName!, "previous.nsim")).ProjectName);
        }
        Assert.Equal("Üç", Assert.Single(_store.List(true)).Name);
    }

    [Fact]
    public void FailedCheckpointAndSaveLeaveValidDocumentsIntact()
    {
        var p = LabSeedFactory.Lab03();
        string original = _store.Save(p, FileName);
        using (var s = _store.StartSession())
        {
            p.ProjectName = "Sağlam kopya";
            s.Checkpoint(p, FileName);
            p.Devices.Add(p.Devices[0]);
            Assert.Throws<InvalidDataException>(() => s.Checkpoint(p, FileName));
            Assert.Throws<InvalidDataException>(() => _store.Save(p, FileName));
        }
        Assert.Equal(original, File.ReadAllText(FileName));
        Assert.Equal("Sağlam kopya", Assert.Single(_store.List(true)).Name);
    }
}
