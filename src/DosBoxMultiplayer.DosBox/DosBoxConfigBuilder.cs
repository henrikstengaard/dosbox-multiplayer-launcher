using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using DosBoxMultiplayer.Core;

namespace DosBoxMultiplayer.DosBox
{
    internal sealed class DosBoxConfigBuilder
    {
        private readonly string _runDirectory;
        private readonly GameLibrary _games;

        public DosBoxConfigBuilder(string runDirectory, GameLibrary games)
        {
            if (games == null) throw new ArgumentNullException("games");
            _runDirectory = runDirectory;
            _games = games;
        }

        public string Build(LauncherSettings settings, GameProfile profile, LaunchMode mode, string address, int port, string executable)
        {
            Validate(settings, profile, mode, address, port, executable);
            string installDirectory = _games.ResolveDirectory(profile.InstallDirectory);
            if (!Directory.Exists(installDirectory))
                throw new DirectoryNotFoundException("The game installation directory does not exist: " + installDirectory);
            EnsureAscii(installDirectory, "Game installation path");
            if (installDirectory.IndexOf('"') >= 0)
                throw new ArgumentException("The game installation path cannot contain a quote.");
            foreach (char c in installDirectory)
                if (Char.IsControl(c))
                    throw new ArgumentException("The game installation path cannot contain control characters.");

            List<string> lines = ReadBaseConfig(settings.BaseConfigPath);
            List<ConfigSection> sections = ParseSections(lines);
            ApplyProfileOptions(sections, profile.DosBoxOptions);
            ConfigSection ipx = GetOrCreate(sections, "ipx");
            ipx.SetValue("ipx", mode == LaunchMode.Host || mode == LaunchMode.Client ? "true" : "false");

            RemoveSections(sections, "autoexec");
            ConfigSection autoexec = new ConfigSection("autoexec");
            if (mode == LaunchMode.Host)
                autoexec.Lines.Add("ipxnet startserver " + port.ToString(CultureInfo.InvariantCulture));
            else if (mode == LaunchMode.Client)
                autoexec.Lines.Add("ipxnet connect " + ResolveIpv4(address) + " " +
                    port.ToString(CultureInfo.InvariantCulture));
            autoexec.Lines.Add("mount c \"" + installDirectory + "\"");
            autoexec.Lines.Add("c:");

            if (mode == LaunchMode.SinglePlayer)
                AddCommands(autoexec.Lines, profile.SinglePlayerCommands);
            else if (mode == LaunchMode.Setup)
                AddCommands(autoexec.Lines, profile.SetupCommands);
            else if (mode == LaunchMode.Host)
                AddCommands(autoexec.Lines, profile.HostCommands);
            else
                AddCommands(autoexec.Lines, profile.ClientCommands);

            if (profile.AutoExit)
                autoexec.Lines.Add("exit");
            sections.Add(autoexec);

            string content = Serialize(sections);
            string configPath = Path.Combine(_runDirectory, "dosbox.conf");
            using (StreamWriter writer = new StreamWriter(configPath, false, Encoding.ASCII))
            {
                writer.NewLine = "\r\n";
                writer.Write(content);
            }
            return configPath;
        }

        internal static string ResolveDosBoxPath(LauncherSettings settings, string launcherDirectory)
        {
            string portableDirectory = Path.Combine(launcherDirectory, "dosbox");
            return Directory.Exists(portableDirectory) ? Path.Combine(portableDirectory, "dosbox.exe") : settings.DosBoxPath;
        }

