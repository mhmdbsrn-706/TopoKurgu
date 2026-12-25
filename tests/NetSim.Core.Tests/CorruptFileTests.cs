using System.Text.Json.Nodes;
using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Models;
using NetSim.Core.Validation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

/// <summary>Bir alanı bozulmuş .nsim ya InvalidDataException ile reddedilir ya da açıldıktan sonra uygulamayı çökertmez.</summary>
public class CorruptFileTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DamagedField_IsRejectedOrHarmless(int seed)
    {
        var random = new Random(seed);
        var failures = new HashSet<string>();
        foreach (var source in new[] { ServiceExample.Build(), LabSeedFactory.Lab05(), LabSeedFactory.Lab07() })
        {
            foreach (var device in source.Devices.Where(d => d.IsRouter || d.IsSwitch)) ConfigRenderer.SaveStartup(device, source);
            string json = NsimJsonSerializer.Serialize(source);
            for (int n = 0; n < 150; n++)
            {
                var root = JsonNode.Parse(json)!;
                var fields = Fields(root).ToList();
                // Önce alan adı seçilir; yoksa yüzlerce arayüz alanı nadir alanları bastırır.
                var group = fields.GroupBy(f => f.Name).OrderBy(g => g.Key, StringComparer.Ordinal).ElementAt(random.Next(fields.Select(f => f.Name).Distinct().Count())).ToList();
                var (owner, name) = group[random.Next(group.Count)];
                JsonNode?[] values = [null, "", " ", "x", "999.1.1.1", "0.0.0.0", "255.255.255.255", -1, 0, 1, int.MaxValue, true, false, new JsonArray(), new JsonObject()];
                var value = values[random.Next(values.Length)];
                owner[name] = value;
                string change = $"{name} = {value?.ToJsonString() ?? "null"}";
                Project project;
                try { project = NsimJsonSerializer.Deserialize(root.ToJsonString()); }
                catch (InvalidDataException) { continue; }
                catch (Exception e) { failures.Add($"açılış  {change}: {Where(e)}"); continue; }
                try
                {
                    TopologyValidator.Validate(project);
                    AssessmentEngine.Run(project);
                    foreach (var device in project.Devices) ConfigRenderer.RunningConfig(device, project);
                    NsimJsonSerializer.Serialize(project);
                }
                catch (Exception e) { failures.Add($"kullanım  {change}: {Where(e)}"); }
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures.Order()));
    }

    private static string Where(Exception e) => $"{e.GetType().Name} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("NetSim."))?.Trim()}";

    private static IEnumerable<(JsonObject Owner, string Name)> Fields(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => Fields(p.Value).Prepend((o, p.Key))),
        JsonArray a => a.SelectMany(Fields),
        _ => [],
    };
}
