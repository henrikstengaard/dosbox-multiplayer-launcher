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
                Run("shipped game profile templates", GameTemplates);
                Run("settings location and migration", SettingsPersistence);
                Run("game scanning and executable discovery", GameScanning);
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
                GameVersion = "1", InstallDirectory = "Test Game", Protocol = "Ipx",
                SinglePlayerCommands = new string[] { "GAME.EXE" }, HostCommands = new string[] { "HOST.EXE" },
                ClientCommands = new string[] { "JOIN.EXE" }, SetupCommands = new string[] { "SETUP.EXE" },
                DosBoxOptions = "[cpu]\ncycles=max\n[sblaster]\nsbtype=sb16" };
        }
        private static void ProfilePersistence()
        {
            DataStore store = new DataStore(Path.Combine(root, "store"), root);
            GameProfile p = Profile();
            store.SaveProfile(p);
            Check(store.LoadProfiles().Count == 1 && store.LoadProfiles()[0].Id == p.Id &&
                store.LoadProfiles()[0].DosBoxOptions == p.DosBoxOptions, "Profile did not round-trip.");
            p.Title = "Changed";
            store.SaveProfile(p);
            Check(store.LoadProfiles()[0].Title == "Changed", "Profile update failed.");
            string path = Path.Combine(root, "profiles", p.RecordId + ".xml");
            string good = File.ReadAllText(path);
            Check(good.Contains("<InstallDirectory>Test Game</InstallDirectory>") &&
                !Directory.Exists(Path.Combine(store.Root, "profiles")), "Profile was not stored portably.");
            File.WriteAllText(path, "<!DOCTYPE GameProfile [<!ENTITY x SYSTEM 'file:///secret'>]><GameProfile schemaVersion='1'><Id>&x;</Id></GameProfile>");
            Reject(delegate { store.LoadProfiles(); }, "DTD was accepted.");
            File.WriteAllText(path, good);
            store.DeleteProfile(p);
            Check(store.LoadProfiles().Count == 0, "Profile deletion failed.");
            string template = Path.Combine(root, "template.xml");
            File.WriteAllText(template, "<GameProfile schemaVersion=\"1\"><Id>sample</Id><Title>Sample</Title><InstallDirectory></InstallDirectory><Protocol>Ipx</Protocol><SinglePlayerCommands><Command>GAME.EXE</Command></SinglePlayerCommands></GameProfile>");
            GameProfile imported = store.ReadTemplate(template);
            Check(String.IsNullOrEmpty(imported.InstallDirectory) && String.IsNullOrEmpty(imported.DosBoxOptions) &&
                store.LoadProfiles().Count == 0, "Template defaults or review-before-saving behavior changed.");
            imported.InstallDirectory = "Test Game";
            store.SaveProfile(imported);
            Check(store.LoadProfiles().Count == 1, "Reviewed template was not saved.");
            foreach (string invalid in new string[] { root, @"C:\GAMES\DOOM", @"C:DOOM", "../DOOM", @"sub\DOOM", "..", "Game." })
            {
                p.InstallDirectory = invalid;
                Reject(delegate { store.SaveProfile(p); }, "Invalid game folder accepted: " + invalid);
            }
            p.InstallDirectory = "Test Game";
            p.DosBoxOptions = "[autoexec]\nexit";
            Reject(delegate { store.SaveProfile(p); }, "Profile options must not override launcher autoexec commands.");
            p.DosBoxOptions = "[ipx]\nipx=false";
            Reject(delegate { store.SaveProfile(p); }, "Profile options must not override launcher IPX settings.");
            p.DosBoxOptions = "cycles=max";
            Reject(delegate { store.SaveProfile(p); }, "Profile options must be grouped into INI sections.");
        }

        private static void GameScanning()
        {
            string launcher = Path.Combine(root, "launcher");
            DataStore store = new DataStore(Path.Combine(root, "settings"), launcher);
            string library = Path.Combine(launcher, "games");
            string doom = Path.Combine(library, "DOOM2");
            Directory.CreateDirectory(Path.Combine(doom, "UTILS"));
            Directory.CreateDirectory(Path.Combine(library, "Empty"));
            string other = Path.Combine(library, "Other Game");
            Directory.CreateDirectory(other);
            Directory.CreateDirectory(Path.Combine(library, "Test Game"));
            File.WriteAllText(Path.Combine(library, "not-a-game.exe"), "");
            File.WriteAllText(Path.Combine(doom, "DOOM2.ExE"), "");
            File.WriteAllText(Path.Combine(doom, "INSTALL.BAT"), "");
            File.WriteAllText(Path.Combine(doom, "HOST.Bat"), "");
            File.WriteAllText(Path.Combine(doom, "README.TXT"), "");
            File.WriteAllText(Path.Combine(doom, "UTILS", "SETUP.Com"), "");
            File.WriteAllText(Path.Combine(doom, "UTILS", "JOIN.EXE"), "");
            File.WriteAllText(Path.Combine(other, "DOS4GW.EXE"), "");
            File.WriteAllText(Path.Combine(other, "INSTALL.EXE"), "");
            File.WriteAllText(Path.Combine(other, "UNINSTALL.EXE"), "");
            File.WriteAllText(Path.Combine(other, "PLAY.BAT"), "");
            File.WriteAllText(Path.Combine(other, "SETUP.EXE"), "");
            File.WriteAllText(Path.Combine(other, "SETSOUND.COM"), "");
            GameProfile existing = Profile();
            existing.InstallDirectory = "test game";
            store.SaveProfile(existing);

            Check(store.ScanGames() == 3 && store.ScanGames() == 0, "Scan must add only unprofiled game folders.");
            var profiles = store.LoadProfiles();
            GameProfile added = profiles.Find(delegate(GameProfile p) { return p.Id == "doom2"; });
            Check(added != null && added.InstallDirectory == "DOOM2" && added.SinglePlayerCommands[0] == "DOOM2.ExE",
                "Scan did not pick the executable matching the folder.");
            Check(added.GameVersion == "1.0" &&
                profiles.Find(delegate(GameProfile p) { return p.Id == "empty"; }).GameVersion == "1.0",
                "Scanned profiles must default to version 1.0.");
            Check(String.Join("|", added.SetupCommands) == @"cd \UTILS|SETUP.Com" &&
                added.HostCommands[0] == "HOST.Bat" && String.Join("|", added.ClientCommands) == @"cd \UTILS|JOIN.EXE",
                "Scan did not select the setup and multiplayer utilities.");
            Check(profiles.Find(delegate(GameProfile p) { return p.Id == "empty"; }).SinglePlayerCommands.Length == 0,
                "An empty game folder should have a profile with no guessed commands.");
            GameProfile unchanged = profiles.Find(delegate(GameProfile p) { return p.RecordId == existing.RecordId; });
            Check(unchanged.Title == existing.Title && unchanged.GameVersion == existing.GameVersion,
                "Scan modified an existing profile.");
            GameProfile guessed = profiles.Find(delegate(GameProfile p) { return p.Id == "other-game"; });
            Check(guessed.SinglePlayerCommands[0] == "PLAY.BAT" && guessed.SetupCommands[0] == "SETUP.EXE" &&
                guessed.HostCommands.Length == 0 && guessed.ClientCommands.Length == 0,
                "Scan should favor game launchers and setup over runtime utilities without inventing multiplayer commands.");
            Check(String.Join("|", store.Games.GetExecutables("DOOM2").ToArray()) ==
                @"DOOM2.ExE|HOST.Bat|INSTALL.BAT|UTILS\JOIN.EXE|UTILS\SETUP.Com", "Executable choices are incomplete or include other files.");
            string oldDirectory = Environment.CurrentDirectory;
            string relocated = Path.Combine(root, "moved launcher");
            Directory.Move(launcher, relocated);
            try
            {
                Environment.CurrentDirectory = Path.GetTempPath();
                DataStore moved = new DataStore(store.Root, relocated);
                Check(moved.LoadProfiles().Count == 4 && moved.ScanGames() == 0 &&
                    moved.Games.GetExecutables("DOOM2").Count == 5,
                    "Moving the launcher or changing the working directory broke profiles or executable discovery.");
            }
            finally { Environment.CurrentDirectory = oldDirectory; }
            Check(String.Join("|", GameLibrary.ExecutableCommands(@"TOOLS\SET SOUND.COM")) ==
                "cd \\TOOLS|\"SET SOUND.COM\"", "Nested executable commands do not quote spaces correctly.");
        }

        private static void GameTemplates()
        {
            string directory = Path.Combine(Environment.CurrentDirectory, "templates");
            string[] files = new string[] {
                "blood.xml", "carmageddon.xml", "command-and-conquer.xml", "death-rally.xml", "descent.xml", "descent-2.xml", "doom.xml",
                "doom2.xml", "duke3d.xml", "heretic.xml", "hexen.xml", "red-alert.xml",
                "rise-of-the-triad.xml", "shadow-warrior.xml", "warcraft2.xml"
            };
            string[] ids = new string[] {
                "blood", "carmageddon", "command-and-conquer", "death-rally", "descent", "descent-2", "doom", "doom2",
                "duke-nukem-3d", "heretic", "hexen", "red-alert", "rise-of-the-triad",
                "shadow-warrior", "warcraft2"
            };
            string[] years = new string[] {
                "1997", "1997", "1995", "1996", "1995", "1996", "1993", "1994", "1996", "1994", "1995",
                "1996", "1994", "1997", "1995"
            };
            DataStore store = new DataStore(Path.Combine(root, "template-store"), root);
            for (int i = 0; i < files.Length; i++)
            {
                string path = Path.Combine(directory, files[i]);
                Check(File.Exists(path), "Missing game template: " + files[i]);
                GameProfile profile = store.ReadTemplate(path);
                Check(profile.Id == ids[i] && profile.Title.Contains(years[i]) &&
                    !String.IsNullOrEmpty(profile.GameVersion) && profile.Protocol == "Ipx" &&
                    profile.SinglePlayerCommands.Length > 0 && profile.HostCommands.Length > 0 &&
                    profile.ClientCommands.Length > 0 && String.IsNullOrEmpty(profile.InstallDirectory),
                    "Invalid or incomplete game template: " + files[i]);
            }
        }

        private static void SettingsPersistence()
        {
            string data = Path.Combine(root, "legacy-data");
            string launcher = Path.Combine(root, "settings-launcher");
            DataStore legacy = new DataStore(data, data);
            legacy.SaveSettings(new LauncherSettings { IpxPort = 23456 });
            DataStore store = new DataStore(data, launcher);
            Check(store.LoadSettings().IpxPort == 23456 && File.Exists(Path.Combine(launcher, "settings.xml")),
                "Legacy settings were not migrated beside the launcher.");
            store.SaveSettings(new LauncherSettings { IpxPort = 23457 });
            Check(store.LoadSettings().IpxPort == 23457 && legacy.LoadSettings().IpxPort == 23456,
                "Settings must be saved and loaded beside the launcher, not in the data directory.");
        }

        private static void Configuration()
        {
            string executable = Path.Combine(root, "dosbox.exe");
            File.WriteAllText(executable, "");
            string baseConfig = Path.Combine(root, "base.conf");
            File.WriteAllText(baseConfig, "[cpu]\r\ncycles=3000\r\n[ipx]\r\nipx=false\r\n[autoexec]\r\nBADCOMMAND\r\n");
            LauncherSettings settings = new LauncherSettings { DosBoxPath = executable, BaseConfigPath = baseConfig, DiscoveryPort = 45200, IpxPort = 21300 };
            GameProfile profile = Profile();
            string launcher = Path.Combine(root, "relocated launcher");
            string game = Path.Combine(launcher, "games", profile.InstallDirectory);
            Directory.CreateDirectory(game);
            GameLibrary library = new DataStore(Path.Combine(root, "store"), launcher).Games;
            DosBoxConfigBuilder builder = new DosBoxConfigBuilder(root, library);
            Check(DosBoxConfigBuilder.ResolveDosBoxPath(settings, launcher) == executable, "Configured path was not selected.");
            settings.DosBoxPath = "";
            bool missingConfigured = false;
            try { builder.Build(settings, profile, LaunchMode.Host, null, 21300, DosBoxConfigBuilder.ResolveDosBoxPath(settings, launcher)); }
            catch (FileNotFoundException) { missingConfigured = true; }
            Check(missingConfigured, "A missing configured executable was not reported.");
            settings.DosBoxPath = executable;
            string portable = Path.Combine(launcher, "dosbox");
            Directory.CreateDirectory(portable);
            string portableExecutable = Path.Combine(portable, "dosbox.exe");
            Check(DosBoxConfigBuilder.ResolveDosBoxPath(settings, launcher) == portableExecutable,
                "Portable path must take precedence even when its executable is missing.");
            bool missing = false;
            try { builder.Build(settings, profile, LaunchMode.Host, null, 21300, portableExecutable); }
            catch (FileNotFoundException) { missing = true; }
            Check(missing, "Missing portable executable was not reported.");
            File.WriteAllText(portableExecutable, "");
            settings.DosBoxPath = "";
            string config = File.ReadAllText(builder.Build(settings, profile, LaunchMode.Host, null, 21300, portableExecutable));
            Check(config.Contains("mount c \"" + game + "\""), "The game was not mounted from the launcher-relative games directory.");
            Check(config.Contains("cycles=max") && !config.Contains("cycles=3000") && config.Contains("sbtype=sb16") &&
                config.Contains("ipx=true") && config.Contains("ipxnet startserver 21300"), "Host settings missing.");
            Check(config.Contains("HOST.EXE") && !config.Contains("BADCOMMAND") && !config.Contains("SETUP.EXE"), "Unexpected host commands.");
            config = File.ReadAllText(builder.Build(settings, profile, LaunchMode.Client, "192.168.1.3", 21300, portableExecutable));
            Check(config.Contains("ipxnet connect 192.168.1.3 21300") && config.Contains("JOIN.EXE"), "Client settings missing.");
            config = File.ReadAllText(builder.Build(settings, profile, LaunchMode.SinglePlayer, null, 0, portableExecutable));
            Check(config.Contains("ipx=false") && config.Contains("GAME.EXE") && !config.Contains("ipxnet "), "Single-player settings invalid.");
            config = File.ReadAllText(builder.Build(settings, profile, LaunchMode.Setup, null, 0, portableExecutable));
            Check(config.Contains("SETUP.EXE") && !config.Contains("GAME.EXE"), "Setup command selection invalid.");
            Reject(delegate { builder.Build(settings, profile, LaunchMode.Client, "192.168.1.3\nBAD", 21300, portableExecutable); }, "Injected host accepted.");
            Reject(delegate { builder.Build(settings, profile, LaunchMode.Host, null, 45200, portableExecutable); }, "Conflicting port accepted.");
            profile.HostCommands = new string[0];
            Reject(delegate { builder.Build(settings, profile, LaunchMode.Host, null, 21300, portableExecutable); }, "Missing host commands accepted.");
        }
        private static void Packets()
        {
            Check(DiscoveryService.IsValidLabel("Player One", true) &&
                !DiscoveryService.IsValidLabel("", true) &&
                !DiscoveryService.IsValidLabel("Player\u200bOne", true),
                "Host name validation must match the discovery protocol.");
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
