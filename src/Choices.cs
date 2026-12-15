using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AltLang
{
    internal sealed class ProgramChoice
    {
        public string Path { get; }
        public string Name { get; }
        public string Detail { get; }

        internal ProgramChoice(string path, string title = null)
        {
            Path = path;
            Name = System.IO.Path.GetFileName(path);
            Detail = title ?? System.IO.Path.GetDirectoryName(path);
        }

        internal static List<ProgramChoice> List(string selectedPath)
        {
            var list = Desktop.Windows().Select(pair => new ProgramChoice(pair.Key, pair.Value))
                .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (selectedPath != null && !list.Any(item => item.Matches(selectedPath)))
                list.Insert(0, new ProgramChoice(selectedPath));
            return list;
        }

        internal bool Matches(string path) => string.Equals(Path, path, StringComparison.OrdinalIgnoreCase);
    }

    internal sealed class LayoutChoice
    {
        internal IntPtr Handle { get; }
        internal uint Id => unchecked((uint)Handle.ToInt64());
        public string Code { get; }
        public string Name { get; private set; }
        public string Keyboard { get; }

        private LayoutChoice(InputLanguage language)
        {
            Handle = language.Handle;
            CultureInfo culture;
            try { culture = language.Culture; }
            catch (CultureNotFoundException) { culture = CultureInfo.InvariantCulture; }
            Code = culture == CultureInfo.InvariantCulture ? "?" : culture.TwoLetterISOLanguageName.ToUpperInvariant();
            Keyboard = language.LayoutName;
            switch (culture.Name)
            {
                case "en-US": Name = "Английский (США)"; break;
                case "en-GB": Name = "Английский (Великобритания)"; break;
                case "ru-RU": Name = "Русский"; break;
                default:
                    var name = culture == CultureInfo.InvariantCulture ? Keyboard : culture.DisplayName;
                    Name = string.IsNullOrEmpty(name) ? Id.ToString("X8") : char.ToUpper(name[0]) + name.Substring(1);
                    break;
            }
        }

        internal static List<LayoutChoice> List()
        {
            var items = InputLanguage.InstalledInputLanguages.Cast<InputLanguage>()
                .Select(language => new LayoutChoice(language)).ToList();
            foreach (var group in items.GroupBy(item => item.Name).Where(group => group.Count() > 1))
                foreach (var item in group) item.Name += " · " + item.Keyboard;
            return items.OrderBy(item => item.Id == 0x04090409 ? 0 : item.Code == "EN" ? 1 : 2)
                        .ThenBy(item => item.Name).ToList();
        }
    }
}
