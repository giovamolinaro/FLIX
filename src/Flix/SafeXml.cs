using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace Flix;

internal static class SafeXml
{
    static readonly XmlReaderSettings Settings = CreateSettings();

    static XmlReaderSettings CreateSettings()
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
        return settings;
    }

    internal static XDocument Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = XmlReader.Create(stream, Settings, "");
        return XDocument.Load(reader, LoadOptions.None);
    }

    internal static XDocument Parse(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), Settings, "");
        return XDocument.Load(reader, LoadOptions.None);
    }
}