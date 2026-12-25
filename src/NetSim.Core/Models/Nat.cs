namespace NetSim.Core.Models;

public enum NatSide { None, Inside, Outside }

public sealed record PortForward(string Outside, int PublicPort, string InsideIp, int LocalPort);
