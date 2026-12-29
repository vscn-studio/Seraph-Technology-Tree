using System.Text.RegularExpressions;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed record Reading(string Zh, string En, string[]? Cards = null, string? Handbook = null,
    string PrepareZh = "", string PrepareEn = "", string ResultZh = "", string ResultEn = "",
    string[]? Materials = null, Dictionary<string, LessonText>? Translations = null)
{
    internal LessonText TextIn(string code) => code switch
    {
        BookLanguage.Primary => new(Zh, PrepareZh, ResultZh),
        BookLanguage.English => new(En, PrepareEn, ResultEn),
        _ => Translations?.GetValueOrDefault(code) ?? new()
    };

    internal Reading WithText(string code, LessonText text) => code switch
    {
        BookLanguage.Primary => this with { Zh = text.Text, PrepareZh = text.Prepare, ResultZh = text.Result },
        BookLanguage.English => this with { En = text.Text, PrepareEn = text.Prepare, ResultEn = text.Result },
        _ => this with { Translations = BookLanguage.Put(Translations, code, text) }
    };

    public string Result => BookLanguage.Choose(ResultZh, ResultEn, Translations, t => t.Result);
    public string Prepare => BookLanguage.Choose(PrepareZh, PrepareEn, Translations, t => t.Prepare);
    public string Text => BookLanguage.Choose(Zh, En, Translations, t => t.Text);
    public bool Valid() => BookLanguage.Valid(Translations) && Zh != null && En != null && PrepareZh != null && PrepareEn != null &&
        ResultZh != null && ResultEn != null && (Handbook == null || Regex.IsMatch(Handbook, @"\A[a-z0-9_-]+\z")) &&
        (Materials == null || Materials.Length <= 6 && Materials.All(m => Catalog.Code(m)));
}

internal sealed record PackNote(string ModId, string Note, string NoteEn, string[]? Cards = null,
    string? Archive = null, string? Role = null, Dictionary<string, string>? Translations = null);
internal sealed record Guide(Reading Introduction, Reading[] Lessons, string[]? MainPath = null,
    Dictionary<string,string>? Videos = null);

internal sealed class QuestBook
{
    public Reading Introduction { get; }
    public Dictionary<string, Reading> Lessons { get; } = [];
    public Dictionary<string, int> Chapters { get; } = [];
    private readonly Dictionary<string, PackNote> notes = [];
    private readonly string[] path;
    private readonly Dictionary<string,string> videos;
    private readonly bool videoSearch;

    public IEnumerable<string> Notes(TechnologyNode card) => card.Mods.Where(notes.ContainsKey)
        .Select(id => BookLanguage.Choose(notes[id].Note, notes[id].NoteEn, notes[id].Translations, t => t)).Distinct();

    public QuestBook(Catalog catalog, QuestPack pack)
    {
        var data = pack.Guide;
        if (data?.Introduction?.Valid() != true || data.Lessons == null)
            throw new InvalidDataException("Guide");
        foreach (var note in pack.Coverage ?? [])
            if (note == null || string.IsNullOrEmpty(note.ModId) || note.Note == null || note.NoteEn == null ||
                !BookLanguage.Valid(note.Translations) || !notes.TryAdd(note.ModId, note) ||
                note.Cards?.Any(id => id == null || !catalog.Cards.ContainsKey(id)) == true)
                throw new InvalidDataException("Coverage: " + note?.ModId);
        Introduction = data.Introduction;
        videoSearch = pack.VideoSearch;
        videos = data.Videos ?? [];
        path = data.MainPath ?? [];
        if (path.Distinct().Count() != path.Length || path.Any(id => id == null || !catalog.Cards.ContainsKey(id)))
            throw new InvalidDataException("MainPath");
        for (int i = 0; i < catalog.Chapters.Length; i++)
            foreach (var card in catalog.Chapters[i].Cards) Chapters.Add(card.Id, i);
        foreach (var lesson in data.Lessons)
        {
            if (lesson?.Valid() != true || lesson.Cards is not { Length: > 0 }) throw new InvalidDataException("Lesson");
            foreach (var id in lesson.Cards)
                if (id == null || !catalog.Cards.ContainsKey(id) || !Lessons.TryAdd(id, lesson))
                    throw new InvalidDataException("Lesson ID: " + id);
        }
    }

