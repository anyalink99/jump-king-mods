using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    // shared hardened XML settings so readers don't repeat DTD/resolver boilerplate 28 times
    internal static class XmlSafety
    {
        internal static XmlReaderSettings Settings(long maxChars = 0)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            if (maxChars > 0) settings.MaxCharactersInDocument = maxChars;
            return settings;
        }

        internal static XmlReader Create(string path, long maxChars = 0) { return XmlReader.Create(path, Settings(maxChars)); }
        internal static XmlReader Create(Stream stream, long maxChars = 0) { return XmlReader.Create(stream, Settings(maxChars)); }
        internal static XmlReader Create(TextReader reader, long maxChars = 0) { return XmlReader.Create(reader, Settings(maxChars)); }
        internal static XDocument Load(string path, long maxChars = 0) { using (var r = Create(path, maxChars)) return XDocument.Load(r); }
        internal static XDocument Load(Stream stream, long maxChars = 0) { using (var r = Create(stream, maxChars)) return XDocument.Load(r); }
        internal static XDocument Parse(string xml, long maxChars = 0) { using (var sr = new StringReader(xml)) using (var r = Create(sr, maxChars)) return XDocument.Load(r); }
    }
}
