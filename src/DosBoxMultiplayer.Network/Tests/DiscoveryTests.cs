using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using DosBoxMultiplayer.Network;

internal static class DiscoveryTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static SessionInfo Sample()
    {
        return new SessionInfo { SessionId = Guid.NewGuid(), GameId = "test-game", GameVersion = "1.0", HostName = "Host", RoomName = "Room", Protocol = "Ipx", Port = 21300 };
    }
    private static bool Parse(byte[] bytes, IPAddress source, out SessionInfo session, out bool goodbye)
    {
        return DiscoveryProtocol.TryParse(bytes, bytes.Length, source, 45200, out session, out goodbye);
    }
    private static void ProtocolTests()
    {
        SessionInfo original = Sample(), parsed;
        bool goodbye;
        IPAddress source = IPAddress.Parse("192.168.3.4");
        byte[] packet = DiscoveryProtocol.Serialize(original, false);
        Check(Parse(packet, source, out parsed, out goodbye) && !goodbye && parsed.Address.Equals(source), "valid announcement");
        Check(Parse(DiscoveryProtocol.Serialize(original, true), source, out parsed, out goodbye) && goodbye, "valid goodbye");
        string xml = Encoding.UTF8.GetString(packet);
        string[] bad = {
            xml.Replace("version=\"1\"", "version=\"2\""),
            xml.Replace("type=\"announce\"", "type=\"discover\""),
            xml.Replace("<Port>21300</Port>", "<Port>45200</Port>"),
            xml.Replace("<Protocol>Ipx</Protocol>", "<Protocol>TCP</Protocol>"),
            xml.Replace("<HostName>Host</HostName>", "<HostName>Host</HostName><HostName>Other</HostName>"),
            xml.Replace("<RoomName>Room</RoomName>", "<RoomName>" + new string('x', 81) + "</RoomName>"),
            "<!DOCTYPE DosBoxLan [<!ENTITY x 'test'>]>" + xml.Replace("test-game", "&x;"),
            xml.Replace("<GameId>test-game</GameId>", "<GameId>BAD</GameId>")
        };
        foreach (string value in bad) Check(!Parse(Encoding.UTF8.GetBytes(value), source, out parsed, out goodbye), "reject invalid XML: " + value);
        Check(!Parse(new byte[] { 0xc0, 0x80 }, source, out parsed, out goodbye), "reject invalid UTF-8");
        Check(!Parse(new byte[1201], source, out parsed, out goodbye), "reject oversized");
        Check(!Parse(packet, IPAddress.Loopback, out parsed, out goodbye), "reject loopback source");
        string embedded = xml.Replace("</DosBoxLan>", "<Address>1.2.3.4</Address></DosBoxLan>");
        Check(Parse(Encoding.UTF8.GetBytes(embedded), source, out parsed, out goodbye) && parsed.Address.Equals(source), "ignore embedded address");
    }
    private static IPAddress Adapter()
    {
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            if (nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                foreach (UnicastIPAddressInformation item in nic.GetIPProperties().UnicastAddresses)
                    if (DiscoveryProtocol.UsableAddress(item.Address) && item.IPv4Mask != null) return item.Address;
        throw new Exception("No usable adapter for UDP integration test");
    }
    private static void WaitFor(Func<bool> condition, int milliseconds, string message)
    {
        int remaining = milliseconds;
        while (!condition() && remaining > 0) { Thread.Sleep(50); remaining -= 50; }
        Check(condition(), message);
    }
    private static void NetworkTests()
    {
        IPAddress address = Adapter();
        int port;
        using (Socket probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
        {
            probe.Bind(new IPEndPoint(IPAddress.Any, 0));
            port = ((IPEndPoint)probe.LocalEndPoint).Port;
        }
        if (port == 21300) throw new Exception("Unexpected test port");
        using (DiscoveryService service = new DiscoveryService(port, address.ToString()))
        using (Socket sender = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
        {
            sender.Bind(new IPEndPoint(address, 0));
            service.Start(); service.Start();
            using (DiscoveryService duplicate = new DiscoveryService(port, address.ToString()))
            {
                bool failed = false;
                try { duplicate.Start(); }
                catch (SocketException) { failed = true; }
                Check(failed, "bind failure must be exposed");
            }
            SessionInfo sample = Sample();
            byte[] announcement = DiscoveryProtocol.Serialize(sample, false);
            EndPoint target = new IPEndPoint(address, port);
            sender.SendTo(announcement, target);
            WaitFor(delegate { return service.GetSessions().Count == 1; }, 3000, "receive announcement");
            List<SessionInfo> snapshot = service.GetSessions();
            Check(snapshot[0].Address.Equals(address), "UDP source authority");
            snapshot[0].RoomName = "mutated";
            Check(service.GetSessions()[0].RoomName == "Room", "snapshot isolation");
            sender.SendTo(announcement, target);
            Thread.Sleep(100);
            Check(service.GetSessions().Count == 1, "duplicate announcement");
            sender.SendTo(DiscoveryProtocol.Serialize(sample, true), target);
            WaitFor(delegate { return service.GetSessions().Count == 0; }, 3000, "goodbye");
            sender.SendTo(announcement, target);
            WaitFor(delegate { return service.GetSessions().Count == 1; }, 3000, "reappearance");
            WaitFor(delegate { return service.GetSessions().Count == 0; }, 9500, "monotonic expiry");
            bool advertised = true;
            try { service.StartAdvertising(sample); }
            catch (InvalidOperationException ex)
            {
                SocketException socketError = ex.InnerException as SocketException;
                if (socketError == null || socketError.SocketErrorCode != SocketError.AccessDenied) throw;
                advertised = false;
                Console.WriteLine("Broadcast blocked by environment; synchronous send error exposed.");
            }
            if (advertised)
            {
                sender.SendTo(announcement, target);
                Thread.Sleep(200);
                Check(service.GetSessions().Count == 0, "ignore self announcement");
                service.StopAdvertising(); service.StopAdvertising();
            }
            service.Refresh();
            service.Stop(); service.Stop(); service.Start(); service.Stop();
        }
    }
    public static int Main(string[] args)
    {
        try
        {
            ProtocolTests();
            if (args.Length == 1 && args[0] == "--network") NetworkTests();
            else if (args.Length != 0) throw new ArgumentException("Only --network is supported.");
            else Console.WriteLine("Network integration tests skipped; pass --network to enable.");
            Console.WriteLine("Discovery tests passed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
