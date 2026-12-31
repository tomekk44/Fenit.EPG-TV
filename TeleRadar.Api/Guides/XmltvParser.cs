using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace TeleRadar.Api.Guides;

/// <summary>Reads a guide in the XMLTV format, plain or gzipped.</summary>
public static class XmltvParser
{
    public static Guide ParseFile(string path)
    {
        using var file = File.OpenRead(path);
        var isGzip = file.ReadByte() == 0x1f && file.ReadByte() == 0x8b;
        file.Position = 0;
        if (!isGzip) return Parse(file);

        using var unzipped = new GZipStream(file, CompressionMode.Decompress);
        return Parse(unzipped);
    }

    public static Guide Parse(Stream xml)
    {
        var channels = new List<Channel>();
        var programmes = new List<(string, Programme)>();
        // Repeats share most of their text, so keeping one copy of each saves a lot of memory.
        var pool = new HashSet<string>();
        // The unpacked file is over 70 MB, so it is read one element at a time.
        using var reader = XmlReader.Create(xml, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreWhitespace = true,
            IgnoreComments = true,
        });

        reader.MoveToContent();
        reader.Read();
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Name is "channel" or "programme")
            {
                // ReadFrom moves the reader past the element.
                var element = (XElement)XNode.ReadFrom(reader);
                if (element.Name.LocalName == "channel")
                {
                    if (ReadChannel(element) is { } channel) channels.Add(channel);
                }
                else if (ReadProgramme(element, pool) is { } programme)
                {
                    programmes.Add(programme);
                }
            }
            else
            {
                reader.Read();
            }
        }

        return new Guide(channels, programmes);
    }

    private static Channel? ReadChannel(XElement element)
    {
        var id = (string?)element.Attribute("id");
        return string.IsNullOrEmpty(id)
            ? null
            : new Channel(id, Text(element, "display-name") ?? id, ImageUrl(element));
    }

    private static (string, Programme)? ReadProgramme(XElement element, HashSet<string> pool)
    {
        var channelId = (string?)element.Attribute("channel");
        var title = Text(element, "title");
        if (string.IsNullOrEmpty(channelId) || title is null
            || ParseTime((string?)element.Attribute("start")) is not { } start
            || ParseTime((string?)element.Attribute("stop")) is not { } stop)
        {
            return null;
        }

        return (Shared(channelId)!, new Programme(
            start,
            stop,
            Shared(title)!,
            Shared(Text(element, "desc")),
            Shared(Text(element, "category")),
            Shared(ImageUrl(element)),
            Shared(Text(element, "episode-num")),
            LeadingNumber(Text(element, "date"), digits: 4),
            LeadingNumber(element.Element("rating") is { } rating ? Text(rating, "value") : null, digits: 2)));

        string? Shared(string? text)
        {
            if (text is null) return null;
            if (pool.TryGetValue(text, out var known)) return known;
            pool.Add(text);
            return text;
        }
    }

    /// <summary>Parses an XMLTV time, such as "20261228201500 +0100", into UTC.</summary>
    private static DateTimeOffset? ParseTime(string? value) =>
        DateTimeOffset.TryParseExact(value, "yyyyMMddHHmmss zzz", CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal, out var time)
            ? time
            : null;

    private static string? Text(XElement parent, string name)
    {
        var text = parent.Element(name)?.Value.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string? ImageUrl(XElement parent)
    {
        var url = ((string?)parent.Element("icon")?.Attribute("src"))?.Trim();
        if (string.IsNullOrEmpty(url)) return null;
        // Android and iOS block plain http by default, and the source's own logos are also served over https.
        return url.StartsWith("http://epg.ovh/", StringComparison.OrdinalIgnoreCase) ? "https" + url[4..] : url;
    }

    /// <summary>Reads the number that a value starts with: 12 from "12+", 2025 from "20250101".</summary>
    private static int? LeadingNumber(string? value, int digits)
    {
        if (value is null) return null;
        var length = value.Take(digits).TakeWhile(char.IsAsciiDigit).Count();
        return length == 0 ? null : int.Parse(value.AsSpan(0, length), CultureInfo.InvariantCulture);
    }
}
