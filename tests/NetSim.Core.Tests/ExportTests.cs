using NetSim.Core.Assessment;
using NetSim.Core.Validation;

namespace NetSim.Core.Tests;

public class ExportTests
{
    [Fact]
    public void ReportKeepsNamesAndEscapesDelimitersAndLineBreaks()
    {
        var report = AssessmentEngine.Run(LabSeedFactory.Lab01()) with { ProjectName = "Ödev;\"A\"\r2" };
        report.Results[0].Rule.TargetHostname = "Kaydet";
        string csv = AssessmentEngine.ToCsv(report, text => text switch
        {
            "Kaydet" => "Save",
            "Proje" => "Project",
            "Puan" => "Score",
            _ => text
        });
        Assert.StartsWith("Project;\"Ödev;\"\"A\"\"\r2\"", csv);
        Assert.Contains(";Kaydet;", csv);
        Assert.Contains($"Score;{report.Score}/100", csv);
        Assert.StartsWith("Proje;", AssessmentEngine.ToCsv(report));
    }

    [Fact]
    public void PlannersTranslateOnlyHeadersAndQuoteUserFields()
    {
        string ip = IpPlanner.ToCsv([new("10.0.0.0", 24, "-", "-", 2, 254, "A, \"B\"")], _ => "Translated");
        Assert.StartsWith("Translated\n10.0.0.0", ip);
        Assert.EndsWith("\"A, \"\"B\"\"\"\n", ip);
        string vlsm = VlsmPlanner.ToCsv([new("Şube; \"B\"", 5, 0x0a000000, 29)], _ => "Translated");
        Assert.StartsWith("Translated\n\"Şube; \"\"B\"\"\";5;6;10.0.0.0/29;", vlsm);
    }

    [Fact]
    public void RouterWithoutDhcpPoolGetsActionableFeedback()
    {
        var report = AssessmentEngine.Run(LabSeedFactory.Lab08());
        Assert.Contains(report.Results, r => !r.Passed && r.Detail.Contains("DHCP havuzu yapılandırılmamış"));
    }
}
