using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DosBoxMultiplayer.Core
{
    public sealed class GameLibrary
    {
        internal GameLibrary(string directory)
        {
            DirectoryPath = Path.GetFullPath(directory);
        }

        public string DirectoryPath { get; private set; }

        public string ResolveDirectory(string folder)
        {
            Validation.ValidateGameFolder(folder);
            CheckNotLinked(DirectoryPath);
            string path = Path.Combine(DirectoryPath, folder);
            CheckNotLinked(path);
            return path;
        }

        internal IEnumerable<string> GetFolders()
        {
            CheckNotLinked(DirectoryPath);
            string[] directories = Directory.GetDirectories(DirectoryPath);
            Array.Sort(directories, StringComparer.OrdinalIgnoreCase);
            foreach (string path in directories)
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                    yield return Path.GetFileName(path);
        }

        public List<string> GetExecutables(string folder)
        {
            string directory = ResolveDirectory(folder);
            List<string> executables = new List<string>();
            if (Directory.Exists(directory))
                FindExecutables(directory, "", executables);
            executables.Sort(StringComparer.OrdinalIgnoreCase);
            return executables;
        }

        private static void FindExecutables(string directory, string prefix, List<string> executables)
        {
            foreach (string file in Directory.GetFiles(directory))
            {
                string extension = Path.GetExtension(file).ToUpperInvariant();
                string name = Path.GetFileName(file);
                if ((extension == ".EXE" || extension == ".COM" || extension == ".BAT") &&
                    IsDosName(name) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
                    executables.Add(prefix + name);
            }
            foreach (string child in Directory.GetDirectories(directory))
            {
                string name = Path.GetFileName(child);
                if (IsDosName(name) && (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                    FindExecutables(child, prefix + name + "\\", executables);
            }
        }

        private static bool IsDosName(string name)
        {
            foreach (char c in name)
                if (c < 32 || c > 126 || "\"%<>|&:?*".IndexOf(c) >= 0)
                    return false;
            return true;
        }

        private static void CheckNotLinked(string path)
        {
            if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The game library cannot use a linked directory: " + path);
        }

        public static string[] ExecutableCommands(string executable)
        {
            int separator = executable.LastIndexOf('\\');
            if (separator < 0) return new string[] { QuoteDosPath(executable) };
            return new string[] { "cd " + QuoteDosPath("\\" + executable.Substring(0, separator)),
                QuoteDosPath(executable.Substring(separator + 1)) };
        }

        private static string QuoteDosPath(string path)
        {
            return path.IndexOf(' ') >= 0 ? "\"" + path + "\"" : path;
        }

        internal GameProfile GuessProfile(string folder)
        {
            string id = MakeId(folder);
            string main = null, setup = null, host = null, client = null;
            int mainRank = Int32.MaxValue, setupRank = Int32.MaxValue;
            foreach (string executable in GetExecutables(folder))
            {
                string stem = executable.Substring(executable.LastIndexOf('\\') + 1);
                stem = MakeId(Path.GetFileNameWithoutExtension(stem));
                if (stem == "host" || stem == "server")
                {
                    if (host == null) host = executable;
                }
                else if (stem == "join" || stem == "client")
                {
                    if (client == null) client = executable;
                }
                else if (stem.Contains("setup") || stem.Contains("config") || stem == "setsound")
                {
                    int rank = stem == "setup" ? 0 : stem == "config" || stem == "setsound" ? 1 :
                        stem == "ipxsetup" ? 3 : 2;
                    if (rank < setupRank) { setup = executable; setupRank = rank; }
                }
                else if (!stem.StartsWith("install", StringComparison.Ordinal) &&
                    !stem.StartsWith("uninst", StringComparison.Ordinal) && !stem.StartsWith("patch", StringComparison.Ordinal) &&
                    stem != "dos4gw" && stem != "dos32a" && stem != "cwsdpmi")
                {
                    int rank = stem == id ? 0 : stem == "play" || stem == "start" || stem == "run" || stem == "game" ? 2 : 4;
                    if (executable.IndexOf('\\') >= 0) rank++;
                    if (rank < mainRank) { main = executable; mainRank = rank; }
                }
            }

            GameProfile profile = new GameProfile { Id = id, Title = folder.Substring(0, Math.Min(80, folder.Length)),
                GameVersion = "1.0", InstallDirectory = folder };
            if (main != null) profile.SinglePlayerCommands = ExecutableCommands(main);
            if (setup != null) profile.SetupCommands = ExecutableCommands(setup);
            if (host != null) profile.HostCommands = ExecutableCommands(host);
            if (client != null) profile.ClientCommands = ExecutableCommands(client);
            return profile;
        }

        private static string MakeId(string name)
        {
            StringBuilder id = new StringBuilder();
            foreach (char c in name.ToLowerInvariant())
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                    id.Append(c);
                else if (id.Length > 0 && id[id.Length - 1] != '-')
                    id.Append('-');
                if (id.Length == 64) break;
            }
            return id.Length == 0 ? "game" : id.ToString().TrimEnd('-');
        }
    }
}
