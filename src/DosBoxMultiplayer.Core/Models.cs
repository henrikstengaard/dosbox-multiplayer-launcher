using System;
using System.Xml.Serialization;

namespace DosBoxMultiplayer.Core
{
    [XmlRoot("GameProfile")]
    public class GameProfile
    {
        public GameProfile()
        {
            Protocol = "Ipx";
            SinglePlayerCommands = new string[0];
            HostCommands = new string[0];
            ClientCommands = new string[0];
            SetupCommands = new string[0];
            DosBoxOptions = String.Empty;
        }

        [XmlAttribute("schemaVersion")]
        public string SchemaVersion { get { return "1"; } set { if (value != "1") throw new InvalidOperationException("Unsupported profile schema version."); } }
        public string RecordId { get; set; }
        public string Id { get; set; }
        public string Title { get; set; }
        public string GameVersion { get; set; }
        public string InstallDirectory { get; set; }
        public string Protocol { get; set; }
        [XmlArrayItem("Command")]
        public string[] SinglePlayerCommands { get; set; }
        [XmlArrayItem("Command")]
        public string[] HostCommands { get; set; }
        [XmlArrayItem("Command")]
        public string[] ClientCommands { get; set; }
        [XmlArrayItem("Command")]
        public string[] SetupCommands { get; set; }
        public string DosBoxOptions { get; set; }
        public bool AutoExit { get; set; }
    }

    [XmlRoot("LauncherSettings")]
    public class LauncherSettings
    {
        public LauncherSettings()
        {
            DiscoveryPort = 45200;
            IpxPort = 21300;
        }

        [XmlAttribute("schemaVersion")]
        public string SchemaVersion { get { return "1"; } set { if (value != "1") throw new InvalidOperationException("Unsupported settings schema version."); } }
        public string DosBoxPath { get; set; }
        public string BaseConfigPath { get; set; }
        public int DiscoveryPort { get; set; }
        public int IpxPort { get; set; }
        public string AdapterAddress { get; set; }
        public string LogDirectory { get; set; }
    }
}
