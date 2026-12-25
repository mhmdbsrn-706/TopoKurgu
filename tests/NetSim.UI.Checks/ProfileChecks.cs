using NetSim.Core.Assessment;
using NetSim.Data;
using NetSim.Data.Serialization;

internal static partial class Program
{
    // Runs off the UI thread. The test table belongs to one tempdb connection.
    static async Task CheckProfile(string folder, string profile, string sample)
    {
        if (profile is not ("WithSql" or "WithoutSql")) throw new ArgumentException("WithSql|WithoutSql");
        var project = NsimJsonSerializer.Load(sample);
        string copy = Path.Combine(folder, "student-copy.nsim");
        project.ProjectName = "Öğrenci • " + project.ProjectName;
        string expected = NsimJsonSerializer.Serialize(project);
        NsimJsonSerializer.Save(project, copy);
        var reopened = NsimJsonSerializer.Load(copy);
        if (NsimJsonSerializer.Serialize(reopened) != expected) throw new Exception("Local file mismatch");
        var report = AssessmentEngine.Run(reopened);
        foreach (string protocol in new[] { "IPv4", "IPv6" })
        {
            var matrix = report.Matrices.Single(m => m.Protocol == protocol);
            if (matrix.Hosts.Count != 9 || matrix.Cells.Count != 72) throw new Exception(protocol);
            Console.WriteLine($"OK {protocol} • 9 hosts, 72 attempts, {matrix.Cells.Count(c => c.Success)} replies");
        }

        using var library = new SqlProjectLibrary(temporary: true);
        if (profile == "WithSql")
        {
            var id = await library.SaveAsync(reopened);
            if ((await library.ListAsync()).Single().Id != id ||
                NsimJsonSerializer.Serialize(await library.LoadAsync(id)) != expected)
                throw new Exception("SQL round trip failed");
            Console.WriteLine("OK SQLEXPRESS • temporary table, save, list and load");
        }
        else
        {
            try { await library.ListAsync(); }
            catch (Microsoft.Data.SqlClient.SqlException)
            {
                Console.WriteLine("OK SQLEXPRESS unavailable • local copy verified");
                return;
            }
            throw new Exception("SQLEXPRESS is reachable");
        }
    }
}