        private static void Validate(LauncherSettings settings, GameProfile profile, LaunchMode mode,
            string address, int port, string executable)
        {
            if (settings == null)
                throw new ArgumentNullException("settings");
            if (profile == null)
                throw new ArgumentNullException("profile");
            if (!Enum.IsDefined(typeof(LaunchMode), mode))
                throw new ArgumentOutOfRangeException("mode");

            Validation.ValidateSettings(settings);
            Validation.ValidateProfile(profile);

            if (String.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
                throw new FileNotFoundException("The DOSBox executable was not found: " + executable, executable);
            EnsureAscii(executable, "DOSBox executable path");
            if (settings.BaseConfigPath != null && settings.BaseConfigPath.Trim().Length != 0 &&
                !File.Exists(settings.BaseConfigPath))
                throw new FileNotFoundException("The configured base DOSBox configuration was not found.",
                    settings.BaseConfigPath);

            if (settings.DiscoveryPort < 1 || settings.DiscoveryPort > 65535)
                throw new ArgumentOutOfRangeException("settings.DiscoveryPort", "Discovery port must be between 1 and 65535.");
            if (settings.IpxPort < 1024 || settings.IpxPort > 65535)
                throw new ArgumentOutOfRangeException("settings.IpxPort", "IPX port must be between 1024 and 65535.");

            if (profile.Protocol == null ||
                !String.Equals(Convert.ToString(profile.Protocol, CultureInfo.InvariantCulture), "IPX",
                    StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Only IPX game profiles are supported by this DOSBox integration.");

            ValidateCommands(profile.SetupCommands, "SetupCommands");
            ValidateCommands(profile.SinglePlayerCommands, "SinglePlayerCommands");
            ValidateCommands(profile.HostCommands, "HostCommands");
            ValidateCommands(profile.ClientCommands, "ClientCommands");
            if (mode == LaunchMode.SinglePlayer && IsEmpty(profile.SinglePlayerCommands))
                throw new NotSupportedException("This profile does not define single-player launch commands.");
            if (mode == LaunchMode.Setup && IsEmpty(profile.SetupCommands))
                throw new NotSupportedException("This profile does not define setup commands.");
            if (mode == LaunchMode.Host && IsEmpty(profile.HostCommands))
                throw new NotSupportedException("This profile does not define host launch commands.");
            if (mode == LaunchMode.Client && IsEmpty(profile.ClientCommands))
                throw new NotSupportedException("This profile does not define client launch commands.");

            if (mode == LaunchMode.Host || mode == LaunchMode.Client)
            {
                if (port < 1024 || port > 65535)
                    throw new ArgumentOutOfRangeException("port", "IPX port must be between 1024 and 65535.");
                if (port == settings.DiscoveryPort)
                    throw new ArgumentException("The IPX port must differ from the discovery port.", "port");
            }
            if (mode == LaunchMode.Client)
                ResolveIpv4(address);
        }

        private static void ValidateCommands(string[] commands, string name)
        {
            if (commands == null)
                return;
            int i;
            for (i = 0; i < commands.Length; i++)
            {
                if (commands[i] == null || commands[i].Length == 0)
                    throw new ArgumentException(name + " cannot contain empty commands.", name);
                EnsureAscii(commands[i], name);
                int j;
                for (j = 0; j < commands[i].Length; j++)
                {
                    if (Char.IsControl(commands[i][j]))
                        throw new ArgumentException(name + " cannot contain control characters or line breaks.", name);
                }
            }
        }

        private static bool IsEmpty(string[] commands)
        {
            return commands == null || commands.Length == 0;
        }

        private static string ResolveIpv4(string address)
        {
            IPAddress parsed;
            if (String.IsNullOrWhiteSpace(address))
                throw new ArgumentException("A host IPv4 address or hostname is required.", "address");

            if (IPAddress.TryParse(address.Trim(), out parsed))
            {
                if (parsed.AddressFamily != AddressFamily.InterNetwork || !IsUsableIpv4(parsed))
                    throw new ArgumentException("The host must be a usable unicast IPv4 address.", "address");
                return parsed.ToString();
            }

            EnsureSafeHostname(address);
            IPAddress[] candidates;
            try
            {
                candidates = Dns.GetHostAddresses(address.Trim());
            }
            catch (Exception ex)
            {
                throw new ArgumentException("The host name could not be resolved to IPv4: " + address, "address", ex);
            }
            int i;
            for (i = 0; i < candidates.Length; i++)
            {
                if (candidates[i].AddressFamily == AddressFamily.InterNetwork && IsUsableIpv4(candidates[i]))
                    return candidates[i].ToString();
            }
            throw new ArgumentException("The host name did not resolve to a usable IPv4 address: " + address, "address");
        }

        private static void EnsureSafeHostname(string value)
        {
            int i;
            for (i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                if (!(Char.IsLetterOrDigit(ch) || ch == '.' || ch == '-'))
                    throw new ArgumentException("Host name contains unsupported characters.", "address");
            }
        }

        private static bool IsUsableIpv4(IPAddress address)
        {
            byte[] bytes = address.GetAddressBytes();
            return bytes.Length == 4 && bytes[0] != 0 && bytes[0] != 127 && bytes[0] < 224 &&
                !(bytes[0] == 255 && bytes[1] == 255 && bytes[2] == 255 && bytes[3] == 255);
        }

        private static List<string> ReadBaseConfig(string path)
        {
            List<string> result = new List<string>();
            if (String.IsNullOrWhiteSpace(path))
                return result;

            using (StreamReader reader = new StreamReader(path, Encoding.Default, true))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    EnsureAscii(line, "Base configuration");
                    int i;
                    for (i = 0; i < line.Length; i++)
                    {
                        if (Char.IsControl(line[i]) && line[i] != '\t')
                            throw new InvalidDataException("Base configuration contains unsupported control characters.");
                    }
                    result.Add(line);
                }
            }
            return result;
        }

        private static void ApplyProfileOptions(List<ConfigSection> sections, string options)
        {
            if (String.IsNullOrEmpty(options)) return;
            string[] lines = options.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            ConfigSection current = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal) ||
                    trimmed.StartsWith(";", StringComparison.Ordinal))
                {
                    if (current != null) current.Lines.Add(lines[i]);
                    continue;
                }

