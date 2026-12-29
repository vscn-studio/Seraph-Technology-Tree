using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VssttMod;

// The same document travels between the server, the authoring UI and the standalone file.
internal sealed record QuestPack(int Format, Chapter[] Chapters, Guide Guide, PackNote[]? Coverage = null,
    bool VideoSearch = false, string? IntroductionIcon = null, string[]? Languages = null)
{
    internal const int MaxJson = 4 * 1024 * 1024;
    private const int MaxWire = 900_000;
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        IgnoreReadOnlyProperties = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public Catalog Validate()
    {
        if (Format != 1) throw new InvalidDataException("Format");
        if (Languages != null && (Languages.Any(code => !BookLanguage.Valid(code)) ||
            Languages.Distinct().Count() != Languages.Length)) throw new InvalidDataException("Languages");
        var catalog = new Catalog(Chapters);
        _ = new QuestBook(catalog, this);
        return catalog;
    }

    // Also discover translations from hand-authored books without a language list.
    internal List<string> LanguageCodes()
    {
        HashSet<string> codes = [.. Languages ?? []];
        void Include<T>(Dictionary<string, T>? translations)
        {
            if (translations != null) codes.UnionWith(translations.Keys);
        }
        foreach (var chapter in Chapters)
        {
            Include(chapter.Translations);
            foreach (var card in chapter.Cards)
            {
                Include(card.Translations);
                foreach (var step in card.Plan?.Stages ?? []) Include(step.Translations);
            }
        }
        Include(Guide.Introduction.Translations);
        foreach (var lesson in Guide.Lessons) Include(lesson.Translations);
        foreach (var note in Coverage ?? []) Include(note.Translations);
        codes.Remove(BookLanguage.Primary);
        codes.Remove(BookLanguage.English);
        return [BookLanguage.Primary, BookLanguage.English, .. codes.Order(StringComparer.Ordinal)];
    }

    public static QuestPack Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaxJson) throw new InvalidDataException("JSON > 4 MiB");
        if (bytes.StartsWith(System.Text.Encoding.UTF8.Preamble)) bytes = bytes[3..];
        return JsonSerializer.Deserialize<QuestPack>(bytes, Json) ?? throw new InvalidDataException("Empty book");
    }

    public byte[] Serialize()
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        if (json.Length > MaxJson) throw new InvalidDataException("JSON > 4 MiB");
        return json;
    }

    public static byte[] Compress(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var zip = new GZipStream(output, CompressionLevel.Fastest, true)) zip.Write(bytes);
        if (output.Length > MaxWire) throw new InvalidDataException("GZip > 900 KB");
        return output.ToArray();
    }

    public static QuestPack Unpack(byte[] data)
    {
        if (data is not { Length: > 0 and <= MaxWire }) throw new InvalidDataException("GZip size");
        using var zip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        byte[] chunk = new byte[16384];
        int read;
        while ((read = zip.Read(chunk)) > 0)
        {
            if (output.Length + read > MaxJson) throw new InvalidDataException("JSON > 4 MiB");
            output.Write(chunk, 0, read);
        }
        return Parse(output.GetBuffer().AsSpan(0, (int)output.Length));
    }
}

internal sealed class QuestPackFile(string path)
{
    private byte[]? loaded;

    public QuestPack Load(byte[] starter)
    {
        if (!File.Exists(path))
        {
            QuestPack.Parse(starter).Validate();
            Write(starter, false);
        }
        var bytes = Read();
        var pack = QuestPack.Parse(bytes);
        pack.Validate();
        loaded = bytes;
        return pack;
    }

    private byte[] Read()
    {
        if (new FileInfo(path).Length > QuestPack.MaxJson) throw new InvalidDataException("JSON > 4 MiB");
        return File.ReadAllBytes(path);
    }

    public void Save(byte[] json)
    {
        if (loaded == null || !File.Exists(path) || !loaded.AsSpan().SequenceEqual(Read()))
            throw new IOException("The quest book changed on disk. Restart to load it.");
        Write(json, true);
        loaded = json;
    }

    private void Write(byte[] json, bool replace)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temp, json);
            if (replace) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
        }
        finally { File.Delete(temp); }
    }
}
