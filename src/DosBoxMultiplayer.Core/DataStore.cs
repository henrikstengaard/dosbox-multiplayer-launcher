using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace DosBoxMultiplayer.Core
{
    public sealed class DataStore
    {
        private const long MaximumXmlCharacters = 1024 * 1024;
        private readonly string root;
        private readonly string settingsPath;

        public DataStore(string root, string launcherDirectory)
        {
            if (String.IsNullOrEmpty(root)) throw new ArgumentException("A data directory is required.", "root");
            if (String.IsNullOrEmpty(launcherDirectory)) throw new ArgumentException("A launcher directory is required.", "launcherDirectory");
            this.root = Path.GetFullPath(root);
            settingsPath = Path.GetFullPath(Path.Combine(launcherDirectory, "settings.xml"));
            ProfilesDirectory = Path.GetFullPath(Path.Combine(launcherDirectory, "profiles"));
            Games = new GameLibrary(Path.Combine(launcherDirectory, "games"));
        }

        public string Root { get { return root; } }
        public string ProfilesDirectory { get; private set; }
        public GameLibrary Games { get; private set; }

        public static string GetDataDirectory(bool portable)
        {
            if (portable) return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (String.IsNullOrEmpty(local))
                throw new InvalidOperationException("The local application data directory is unavailable.");
            return Path.Combine(local, "DosBoxMultiplayerLauncher");
        }

        public LauncherSettings LoadSettings()
        {
            string path = settingsPath;
            string legacyPath = Path.Combine(root, "settings.xml");
            bool migrate = !File.Exists(path) && File.Exists(legacyPath);
            if (migrate) path = legacyPath;
            if (!File.Exists(path)) return new LauncherSettings();
            LauncherSettings settings = ReadXml<LauncherSettings>(path, "LauncherSettings");
            try { Validation.ValidateSettings(settings); }
            catch (ArgumentException ex) { throw new InvalidDataException("Invalid settings in " + path + ": " + ex.Message, ex); }
            if (migrate) SaveSettings(settings);
            return settings;
        }

        public void SaveSettings(LauncherSettings settings)
        {
            Validation.ValidateSettings(settings);
            WriteXml(settingsPath, settings);
        }

        public List<GameProfile> LoadProfiles()
        {
            List<GameProfile> profiles = new List<GameProfile>();
            string directory = ProfilesDirectory;
            if (!Directory.Exists(directory)) return profiles;
            string[] paths = Directory.GetFiles(directory, "*.xml");
            Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                GameProfile profile = ReadXml<GameProfile>(path, "GameProfile");
                try
                {
                    Validation.ValidateProfile(profile);
                    Guid id = Validation.ParseRecordId(profile.RecordId);
                    if (!String.Equals(Path.GetFileNameWithoutExtension(path), id.ToString("D"), StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("Record ID does not match the profile filename.");
                }
                catch (ArgumentException ex) { throw new InvalidDataException("Invalid profile in " + path + ": " + ex.Message, ex); }
                profiles.Add(profile);
            }
            return profiles;
        }

        public void SaveProfile(GameProfile profile)
        {
            Validation.ValidateProfile(profile);
            if (String.IsNullOrEmpty(profile.RecordId))
                profile.RecordId = Guid.NewGuid().ToString("D");
            else
                profile.RecordId = Validation.ParseRecordId(profile.RecordId).ToString("D");
            WriteXml(ProfilePath(profile.RecordId), profile);
        }

        public int ScanGames()
        {
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GameProfile profile in LoadProfiles())
                existing.Add(profile.InstallDirectory);

            List<GameProfile> additions = new List<GameProfile>();
            foreach (string folder in Games.GetFolders())
                if (existing.Add(folder))
                {
                    GameProfile profile = Games.GuessProfile(folder);
                    Validation.ValidateProfile(profile);
                    additions.Add(profile);
                }

            foreach (GameProfile profile in additions)
                SaveProfile(profile);
            return additions.Count;
        }

        public void DeleteProfile(GameProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            string id = Validation.ParseRecordId(profile.RecordId).ToString("D");
            string path = ProfilePath(id);
            if (!File.Exists(path)) throw new FileNotFoundException("Profile not found.", path);
            File.Delete(path);
        }

        public GameProfile ImportTemplate(string path)
        {
            GameProfile profile = ReadTemplate(path);
            try { Validation.ValidateProfile(profile); }
            catch (ArgumentException ex) { throw new InvalidDataException("Invalid template in " + path + ": " + ex.Message, ex); }
            SaveProfile(profile);
            return profile;
        }

        public GameProfile ReadTemplate(string path)
        {
            if (String.IsNullOrEmpty(path)) throw new ArgumentException("A template path is required.", "path");
            GameProfile profile = ReadXml<GameProfile>(path, "GameProfile");
            profile.RecordId = null;
            try { Validation.ValidateTemplate(profile); }
            catch (ArgumentException ex) { throw new InvalidDataException("Invalid template in " + path + ": " + ex.Message, ex); }
            return profile;
        }

        private string ProfilePath(string recordId)
        {
            return Path.Combine(ProfilesDirectory, recordId + ".xml");
        }

        private static T ReadXml<T>(string path, string expectedRoot)
        {
            try
            {
                XmlReaderSettings settings = new XmlReaderSettings();
                settings.DtdProcessing = DtdProcessing.Prohibit;
                settings.XmlResolver = null;
                settings.MaxCharactersInDocument = MaximumXmlCharacters;
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (XmlReader reader = XmlReader.Create(stream, settings))
                {
                    reader.MoveToContent();
                    if (reader.LocalName != expectedRoot || reader.NamespaceURI != "" || reader.GetAttribute("schemaVersion") != "1")
                        throw new InvalidDataException("Expected " + expectedRoot + " with schemaVersion=\"1\".");
                    T result = (T)new XmlSerializer(typeof(T)).Deserialize(reader);
                    while (reader.Read()) { }
                    return result;
                }
            }
            catch (XmlException ex) { throw new InvalidDataException("Invalid XML in " + path + ": " + ex.Message, ex); }
            catch (InvalidOperationException ex) { throw new InvalidDataException("Invalid XML in " + path + ": " + ex.Message, ex); }
        }

        private static void WriteXml<T>(string path, T value)
        {
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string staged = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                XmlWriterSettings settings = new XmlWriterSettings();
                settings.Encoding = new UTF8Encoding(false);
                settings.Indent = true;
                using (FileStream stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (XmlWriter writer = XmlWriter.Create(stream, settings))
                        new XmlSerializer(typeof(T)).Serialize(writer, value);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(staged, path, null);
                else
                    File.Move(staged, path);
            }
            finally
            {
                if (File.Exists(staged)) File.Delete(staged);
            }
        }
    }
}
