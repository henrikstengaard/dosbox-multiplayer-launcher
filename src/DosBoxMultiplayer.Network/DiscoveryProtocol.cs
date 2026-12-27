using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;

namespace DosBoxMultiplayer.Network
{
    internal static class DiscoveryProtocol
    {
        internal const int MaximumBytes = 1200;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static bool UsableAddress(IPAddress address)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] b = address.GetAddressBytes();
            return b[0] != 0 && b[0] != 127 && b[0] < 224 && !(b[0] == 255 && b[1] == 255 && b[2] == 255 && b[3] == 255);
        }

        internal static bool Label(string value, bool required)
        {
            if (String.IsNullOrEmpty(value)) return !required;
            if (value.Length > 80) return false;
            try { XmlConvert.VerifyXmlChars(value); }
            catch (XmlException) { return false; }
            foreach (char c in value)
            {
                UnicodeCategory category = Char.GetUnicodeCategory(c);
                if (Char.IsControl(c) || category == UnicodeCategory.Format || category == UnicodeCategory.Surrogate ||
                    category == UnicodeCategory.LineSeparator || category == UnicodeCategory.ParagraphSeparator) return false;
            }
            return true;
        }

        internal static bool Valid(SessionInfo session, int discoveryPort)
        {
            if (session == null || session.SessionId == Guid.Empty || String.IsNullOrEmpty(session.GameId) || session.GameId.Length > 64 ||
                !Label(session.GameVersion, false) || !Label(session.HostName, true) || !Label(session.RoomName, false) || session.Protocol != "Ipx" ||
                session.Port < 1024 || session.Port > 65535 || session.Port == discoveryPort) return false;
            foreach (char c in session.GameId)
                if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-') return false;
            return true;
        }

        internal static byte[] Serialize(SessionInfo session, bool goodbye)
        {
            StringBuilder text = new StringBuilder();
            XmlWriterSettings settings = new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Document };
            using (XmlWriter writer = XmlWriter.Create(text, settings))
            {
                writer.WriteStartElement("DosBoxLan");
                writer.WriteAttributeString("version", "1");
                writer.WriteAttributeString("type", goodbye ? "goodbye" : "announce");
                writer.WriteElementString("SessionId", session.SessionId.ToString("D"));
                if (!goodbye)
                {
                    writer.WriteElementString("GameId", session.GameId);
                    writer.WriteElementString("GameVersion", session.GameVersion);
                    writer.WriteElementString("HostName", session.HostName);
                    writer.WriteElementString("RoomName", session.RoomName);
                    writer.WriteElementString("Protocol", session.Protocol);
                    writer.WriteElementString("Port", session.Port.ToString(CultureInfo.InvariantCulture));
                }
                writer.WriteEndElement();
            }
            byte[] bytes = Utf8.GetBytes(text.ToString());
            if (bytes.Length > MaximumBytes) throw new ArgumentException("The encoded announcement exceeds 1200 bytes.", "session");
            return bytes;
        }

        private static string Field(XmlElement root, string name, bool required)
        {
            XmlElement found = null;
            foreach (XmlNode node in root.ChildNodes)
            {
                XmlElement element = node as XmlElement;
                if (element == null || element.LocalName != name || element.NamespaceURI.Length != 0) continue;
                if (found != null) throw new FormatException("Duplicate field.");
                found = element;
            }
            if (found == null)
            {
                if (required) throw new FormatException("Missing field.");
                return null;
            }
            foreach (XmlNode child in found.ChildNodes)
                if (child.NodeType != XmlNodeType.Text && child.NodeType != XmlNodeType.CDATA) throw new FormatException("Invalid field.");
            return found.InnerText;
        }

        internal static bool TryParse(byte[] bytes, int length, IPAddress source, int discoveryPort, out SessionInfo session, out bool goodbye)
        {
            session = null;
            goodbye = false;
            if (length <= 0 || length > MaximumBytes || !UsableAddress(source)) return false;
            try
            {
                string text = Utf8.GetString(bytes, 0, length);
                XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaximumBytes };
                XmlDocument document = new XmlDocument();
                document.XmlResolver = null;
                using (StringReader input = new StringReader(text))
                using (XmlReader reader = XmlReader.Create(input, settings)) document.Load(reader);
                XmlElement root = document.DocumentElement;
                if (root == null || root.Name != "DosBoxLan" || root.NamespaceURI.Length != 0 || root.GetAttribute("version") != "1") return false;
                string type = root.GetAttribute("type");
                if (type != "announce" && type != "goodbye") return false;
                Guid id;
                if (!Guid.TryParse(Field(root, "SessionId", true), out id) || id == Guid.Empty) return false;
                goodbye = type == "goodbye";
                SessionInfo parsed = new SessionInfo { SessionId = id, Address = source };
                if (!goodbye)
                {
                    parsed.GameId = Field(root, "GameId", true);
                    parsed.GameVersion = Field(root, "GameVersion", false) ?? "";
                    parsed.HostName = Field(root, "HostName", true);
                    parsed.RoomName = Field(root, "RoomName", false) ?? "";
                    parsed.Protocol = Field(root, "Protocol", true);
                    string port = Field(root, "Port", true);
                    int number;
                    if (!Int32.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out number)) return false;
                    parsed.Port = number;
                    if (!Valid(parsed, discoveryPort)) return false;
                }
                session = parsed;
                return true;
            }
            catch (Exception ex)
            {
                if (ex is XmlException || ex is FormatException || ex is DecoderFallbackException || ex is ArgumentException) return false;
                throw;
            }
        }
    }
}
