using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace DosBoxMultiplayer.Core
{
    public static class Validation
    {
        public static void ValidateSettings(LauncherSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            ValidatePath(settings.DosBoxPath, "DOSBox path", false);
            ValidatePath(settings.BaseConfigPath, "Base configuration path", false);
            ValidatePath(settings.LogDirectory, "Log directory", false);
            ValidatePort(settings.DiscoveryPort, "Discovery port");
            ValidatePort(settings.IpxPort, "IPX port");
            if (settings.DiscoveryPort == settings.IpxPort)
                throw new ArgumentException("Discovery and IPX ports must be different.");
            if (!String.IsNullOrEmpty(settings.AdapterAddress))
            {
                IPAddress address;
                if (!IPAddress.TryParse(settings.AdapterAddress, out address) ||
                    address.AddressFamily != AddressFamily.InterNetwork ||
                    !IsUnicast(address) || settings.AdapterAddress != address.ToString())
                    throw new ArgumentException("Adapter address must be a literal unicast IPv4 address.");
            }
        }

        public static void ValidateProfile(GameProfile profile)
        {
            ValidateProfile(profile, true);
        }

        internal static void ValidateTemplate(GameProfile profile)
        {
            ValidateProfile(profile, false);
        }

        private static void ValidateProfile(GameProfile profile, bool requireInstallDirectory)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            if (!String.IsNullOrEmpty(profile.RecordId)) ParseRecordId(profile.RecordId);
            if (String.IsNullOrEmpty(profile.Id) || profile.Id.Length > 64)
                throw new ArgumentException("Profile ID must contain 1 to 64 lowercase ASCII letters, digits or hyphens.");
            foreach (char c in profile.Id)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'))
                    throw new ArgumentException("Profile ID must contain only lowercase ASCII letters, digits or hyphens.");
            ValidateText(profile.Title, "Title", 80, true);
            ValidateText(profile.GameVersion, "Game version", 80, false);
            if (requireInstallDirectory || !String.IsNullOrEmpty(profile.InstallDirectory))
                ValidateGameFolder(profile.InstallDirectory);
            if (profile.Protocol != "Ipx")
                throw new ArgumentException("Only the Ipx protocol is supported.");
            ValidateCommands(profile.SinglePlayerCommands, "Single-player commands");
            ValidateCommands(profile.HostCommands, "Host commands");
            ValidateCommands(profile.ClientCommands, "Client commands");
            ValidateCommands(profile.SetupCommands, "Setup commands");
            ValidateDosBoxOptions(profile.DosBoxOptions);
        }

        private static void ValidateDosBoxOptions(string options)
        {
            if (String.IsNullOrEmpty(options)) return;
            if (options.Length > 16384)
                throw new ArgumentException("DOSBox options cannot exceed 16384 characters.");

            string[] lines = options.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            string section = null;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length > 1024)
                    throw new ArgumentException("A DOSBox option line cannot exceed 1024 characters.");
                foreach (char c in lines[i])
                    if ((c < 32 && c != '\t') || c > 126)
                        throw new ArgumentException("DOSBox options must contain printable ASCII text.");

                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) ||
                    line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                if (line[0] == '[')
                {
                    if (line.Length < 3 || line[line.Length - 1] != ']' ||
                        line.IndexOf('[', 1) >= 0 || line.IndexOf(']') != line.Length - 1)
                        throw new ArgumentException("DOSBox option sections must use [section] syntax.");
                    section = line.Substring(1, line.Length - 2).Trim();
                    if (section.Length == 0)
                        throw new ArgumentException("DOSBox option section names cannot be empty.");
                    if (String.Equals(section, "autoexec", StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(section, "ipx", StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("DOSBox options cannot define [autoexec] or [ipx], which are managed by the launcher.");
                }
                else
                {
                    int equals = line.IndexOf('=');
                    if (section == null || equals <= 0 || line.Substring(0, equals).Trim().Length == 0)
                        throw new ArgumentException("DOSBox options must be key=value entries inside a [section].");
                }
            }
        }

        internal static void ValidateGameFolder(string folder)
        {
            ValidateText(folder, "Game folder name", 255, true);
            if (folder.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0 || folder.EndsWith(".", StringComparison.Ordinal) ||
                folder.EndsWith(" ", StringComparison.Ordinal))
                throw new ArgumentException("Enter one folder name directly inside games, not a path.");
        }

        public static Guid ParseRecordId(string recordId)
        {
            Guid id;
            if (!Guid.TryParse(recordId, out id) || id == Guid.Empty)
                throw new ArgumentException("Record ID must be a non-empty GUID.", "recordId");
            return id;
        }

        private static bool IsUnicast(IPAddress address)
        {
            byte[] bytes = address.GetAddressBytes();
            return bytes[0] != 0 && bytes[0] < 224 && !(bytes[0] == 255);
        }

        private static void ValidatePort(int value, string name)
        {
            if (value < 1024 || value > 65535)
                throw new ArgumentException(name + " must be between 1024 and 65535.");
        }

        private static void ValidatePath(string value, string name, bool required)
        {
            ValidateText(value, name, 1024, required);
            if (String.IsNullOrEmpty(value)) return;
            if (value.IndexOf('"') >= 0 || !Path.IsPathRooted(value))
                throw new ArgumentException(name + " must be an absolute path without quotes.");
        }

        private static void ValidateCommands(string[] commands, string name)
        {
            if (commands == null) return;
            if (commands.Length > 128) throw new ArgumentException(name + " cannot exceed 128 commands.");
            foreach (string command in commands) ValidateText(command, name + " entry", 1024, true);
        }

        private static void ValidateText(string value, string name, int maximumLength, bool required)
        {
            if (String.IsNullOrEmpty(value))
            {
                if (required) throw new ArgumentException(name + " is required.");
                return;
            }
            if (value.Length > maximumLength || (required && String.IsNullOrEmpty(value.Trim())))
                throw new ArgumentException(name + " is empty or too long.");
            foreach (char c in value)
                if (c < 32 || c > 126)
                    throw new ArgumentException(name + " must contain printable ASCII characters only.");
        }
    }
}
