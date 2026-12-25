using NetSim.Core.Enums;

namespace NetSim.Core.Models;

// Eğitim modeli. Yük VA, akü kapasitesi VA-dakika olarak tutulur.
public sealed record RackState(bool Mains = true, bool Ups = true, bool Pdu = true,
    bool Fiber = true, bool Copper = true, int Battery = 30000)
{
    public bool Supplies(int load) => Pdu && Ups && load <= 3000 && (Mains || Battery > 0);
    public RackState Advance(int load, int minutes = 5) =>
        this with { Battery = (int)Math.Clamp(Battery + (long)minutes * (Mains ? 500 : Ups && Pdu ? -load : 0), 0, 30000) };

    public static int Units(Device d) => d.Type == DeviceType.Server ? 4 : 2;
    public static int Load(IEnumerable<Device> devices) => devices.Where(d => d.PowerOn).Sum(d => d.Type switch
    {
        DeviceType.Server => 400, DeviceType.Printer => 250, DeviceType.Laptop => 60,
        DeviceType.Pc => 150, DeviceType.AccessPoint => 20, _ => 100
    });

    public static List<List<Device>> Layout(Project project)
    {
        var racks = new List<List<Device>> { new() };
        static bool Endpoint(Device d) => d.Type is DeviceType.Pc or DeviceType.Laptop or DeviceType.AccessPoint or DeviceType.Printer;
        int used = 0;
        foreach (var d in project.Devices.OrderBy(d => Endpoint(d) ? 3 : d.Type == DeviceType.Server ? 2 : d.IsSwitch ? 1 : 0))
        {
            if (used + Units(d) > 34 || (Endpoint(d) && used > 0 && !Endpoint(racks[^1][0]))) { racks.Add([]); used = 0; }
            racks[^1].Add(d);
            used += Units(d);
        }
        for (int n = 0; n < racks.Count; n++)
        {
            var state = project.RackStates.GetValueOrDefault(n) ?? new RackState();
            bool on = state.Supplies(Load(racks[n]));
            foreach (var d in racks[n]) { d.RackNumber = n; d.SupplyAvailable = on; }
        }
        return racks;
    }
}
