using NetSim.Core.Assessment;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public class MvpTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"Devices":null}""")]
    [InlineData("""{"Devices":[null]}""")]
    [InlineData("""{"Devices":[],"Links":[null]}""")]
    [InlineData("""{"Devices":[],"Devices":[]}""")]
    [InlineData("""{"Devices":[{"Interfaces":null}]}""")]
    [InlineData("""{"Devices":[{"Hostname":"PC","Type":"Pc","Interfaces":[{"Name":"RS232","Media":"Rs232"}]}]}""")]
    [InlineData("""{"Devices":[{"Hostname":"PC","Type":999,"Interfaces":[{"Name":"LAN"}]}]}""")]
    [InlineData("""{"Devices":[{"Hostname":"PC","Interfaces":[{"Name":"LAN","Ipv6Prefix":129}]}]}""")]
    [InlineData("""{"Devices":[{"Hostname":"R","Interfaces":[{"Name":"LAN"}],"Ipv6Routes":[{"Prefix":"::/0","NextHop":"invalid"}]}]}""")]
    [InlineData("""{"Devices":[{"Hostname":"PC","Interfaces":[{"Name":"LAN"}]},{"Hostname":"pc","Interfaces":[{"Name":"LAN"}]}]}""")]
    [InlineData("""{"Devices":[{"Hostname":"SRV","Interfaces":[{"Name":"LAN"}],"Services":{"DhcpPools":[null]}}]}""")]
    public void MalformedDataRejected(string json) => Assert.Throws<InvalidDataException>(() => NsimJsonSerializer.Deserialize(json));

    [Fact]
    public void RejectsPortReuseAndDuplicateIds()
    {
        var p = LabSeedFactory.Lab01();
        p.Links.Add(new Link { SourceInterfaceId = p.Links[0].SourceInterfaceId, TargetInterfaceId = p.Links[0].TargetInterfaceId });
        Assert.Throws<InvalidDataException>(() => NsimJsonSerializer.Serialize(p));
        p.Links.RemoveAt(p.Links.Count - 1);
        p.Devices[0].Interfaces[0].InterfaceId = p.Devices[1].Interfaces[0].InterfaceId;
        Assert.Throws<InvalidDataException>(() => NsimJsonSerializer.Serialize(p));
    }

    [Fact]
    public void SaveReplacesOnlyTargetAndKeepsLastGoodVersion()
    {
        var folder = Directory.CreateTempSubdirectory("NetSim-");
        try
        {
            var target = Path.Combine(folder.FullName, "ağ.nsim");
            var p = ServiceExample.Build();
            File.WriteAllText(target + ".tmp", "başka çalışma");
            NsimJsonSerializer.Save(p, target);
            p.ProjectName = "İkinci sürüm";
            NsimJsonSerializer.Save(p, target);
            p.Devices.Add(p.Devices[0]);
            Assert.Throws<InvalidDataException>(() => NsimJsonSerializer.Save(p, target));
            Assert.Equal("İkinci sürüm", NsimJsonSerializer.Load(target).ProjectName);
            Assert.Null(NsimJsonSerializer.LoadStartupFile([]));
            Assert.Null(NsimJsonSerializer.LoadStartupFile([target + ".tmp"]));
            var startup = NsimJsonSerializer.LoadStartupFile([target]);
            Assert.NotNull(startup);
            Assert.Equal(target, startup.Value.Path);
            Assert.Equal("İkinci sürüm", startup.Value.Project.ProjectName);
            Assert.Equal("başka çalışma", File.ReadAllText(target + ".tmp"));
            Assert.ThrowsAny<IOException>(() => NsimJsonSerializer.Save(new Project(), folder.FullName + "/ağ.nsim/alt"));
            Assert.Equal(2, folder.GetFiles().Length);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void FailedMoveRemovesOwnTemporaryFile()
    {
        var folder = Directory.CreateTempSubdirectory("NetSim-");
        try
        {
            var target = folder.CreateSubdirectory("existing.nsim");
            var error = Record.Exception(() => NsimJsonSerializer.Save(new Project(), target.FullName));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.Empty(folder.GetFiles());
            Assert.True(target.Exists);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void StudentErrorsRemainEditable()
    {
        var p = LabSeedFactory.Lab01();
        var a = p.FindDevice("PC1")!.Interfaces[0];
        var b = p.FindDevice("PC2")!.Interfaces[0];
        b.IpAddress = a.IpAddress;
        var copy = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        Assert.Equal(a.IpAddress, copy.FindDevice("PC2")!.Interfaces[0].IpAddress);
        Assert.Contains(copy.Links, l => l.CableType == CableType.CopperCrossOver);
    }

    [Fact]
    public void AssessmentCancellationAndIncompleteRule()
    {
        var p = LabSeedFactory.Lab01();
        Assert.Throws<OperationCanceledException>(() => AssessmentEngine.Run(p, new CancellationToken(true)));
        p.AssessmentRules = [new() { TargetHostname = "PC1", Operator = RuleOperator.LinkUp }];
        Assert.False(Assert.Single(AssessmentEngine.Run(p).Results).Passed);
    }
}
