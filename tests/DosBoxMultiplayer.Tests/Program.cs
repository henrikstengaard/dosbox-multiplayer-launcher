using System;
using System.IO;
using System.Net;
using System.Text;
using DosBoxMultiplayer.Core;
using DosBoxMultiplayer.DosBox;
using DosBoxMultiplayer.Network;

namespace DosBoxMultiplayer.Tests
{
    internal static class Program
    {
        private static int failures;
        private static string root;
        private static void Main()
        {
            root = Path.Combine(Path.GetTempPath(), "DosBoxLauncherTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Run("profile persistence and XML validation", ProfilePersistence);
                Run("DOSBox configuration generation", Configuration);
                Run("discovery packets and source address", Packets);
            }
            finally { Directory.Delete(root, true); }
            Console.WriteLine(failures == 0 ? "All tests passed." : failures + " test(s) failed.");
            Environment.ExitCode = failures == 0 ? 0 : 1;
        }
        private static void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception ex) { failures++; Console.Error.WriteLine("FAIL " + name + ": " + ex); }
        }
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        private static void Reject(Action action, string message)
        {
            bool rejected = false;
            try { action(); } catch (ArgumentException) { rejected = true; } catch (InvalidDataException) { rejected = true; } catch (NotSupportedException) { rejected = true; }
            Check(rejected, message);
        }
        private static GameProfile Profile()
        {
            return new GameProfile { RecordId = Guid.NewGuid().ToString(), Id = "test-game", Title = "Test game",
                GameVersion = "1", InstallDirectory = root, Protocol = "Ipx",
                SinglePlayerCommands = new string[] { "GAME.EXE" }, HostCommands = new string[] { "HOST.EXE" },
                ClientCommands = new string[] { "JOIN.EXE" }, SetupCommands = new string[] { "SETUP.EXE" } };
        }
        private static void ProfilePersistence()
        {
            DataStore store = new DataStore(Path.Combine(root, "store"));
            GameProfile p = Profile();
            store.SaveProfile(p);
            Check(store.LoadProfiles().Count == 1 && store.LoadProfiles()[0].Id == p.Id, "Profile did not round-trip.");
            p.Title = "Changed";
            store.SaveProfile(p);
            Check(store.LoadProfiles()[0].Title == "Changed", "Profile update failed.");
            string path = Path.Combine(Path.Combine(store.Root, "profiles"), p.RecordId + ".xml");
            string good = File.ReadAllText(path);
            File.WriteAllText(path, "<!DOCTYPE GameProfile [<!ENTITY x SYSTEM 'file:///secret'>]><GameProfile schemaVersion='1'><Id>&x;</Id></GameProfile>");
            Reject(delegate { store.LoadProfiles(); }, "DTD was accepted.");
            File.WriteAllText(path, good);
            store.DeleteProfile(p);
            Check(store.LoadProfiles().Count == 0, "Profile deletion failed.");
            string template = Path.Combine(root, "template.xml");
            File.WriteAllText(template, "<GameProfile schemaVersion=\"1\"><Id>sample</Id><Title>Sample</Title><InstallDirectory></InstallDirectory><Protocol>Ipx</Protocol><SinglePlayerCommands><Command>GAME.EXE</Command></SinglePlayerCommands></GameProfile>");
            GameProfile imported = store.ReadTemplate(template);
            Check(String.IsNullOrEmpty(imported.InstallDirectory) && store.LoadProfiles().Count == 0, "Template should be reviewed before saving.");
            imported.InstallDirectory = root;
            store.SaveProfile(imported);
            Check(store.LoadProfiles().Count == 1, "Reviewed template was not saved.");
        }
        private static void Configuration()
        {
            string executable = Path.Combine(root, "dosbox.exe");
            File.WriteAllText(executable, "");
            string baseConfig = Path.Combine(root, "base.conf");
            File.WriteAllText(baseConfig, "[cpu]\r\ncycles=3000\r\n[ipx]\r\nipx=false\r\n[autoexec]\r\nBADCOMMAND\r\n");
            LauncherSettings settings = new LauncherSettings { DosBoxPath = executable, BaseConfigPath = baseConfig, DiscoveryPort = 45200, IpxPort = 21300 };
            GameProfile profile = Profile();
            DosBoxConfigBuilder builder = new DosBoxConfigBuilder(root);
            string config = File.ReadAllText(builder.Build(settings, profile, LaunchMode.Host, null, 21300));
            Check(config.Contains("cycles=3000") && config.Contains("ipx=true") && config.Contains("ipxnet startserver 21300"), "Host settings missing.");
            Check(config.Contains("HOST.EXE") && !config.Contains("BADCOMMAND") && !config.Contains("SETUP.EXE"), "Unexpected host commands.");
            config = File.ReadAllText(builder.Build(settings, profile, LaunchMode.Client, "192.168.1.3", 21300));
            Check(config.Contains("ipxnet connect 192.168.1.3 21300") && config.Contains("JOIN.EXE"), "Client settings missing.");
            config = File.ReadAllText(builder.Build(settings, profile, LaunchMode.SinglePlayer, null, 0));
            Check(config.Contains("ipx=false") && config.Contains("GAME.EXE") && !config.Contains("ipxnet "), "Single-player settings invalid.");
            Reject(delegate { builder.Build(settings, profile, LaunchMode.Client, "192.168.1.3\nBAD", 21300); }, "Injected host accepted.");
            Reject(delegate { builder.Build(settings, profile, LaunchMode.Host, null, 45200); }, "Conflicting port accepted.");
            profile.HostCommands = new string[0];
            Reject(delegate { builder.Build(settings, profile, LaunchMode.Host, null, 21300); }, "Missing host commands accepted.");
        }
        private static void Packets()
        {
            SessionInfo info = new SessionInfo { SessionId = Guid.NewGuid(), GameId = "test-game", GameVersion = "", RoomName = "",
                HostName = "HOST", Protocol = "Ipx", Port = 21300 };
            byte[] data = DiscoveryProtocol.Serialize(info, false);
            SessionInfo parsed;
            bool goodbye;
            IPAddress source = IPAddress.Parse("192.168.1.7");
            Check(DiscoveryProtocol.TryParse(data, data.Length, source, 45200, out parsed, out goodbye), "Valid announcement rejected.");
            Check(parsed.Address.Equals(source) && !goodbye && parsed.Port == 21300, "Invalid source endpoint.");
            string xml = Encoding.UTF8.GetString(data);
            byte[] withoutOptional = Encoding.UTF8.GetBytes(xml.Replace("<GameVersion />", "").Replace("<RoomName />", ""));
            Check(DiscoveryProtocol.TryParse(withoutOptional, withoutOptional.Length, source, 45200, out parsed, out goodbye), "Absent optional labels rejected.");
            byte[] embedded = Encoding.UTF8.GetBytes(xml.Replace("</DosBoxLan>", "<Address>1.2.3.4</Address></DosBoxLan>"));
            Check(DiscoveryProtocol.TryParse(embedded, embedded.Length, source, 45200, out parsed, out goodbye) && parsed.Address.Equals(source), "Embedded address was trusted.");
            byte[] badPort = Encoding.UTF8.GetBytes(xml.Replace("<Port>21300</Port>", "<Port>45200</Port>"));
            Check(!DiscoveryProtocol.TryParse(badPort, badPort.Length, source, 45200, out parsed, out goodbye), "Conflicting port accepted.");
            byte[] unknownVersion = Encoding.UTF8.GetBytes(xml.Replace("version=\"1\"", "version=\"2\""));
            Check(!DiscoveryProtocol.TryParse(unknownVersion, unknownVersion.Length, source, 45200, out parsed, out goodbye), "Unknown protocol version accepted.");
            data = DiscoveryProtocol.Serialize(info, true);
            Check(DiscoveryProtocol.TryParse(data, data.Length, source, 45200, out parsed, out goodbye) && goodbye, "Goodbye rejected.");
            data = Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY y 'z'>]><DosBoxLan version='1' type='goodbye'><SessionId>&y;</SessionId></DosBoxLan>");
            Check(!DiscoveryProtocol.TryParse(data, data.Length, source, 45200, out parsed, out goodbye), "DTD accepted.");
            data = new byte[] { 0xff };
            Check(!DiscoveryProtocol.TryParse(data, data.Length, source, 45200, out parsed, out goodbye), "Invalid UTF-8 accepted.");
            data = new byte[1201];
            Check(!DiscoveryProtocol.TryParse(data, data.Length, source, 45200, out parsed, out goodbye), "Oversized datagram accepted.");
        }
    }
}