    internal static string Plain(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    private static string Title(string key) => "<strong>" + Lang.Get("vssttmod:" + key) + "</strong>";
    internal static string Link(string href, string caption) => $"<a href=\"{href}\">{Plain(caption)}</a>";
    internal static readonly string[] Sites = ["vintagestory.top", "github.com/vscn-studio", "mods.vintagestory.at/slssmod"];

    public string Video(TechnologyNode? card)
    {
        if (videos.TryGetValue(card?.Id ?? "intro", out string? bv) && bv != null &&
            System.Text.RegularExpressions.Regex.IsMatch(bv, @"\ABV[0-9A-Za-z]{10}\z"))
            return "https://www.bilibili.com/video/" + bv + "/";
        return "https://search.bilibili.com/all?keyword=" +
            Uri.EscapeDataString("复古物语 " + (card?.Title ?? "文明模拟"));
    }

    public bool HasVideo(TechnologyNode? card) => videoSearch || videos.ContainsKey(card?.Id ?? "intro");

    public string VideoLabel(TechnologyNode? card) => Lang.Get(Video(card).StartsWith("https://search.")
        ? "vssttmod:search-video" : "vssttmod:watch-video");

    public string? Next(Catalog catalog, string? id, Func<string, bool> active, Func<string, bool> completed)
    {
        int index = id == null ? -1 : Array.IndexOf(path, id);
        if (id != null && index < 0)
        {
            var cards = catalog.Chapters[Chapters[id]].Cards;
            return cards.FirstOrDefault(c => c.Parent == id && active(c.Id) && !completed(c.Id))?.Id
                ?? cards.SkipWhile(c => c.Id != id).Skip(1).FirstOrDefault(c => active(c.Id) && !completed(c.Id))?.Id;
        }
        var next = path.Skip(index + 1).FirstOrDefault(key => active(key) && !completed(key));
        if (id != null || next != null) return next;
        return catalog.Cards.Keys.FirstOrDefault(key => active(key) && !completed(key));
    }

    public string Page(Catalog catalog, TechnologyNode? card, System.Func<TechnologyNode, string> status, bool guide)
    {
        if (card == null)
        {
            var intro = Plain(Introduction.Text).Replace("\n", "<br><br>");
            foreach (string site in Sites)
                intro = intro.Replace(site, QuestBook.Link("https://" + site, Lang.Get("vssttmod:" + site.Split('/')[0])));
            return HasVideo(null) ? intro + "<br><br>" + QuestBook.Link(Video(null), VideoLabel(null)) : intro;
        }

        string Link(string id) => $"<a href=\"vssttmod://{id}\">{Plain(catalog.Cards[id].Title)}</a>";
        // Goal and status already appear above the preview and the article.
        var paragraphs = new List<string>();
        if (Lessons.TryGetValue(card.Id, out var lesson))
        {
            if (lesson.Prepare.Length > 0) paragraphs.Add(Title("prepare") + "  " + Plain(lesson.Prepare));
            if (lesson.Text.Length > 0) paragraphs.Add((card.Event == "read" ? "" : Title("action") + "<br>") + Plain(lesson.Text).Replace("\n", "<br>"));
            if (lesson.Result.Length > 0) paragraphs.Add(Title("result") + "  " + Plain(lesson.Result));
            if (guide && lesson.Handbook != null)
                paragraphs.Add($"<a href=\"handbook://seraph-{lesson.Handbook}\">{Lang.Get("vssttmod:lesson")}</a>");
        }
        if (card.Event == "all")
        {
            paragraphs.Add(Title("prerequisites") + "<br>" + Plain(card.Tip));
            foreach (string id in card.Codes)
            {
                var prerequisite = catalog.Cards[id];
                paragraphs.Add(Link(id) + "  " + Plain(status(prerequisite)) + "<br>" + Plain(prerequisite.Goal));
            }
        }
        else if (card.Tip.Length > 0) paragraphs.Add((card.Event == "read" ? "" : Title("requirements") + "<br>") + Plain(card.Tip));
        if (card.Parent.Length > 0 && !card.Codes.Contains(card.Parent))
            paragraphs.Add(Lang.Get("vssttmod:related", Link(card.Parent)));
        if (card.Mods.Length > 0)
            paragraphs.Add(Plain(Lang.Get("vssttmod:mods", string.Join(" · ", card.Mods))) + "<br>" +
                string.Join("<br>", Notes(card).Select(Plain)));
        return string.Join("<br><br>", paragraphs);
    }
}
