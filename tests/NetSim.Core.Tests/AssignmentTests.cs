using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public class AssignmentTests
{
    [Fact]
    public void ExistingLessonsAreEditableAndTotalOneHundred()
    {
        foreach (var make in new Func<NetSim.Core.Models.Project>[] { LabSeedFactory.Lab01, LabSeedFactory.Lab02,
            LabSeedFactory.Lab03, LabSeedFactory.Lab04, LabSeedFactory.Lab05, LabSeedFactory.Lab06,
            LabSeedFactory.Lab07, LabSeedFactory.Lab08, LabSeedFactory.Lab09 })
        {
            var p = make();
            Assert.Null(Assignments.Check(p, p.AssessmentRules));
        }
    }

    [Fact]
    public void ManualScoringRejectsInvalidInputs()
    {
        var p = LabSeedFactory.Lab03();
        p.AssessmentRules.Clear();
        var rule = new NetSim.Core.Models.AssessmentRule { Description = "Site", TargetHostname = "SRV-CORE",
            Points = 99, Operator = RuleOperator.TcpReachable, Value = "SRV-WEB", Expected = "80" };
        p.AssessmentRules.Add(rule);
        Assert.Throws<InvalidDataException>(() => NsimJsonSerializer.StudentCopy(p, "Ders", p.AssessmentRules));
        rule.Points = 100;
        rule.Expected = "65536";
        Assert.NotNull(Assignments.Check(p, p.AssessmentRules));
        rule.Expected = "80";
        Assert.Null(Assignments.Check(p, p.AssessmentRules));
        Assert.Equal(100, AssessmentEngine.Run(p).Score);
        rule.TargetHostname = "Hatalı";
        Assert.NotNull(Assignments.Validate(p, rule));
    }

    [Fact]
    public void IndependentStudentFilePreservesScoringWithoutInstructorHistory()
    {
        var p = LabSeedFactory.Lab03();
        var router = p.FindDevice("R1")!;
        RemoteTerminal.Configure(router, "egitmen", "sample", true);
        ConfigRenderer.SaveStartup(router, p);
        var report = AssessmentEngine.Run(p);
        Assignments.Archive(p, report);
        var root = Directory.CreateTempSubdirectory("NetSim-Assignment-");
        try
        {
            var path = Path.Combine(root.FullName, "student.nsim");
            var copy = NsimJsonSerializer.StudentCopy(p, "Ders", p.AssessmentRules);
            NsimJsonSerializer.Save(copy, path);
            var loaded = NsimJsonSerializer.Load(path);
            Assert.NotEqual(p.ProjectId, loaded.ProjectId);
            Assert.Equal(report.Score, AssessmentEngine.Run(loaded).Score);
            Assert.Empty(loaded.Reports);
            Assert.All(loaded.AssessmentRules, r => Assert.Empty(r.RemediationHint));
            Assert.DoesNotContain("egitmen", File.ReadAllText(path));
            Assert.Null(loaded.FindDevice("R1")!.RemoteAccount);
            Assert.Null(loaded.FindDevice("R1")!.StartupAccount);
            copy.Devices.Clear();
            copy.AssessmentRules[0].Points = 1;
            Assert.NotEmpty(p.Devices);
            Assert.NotEqual(1, p.AssessmentRules[0].Points);
            Assert.Single(p.Reports);
            Assert.NotNull(router.RemoteAccount);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void HistoricalScoresStayIndependentOfSubsequentChanges()
    {
        var p = LabSeedFactory.Lab01();
        var before = AssessmentEngine.Run(p);
        p.LoadedVersion = Guid.NewGuid();
        Assignments.Archive(p, before);
        string old = p.AssessmentRules[0].Description;
        p.AssessmentRules[0].Description = "Farklı";
        p.AssessmentRules[0].Points = 1;
        Assignments.Archive(p, AssessmentEngine.Run(p));
        var copy = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        Assert.Equal(2, copy.Reports.Count);
        Assert.Equal(old, copy.Reports[1].Rules[0].Description);
        Assert.Equal(100, copy.Reports[1].Rules.Sum(r => r.Points));
        Assert.Equal(p.LoadedVersion, copy.Reports[1].SourceVersion);
        Assert.Null(copy.LoadedVersion);
    }
}
