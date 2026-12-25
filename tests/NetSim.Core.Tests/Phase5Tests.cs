using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

public class AssessmentTests
{
    [Fact]
    public void EveryLab_HasExactly100Points()
    {
        foreach (var t in Templates.Where(t => t.Code != "EMPTY"))
            Assert.Equal(100, t.Build().AssessmentRules.Sum(r => r.Points));
    }

    [Fact]
    public void Lab02_MissingRoutesDetected_ThenSolvedGives100()
    {
        var p = Lab02();
        var report = AssessmentEngine.Run(p);
        Assert.Equal(0, report.Score);
        Assert.Contains(report.Diagnostics, d => d.Hostname == "R1" && d.Category == "Yönlendirme" && d.Message.Contains("10.10.2.0/24"));
        Assert.Contains(report.Diagnostics, d => d.Hostname == "R2" && d.Message.Contains("10.10.1.0/24"));
        Assert.Contains(report.Diagnostics, d => d.Hostname == "R1" && d.Message.Contains("administratively down"));
        Assert.False(report.Cell("PC1", "PC2")!.Success);

        var r1 = new TerminalSession(p.FindDevice("R1")!, p, new SimulationEngine(p));
        foreach (var line in new[] { "en", "conf t", "int s0/0/0", "no shut", "exit", "ip route 10.10.2.0 255.255.255.0 172.16.0.2" }) r1.Execute(line);
        report = AssessmentEngine.Run(p);
        Assert.Contains(report.Diagnostics, d => d.Message.Contains("clock rate"));        // DCE saat yok
        Assert.Contains(report.Diagnostics, d => d.Hostname == "R2" && d.Category == "Yönlendirme"); // dönüş rotası eksik
        Assert.Equal(20, report.Score); // yalnız R1 rotası

        r1.Execute("int s0/0/0"); r1.Execute("clock rate 64000");
        var r2 = new TerminalSession(p.FindDevice("R2")!, p, new SimulationEngine(p));
        foreach (var line in new[] { "en", "conf t", "ip route 10.10.1.0 255.255.255.0 172.16.0.1" }) r2.Execute(line);
        report = AssessmentEngine.Run(p);
        Assert.Equal((100, 100, 100), (report.Score, report.MaxScore, report.Percent));
        Assert.DoesNotContain(report.Diagnostics, d => d.Severity <= Severity.High);
        Assert.True(report.Cell("PC1", "PC2")!.Success && report.Cell("PC2", "PC1")!.Success);
    }

    internal static Models.Project Lab01Solved()
    {
        var p = Lab01();
        p.Links.Single(l => l.CableType == CableType.CopperCrossOver).CableType = CableType.CopperStraightThrough;
        p.FindDevice("PC3")!.SetIp("FastEthernet0", "192.168.1.12", "255.255.255.0");
        p.FindDevice("SRV1")!.SetIp("FastEthernet0", "192.168.1.50", "255.255.255.0");
        return p;
    }

    [Fact]
    public void Lab01_UnsolvedFindsCable_SolvedIs100_VlanMismatchDetected()
    {
        var unsolved = AssessmentEngine.Run(Lab01());
        Assert.Equal(0, unsolved.Score);
        Assert.Contains(unsolved.Diagnostics, d => d.Category == "Kablo" && d.Hint.Contains("düz"));

        var p = Lab01Solved();
        Assert.Equal(100, AssessmentEngine.Run(p).Score);

        p.FindDevice("SW1")!.FindInterface("FastEthernet0/3")!.AccessVlanId = 20; // PC3 yanlış VLAN'a
        var report = AssessmentEngine.Run(p);
        var vlan = Assert.Single(report.Diagnostics, d => d.Category == "VLAN" && d.Severity == Severity.High);
        Assert.Equal("SW1", vlan.Hostname);
        Assert.Contains("PC3", vlan.Message);
        Assert.Contains("switchport access vlan 1", vlan.Hint);
        Assert.Equal(80, report.Score); // PC3 → PC2 ping kaldı
        Assert.False(report.Cell("PC3", "PC1")!.Success);
    }

    [Fact]
    public void Lab03_SolvedAfterDhcp_Gives100()
    {
        var p = ServicesTests.Lab03Solved();
        var engine = new SimulationEngine(p);
        Assert.Equal(30, AssessmentEngine.Run(p).Score); // servisler hazır, istemciler henüz adres almadı
        engine.RenewDhcp(p.FindDevice("PC1")!);
        engine.RenewDhcp(p.FindDevice("PC2")!);
        Assert.Equal(100, AssessmentEngine.Run(p).Score);
    }

    [Fact]
    public void Run_DoesNotChangeProject_AndRulesPersist()
    {
        var p = Lab02();
        var before = NsimJsonSerializer.Serialize(p);
        AssessmentEngine.Run(p);
        Assert.Equal(before, NsimJsonSerializer.Serialize(p));

        var back = NsimJsonSerializer.Deserialize(before);
        Assert.Equal(4, back.AssessmentRules.Count);
        Assert.Equal(RuleOperator.HasRoute, back.AssessmentRules[1].Operator);
    }

    [Fact]
    public void DeletedDevice_RuleFailsGracefully_CsvHasSections()
    {
        var p = Lab01Solved();
        p.Devices.Remove(p.FindDevice("PC3")!);
        p.Links.RemoveAll(l => p.FindInterfaceOwner(l.SourceInterfaceId) is null || p.FindInterfaceOwner(l.TargetInterfaceId) is null);
        var report = AssessmentEngine.Run(p);
        Assert.Contains(report.Results, r => !r.Passed && r.Detail.Contains("bulunamadı"));

        var csv = AssessmentEngine.ToCsv(report);
        Assert.Contains($"Puan;{report.Score}/100", csv);
        Assert.Contains("Ping Matrisi (satır=kaynak);PC1;PC2;SRV1", csv);
        Assert.Contains("PC1;-;OK;OK", csv);
    }
}
