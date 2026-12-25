using NetSim.Core.Assessment;
using NetSim.Data.Serialization;
using NetSim.Core.Validation;
using NetSim.Core.Simulation;
using NetSim.Core.Cli;
using NetSim.UI.Forms;
using NetSim.UI.Theme;

internal static partial class Program
{
    static void CheckLanguage(string folder, Action<Form,string,Action> capture, bool pdf)
    {
        StudioLook.Load(Path.Combine(folder, "language.json"));
        foreach (var lab in LabSeedFactory.Templates.Where(t => t.Code != "EMPTY"))
        {
            var project = lab.Build();
            var report = AssessmentEngine.Run(project);
            var snapshot = NsimJsonSerializer.Serialize(project);
            StudioLook.Set(false, false);
            var original = AssessmentEngine.ToCsv(report);
            if (original != AssessmentEngine.ToCsv(report, Lang.T))
                throw new Exception("TR " + lab.Code);
            StudioLook.Set(true, true);
            var english = AssessmentEngine.ToCsv(report, Lang.T);
            File.WriteAllText(Path.Combine(folder, lab.Code + ".csv"), english);
            if (pdf && lab.Code == "LAB-07") CheckResultsForm.PrintPdf(report, Path.Combine(folder, "ospf-en.pdf"));
            var body = english[(english.IndexOf('\n') + 1)..];
            if (!english.StartsWith("Project;" + project.ProjectName) ||
                !body.Contains($"Score;{report.Score}/100;{report.Percent}%") ||
                !body.Contains("Category;Rule;Device;Score;Status;Detail;Suggestion") ||
                !body.Contains("Severity;Device;Category;Finding;Suggestion") ||
                !body.Contains("Ping matrix (row = source)") ||
                (body + Lang.T(lab.Title) + Lang.T(lab.Description)).IndexOfAny("ıİğĞÜüŞşÇçÖö".ToCharArray()) >= 0 ||
                System.Text.RegularExpressions.Regex.IsMatch(body, @"\b(yok|beklenen|izinli|rota|durumu|sunucu|adresi)\b"))
                throw new Exception("EN " + lab.Code);
            if (snapshot != NsimJsonSerializer.Serialize(project)) throw new Exception("Changed " + lab.Code);
            Console.WriteLine("OK " + lab.Code);
        }

        foreach (var lab in new[] { LabSeedFactory.Lab07(), LabSeedFactory.Lab09() })
        {
            var engine = new SimulationEngine(lab);
            for (int n = 1; n <= 2; n++)
            {
                if (lab.ProjectName.StartsWith("LAB-09"))
                    Ipv6.Configure(lab.FindDevice($"PC{n}").FindInterface("FastEthernet0"), $"2001:db8:{n}::10/64", $"2001:db8:{n}::1");
                else
                {
                    var cli = new TerminalSession(lab.FindDevice($"R{n}"), lab, engine);
                    foreach (string line in new[] { "en", "conf t", "router ospf 1", $"network 10.10.{n}.0 0.0.0.255 area 0", "network 172.16.0.0 0.0.0.3 area 0", "end" })
                        cli.Execute(line);
                }
            }
            var csv = AssessmentEngine.ToCsv(AssessmentEngine.Run(lab), Lang.T);
            if (!csv.Contains("Score;100/100;100%") || csv.Contains("üzerinde") || csv.Contains("alanı") || !csv.Contains(";PASS;"))
                throw new Exception(csv);
            Console.WriteLine($"OK 100/100 {lab.ProjectName}");
        }
        if (!IpPlanner.ToCsv([], Lang.T).StartsWith("Network,Prefix") ||
            !VlsmPlanner.ToCsv([], Lang.T).StartsWith("Name;Requested")) throw new Exception("EN planner headers");
        var lab7 = LabSeedFactory.Lab07();
        Assignments.Archive(lab7, AssessmentEngine.Run(lab7));
        string saved = NsimJsonSerializer.Serialize(lab7);
        using var history = new ReportHistoryForm(lab7);
        using var results = new CheckResultsForm(lab7);
        var text = Children(history).OfType<RichTextBox>().Single();
        capture(history, "archive-en", () =>
        {
            if (!text.Text.Contains("Expected OSPF area 0") || !text.Text.Contains("R1 has no route"))
                throw new Exception("EN archive " + text.Text);
        });
        capture(results, "results-en", () =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!results.HasReport && clock.Elapsed.TotalSeconds < 15) { Application.DoEvents(); Thread.Sleep(10); }
            var tree = Children(results).OfType<TreeView>().Single();
            var detail = Children(results).OfType<TextBox>().Single(x => x.Multiline);
            var rule = tree.Nodes[0].Nodes[0];
            tree.SelectedNode = rule;
            foreach (bool english in new[] { false, true })
            {
                StudioLook.Set(true, english);
                Application.DoEvents();
                var expected = english ? "Expected OSPF area 0" : "beklenen OSPF alanı 0";
                if (tree.SelectedNode != rule || !rule.ToolTipText.Contains(expected) ||
                    !text.Text.Contains(expected) || !detail.Text.Contains(expected) ||
                    !detail.Text.Contains(english ? "Suggestion:" : "Öneri:"))
                    throw new Exception("Live translation " + detail.Text);
            }
        });
        if (saved != NsimJsonSerializer.Serialize(lab7)) throw new Exception("Archive changed");
        if (pdf)
        {
            using var stream = File.OpenRead(Path.Combine(folder, "ospf-en.pdf"));
            Span<byte> magic = stackalloc byte[5];
            stream.ReadExactly(magic);
            if (!magic.SequenceEqual("%PDF-"u8) || stream.Length < 1000) throw new Exception("PDF");
        }
        Console.WriteLine("OK • TR/EN archive, selected rule, hint, tooltip and project data");
    }
}
