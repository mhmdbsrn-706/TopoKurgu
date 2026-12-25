namespace NetSim.Core.Enums;

public enum DeviceType { Router, SwitchL2, SwitchL3, Hub, Firewall, AccessPoint, Pc, Laptop, Server, Printer }
public enum CableType { CopperStraightThrough, CopperCrossOver, Fiber, SerialDCE, SerialDTE, Console, Wireless, DialUp }
public enum ProtocolType { Arp, Icmp, Dns, Dhcp, Tcp, Udp, Http, IcmpV6, Ndp, Tftp, Syslog, Aaa, Ntp, Smtp, Pop3, Ftp, Ppp, Print }
public enum LinkState { Down, Up, MediaMismatch, NativeVlanMismatch }
public enum RouteSource { Connected = 0, Static = 1, Eigrp = 90, Ospf = 110, Rip = 120 }
public enum SwitchPortMode { Routed, Access, Trunk }
public enum PortMedia { Copper, Fiber, Serial, Console, Rs232, Wireless, DialUp, Svi }
public enum Severity { Critical, High, Medium, Info }
public enum RuleOperator { LinkUp, IpEquals, InSubnet, HasRoute, ServiceEnabled, PingReachable, DnsResolves, VlanAssigned, TcpReachable, AclBlocks, TrunkNative, DhcpRelay, DhcpLease, Ipv6Equals, Ping6Reachable, OspfArea }
public enum DuplexMode { Auto, Full, Half }
