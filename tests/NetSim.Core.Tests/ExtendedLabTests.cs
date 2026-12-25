using NetSim.Core.Assessment;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

public class ExtendedLabTests
{
    internal static Project SolveRouting(bool ospf)
    {
        var p = ospf ? Lab07() : Lab06();
        foreach (int n in new[] { 1, 2 })
        {
            string router = $"R{n}";
            if (ospf)
                LabScenarioTests.Cli(p, router, "en", "conf t", "router ospf 1", $"network 10.10.{n}.0 0.0.0.255 area 0", "network 172.16.0.0 0.0.0.3 area 0", "end");
            else
                LabScenarioTests.Cli(p, router, "en", "conf t", "router rip", "version 2", "network 10.0.0.0", "network 172.16.0.0", "end");
        }
        return p;
    }

    internal static Project SolveRelay()
    {
        var p = Lab08();
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "ip dhcp pool LAN1", "network 10.10.1.0 255.255.255.0", "default-router 10.10.1.1", "end");
        var engine = new SimulationEngine(p);
        var pc = p.FindDevice("PC1")!;
        Assert.False(engine.RenewDhcp(pc).Success);
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "interface g0/0", "ip helper-address 172.16.0.2", "end");
        Assert.True(engine.RenewDhcp(pc).Success);
        return p;
    }

    internal static Project SolveV6()
    {
        var p = Lab09();
        foreach (int n in new[] { 1, 2 })
            Assert.Null(Ipv6.Configure(p.FindDevice($"PC{n}")!.Interfaces[0], $"2001:db8:{n}::10/64", $"2001:db8:{n}::1"));
        return p;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RouteSelectionMatchesForwarding(bool ospf)
    {
        var p = SolveRouting(ospf);
        var valid = AssessmentEngine.Run(p);
        Assert.Equal(100, valid.Score);
        Assert.DoesNotContain(valid.Diagnostics, d => d.Category == "Yönlendirme");
        p.FindDevice("R1")!.FindInterface("Serial0/0/0")!.AdminUp = false;
        var broken = AssessmentEngine.Run(p);
        Assert.Contains(broken.Diagnostics, d => d.Category == "Yönlendirme");
        Assert.Equal(ospf ? 20 : 0, broken.Score);
        Assert.DoesNotContain(broken.Results, r => r.Rule.Operator == RuleOperator.HasRoute && r.Passed);
    }

    [Fact]
    public void OspfWanRequiresMatchingAreasAndLabRequestsAreaZero()
    {
        var p = SolveRouting(true);
        p.FindDevice("R2")!.Ospf!.Networks[1] = "172.16.0.0 0.0.0.3 area 1";
        Assert.False(AssessmentEngine.Run(p).Cell("PC1", "PC2")!.Success);
        p.FindDevice("R1")!.Ospf!.Networks[1] = "172.16.0.0 0.0.0.3 area 1";
        // Alan 1, birbirinden kopuk iki omurga parçasını birleştiremez.
        Assert.False(AssessmentEngine.Run(p).Cell("PC1", "PC2")!.Success);
        foreach (var r in p.Devices.Where(d => d.Ospf != null))
            r.Ospf!.Networks[0] = r.Ospf.Networks[0].Replace("area 0", "area 1");
        var report = AssessmentEngine.Run(p);
        Assert.True(report.Cell("PC1", "PC2")!.Success);
        Assert.Equal(80, report.Score);
    }

    [Fact]
    public void ReachableUsingStaticRouteDoesNotEarnRipOrOspfPoints()
    {
        var p = Lab06();
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "ip route 10.10.2.0 255.255.255.0 172.16.0.2");
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "ip route 10.10.1.0 255.255.255.0 172.16.0.1");
        Assert.Equal(40, AssessmentEngine.Run(p).Score);
        p.AssessmentRules = Lab07().AssessmentRules;
        Assert.Equal(40, AssessmentEngine.Run(p).Score);
        var rip = SolveRouting(false);
        rip.AssessmentRules = Lab02().AssessmentRules;
        Assert.Equal(60, AssessmentEngine.Run(rip).Score);
    }

    [Fact]
    public void LeaseRequiresBothDhcpModeAndServerBinding()
    {
        var p = SolveRelay();
        var nic = p.FindDevice("PC1")!.Interfaces[0];
        nic.DhcpEnabled = false;
        Assert.Equal(70, AssessmentEngine.Run(p).Score);
        nic.DhcpEnabled = true;
        p.FindDevice("R2")!.Services!.Leases.Clear();
        Assert.Equal(70, AssessmentEngine.Run(p).Score);
    }

    [Fact]
    public void V6OnlyMatrixAndLostReturnPath()
    {
        var p = SolveV6();
        var report = AssessmentEngine.Run(p);
        Assert.True(Assert.Single(report.Matrices).Ipv6);
        Assert.Equal(2, report.PingMatrix.Count);
        Assert.All(report.PingMatrix, c => Assert.True(c.Success));
        p.FindDevice("PC2")!.Interfaces[0].Ipv6Gateway = null;
        var failed = AssessmentEngine.Run(p);
        Assert.All(failed.PingMatrix, c => Assert.False(c.Success));
        Assert.Equal(25, failed.Score);
    }

    [Fact]
    public void DualStackSeparatesResultsAndExportsBothWithoutChangingProject()
    {
        var p = ServiceExample.Build();
        p.FindDevice("HQ-PC-01")!.Interfaces[0].Ipv6Gateway = null;
        var before = NsimJsonSerializer.Serialize(p);
        var report = AssessmentEngine.Run(p);
        Assert.Equal(2, report.Matrices.Count);
        Assert.True(report.Matrices[0].Cell("HQ-PC-01", "DNS-Server-01")!.Success);
        Assert.False(report.Matrices[1].Cell("HQ-PC-01", "DNS-Server-01")!.Success);
        var csv = AssessmentEngine.ToCsv(report);
        Assert.Contains("IPv4", csv);
        Assert.Contains("IPv6", csv);
        Assert.DoesNotContain("0/0", csv);
        Assert.Equal(before, NsimJsonSerializer.Serialize(p));
    }
}
