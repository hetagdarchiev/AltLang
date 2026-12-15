using System;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace AltLang
{
    internal sealed class Preferences
    {
        internal static readonly string FileName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AltLang", "settings.xml");

        internal string Program { get; }
        internal uint LayoutId { get; }
        internal bool Enabled { get; }

        internal Preferences(string program, uint layoutId, bool enabled)
        {
            Program = program;
            LayoutId = layoutId;
            Enabled = enabled;
        }

        internal static Preferences Load(string file)
        {
            if (!File.Exists(file)) return null;
            XElement xml;
            using (var reader = XmlReader.Create(file, new XmlReaderSettings
                { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 65536 }))
                xml = XElement.Load(reader);

            var path = (string)xml.Attribute("program");
            uint id;
            bool enabled;
            if (xml.Name != "AltLang" || string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) ||
                !uint.TryParse((string)xml.Attribute("layout"), NumberStyles.HexNumber,
                               CultureInfo.InvariantCulture, out id) || id == 0 ||
                !bool.TryParse((string)xml.Attribute("enabled"), out enabled))
                throw new InvalidDataException("Проверьте настройки AltLang.");
            return new Preferences(path, id, enabled);
        }

        internal void Save(string file)
        {
            var data = new XElement("AltLang", new XAttribute("program", Program),
                new XAttribute("layout", LayoutId.ToString("X8")), new XAttribute("enabled", Enabled));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".tmp";
            try
            {
                data.Save(temp);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