                if (trimmed[0] == '[')
                {
                    string name = trimmed.Substring(1, trimmed.Length - 2).Trim();
                    current = FindSection(sections, name);
                    if (current == null)
                    {
                        current = new ConfigSection(name);
                        sections.Add(current);
                    }
                }
                else
                {
                    current.AddBaseLine(lines[i]);
                }
            }
        }

        private static List<ConfigSection> ParseSections(List<string> lines)
        {
            List<ConfigSection> sections = new List<ConfigSection>();
            ConfigSection current = null;
            int i;
            for (i = 0; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length > 1 && trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                {
                    string name = trimmed.Substring(1, trimmed.Length - 2).Trim();
                    if (name.Length == 0)
                        throw new InvalidDataException("Base configuration contains an empty section name.");
                    current = FindSection(sections, name);
                    if (current == null)
                    {
                        current = new ConfigSection(name);
                        sections.Add(current);
                    }
                }
                else if (current == null)
                {
                    if (trimmed.Length != 0 && !trimmed.StartsWith("#", StringComparison.Ordinal) &&
                        !trimmed.StartsWith(";", StringComparison.Ordinal))
                        throw new InvalidDataException("Base configuration contains content outside an INI section.");
                    if (sections.Count == 0)
                    {
                        ConfigSection header = new ConfigSection(String.Empty);
                        header.Lines.Add(lines[i]);
                        sections.Add(header);
                    }
                    else
                        sections[0].Lines.Add(lines[i]);
                }
                else
                {
                    current.AddBaseLine(lines[i]);
                }
            }
            RemoveSections(sections, "autoexec");
            return sections;
        }

        private static ConfigSection FindSection(List<ConfigSection> sections, string name)
        {
            int i;
            for (i = 0; i < sections.Count; i++)
            {
                if (String.Equals(sections[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return sections[i];
            }
            return null;
        }

        private static ConfigSection GetOrCreate(List<ConfigSection> sections, string name)
        {
            ConfigSection result = FindSection(sections, name);
            if (result == null)
            {
                result = new ConfigSection(name);
                sections.Add(result);
            }
            return result;
        }

        private static void RemoveSections(List<ConfigSection> sections, string name)
        {
            int i = sections.Count - 1;
            while (i >= 0)
            {
                if (String.Equals(sections[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    sections.RemoveAt(i);
                i--;
            }
        }

        private static void AddCommands(List<string> target, string[] commands)
        {
            if (commands == null)
                return;
            int i;
            for (i = 0; i < commands.Length; i++)
                target.Add(commands[i].Trim());
        }

        private static string Serialize(List<ConfigSection> sections)
        {
            StringBuilder output = new StringBuilder();
            int i;
            for (i = 0; i < sections.Count; i++)
            {
                ConfigSection section = sections[i];
                if (section.Name.Length != 0)
                {
                    if (output.Length != 0)
                        output.Append("\r\n");
                    output.Append('[').Append(section.Name).Append("]\r\n");
                }
                int j;
                for (j = 0; j < section.Lines.Count; j++)
                    output.Append(section.Lines[j]).Append("\r\n");
            }
            return output.ToString();
        }

        private static void EnsureAscii(string value, string description)
        {
            if (value == null)
                throw new ArgumentNullException(description);
            int i;
            for (i = 0; i < value.Length; i++)
            {
                if (value[i] > 127)
                    throw new ArgumentException(description + " must contain ASCII characters for classic DOSBox configuration.", description);
            }
        }

        private sealed class ConfigSection
        {
            public readonly string Name;
            public readonly List<string> Lines = new List<string>();

            public ConfigSection(string name)
            {
                Name = name;
            }

            public void AddBaseLine(string line)
            {
                string trimmed = line.Trim();
                int equals = trimmed.IndexOf('=');
                if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal) ||
                    trimmed.StartsWith(";", StringComparison.Ordinal) || equals <= 0)
                {
                    Lines.Add(line);
                    return;
                }

                string key = trimmed.Substring(0, equals).Trim();
                int i;
                for (i = Lines.Count - 1; i >= 0; i--)
                {
                    string previous = Lines[i].Trim();
                    int previousEquals = previous.IndexOf('=');
                    if (previousEquals > 0 &&
                        String.Equals(previous.Substring(0, previousEquals).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    {
                        Lines.RemoveAt(i);
                    }
                }
                Lines.Add(line);
            }

            public void SetValue(string key, string value)
            {
                int i;
                for (i = Lines.Count - 1; i >= 0; i--)
                {
                    string trimmed = Lines[i].Trim();
                    int equals = trimmed.IndexOf('=');
                    if (equals > 0 &&
                        String.Equals(trimmed.Substring(0, equals).Trim(), key, StringComparison.OrdinalIgnoreCase))
                        Lines.RemoveAt(i);
                }
                Lines.Add(key + "=" + value);
            }
        }
    }
}
