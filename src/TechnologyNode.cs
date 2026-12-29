using System.Text.RegularExpressions;

namespace VssttMod;

internal sealed record TechnologyNode(string Id, string Parent, string Title, string Goal, string Tip,
    string Event, string[] Codes, string[] Mods, string? Flavor = null, bool GroundStorage = false,
    string? TitleEn = null, string? GoalEn = null, string? TipEn = null, string? FlavorEn = null,
    string? Icon = null, string[]? Recipes = null, QuestBlueprint.Plan? Plan = null,
    Dictionary<string, TaskText>? Translations = null)
{
    internal TaskText TextIn(string code) => code switch
    {
        BookLanguage.Primary => new(Title, Goal, Tip, Flavor),
        BookLanguage.English => new(TitleEn ?? "", GoalEn ?? "", TipEn ?? "", FlavorEn),
        _ => Translations?.GetValueOrDefault(code) ?? new()
    };

    internal TechnologyNode WithText(string code, TaskText text) => code switch
    {
        BookLanguage.Primary => this with { Title = text.Title, Goal = text.Goal, Tip = text.Tip, Flavor = text.Flavor },
        BookLanguage.English => this with { TitleEn = text.Title, GoalEn = text.Goal, TipEn = text.Tip, FlavorEn = text.Flavor },
        _ => this with { Translations = BookLanguage.Put(Translations, code, text) }
    };

    public TechnologyNode Localized() => this with
    {
        Title = BookLanguage.Choose(Title, TitleEn, Translations, t => t.Title),
        Goal = BookLanguage.Choose(Goal, GoalEn, Translations, t => t.Goal),
        Tip = BookLanguage.Choose(Tip, TipEn, Translations, t => t.Tip),
        Flavor = Flavor == null ? null : BookLanguage.Choose(Flavor, FlavorEn, Translations, t => t.Flavor)
    };
}

internal sealed record Chapter(string Name, string Theme, TechnologyNode[] Cards,
    string? Sound = null, float SoundVolume = 1f, string? NameEn = null, string? ThemeEn = null,
    Dictionary<string, ChapterText>? Translations = null)
{
    internal ChapterText TextIn(string code) => code switch
    {
        BookLanguage.Primary => new(Name, Theme),
        BookLanguage.English => new(NameEn ?? "", ThemeEn ?? ""),
        _ => Translations?.GetValueOrDefault(code) ?? new()
    };

    internal Chapter WithText(string code, ChapterText text) => code switch
    {
        BookLanguage.Primary => this with { Name = text.Name, Theme = text.Theme },
        BookLanguage.English => this with { NameEn = text.Name, ThemeEn = text.Theme },
        _ => this with { Translations = BookLanguage.Put(Translations, code, text) }
    };

    public Chapter Localized() => this with
    {
        Name = BookLanguage.Choose(Name, NameEn, Translations, t => t.Name),
        Theme = BookLanguage.Choose(Theme, ThemeEn, Translations, t => t.Theme),
        Cards = Cards.Select(c => c.Localized()).ToArray()
    };
}

internal sealed class Catalog
{
    public Chapter[] Chapters { get; }
    public Dictionary<string, TechnologyNode> Cards { get; } = [];
    public static readonly string[] Events = ["read", "structure", "place", "use", "break", "kill", "map", "sketch", "all"];
    internal static bool ValidId(string? id) => id != null && Regex.IsMatch(id, @"\A[a-z0-9_]{1,64}\z");
    internal static bool Code(string? code, bool pattern = false) => code is { Length: > 0 and <= 160 } &&
        Regex.IsMatch(code, @"\A[a-z0-9_*-]+:[a-z0-9_&*/-]+\z") && (pattern || !code.Contains('*'));

    public Catalog(Chapter[] chapters)
    {
        Chapters = chapters;
        if (chapters is not { Length: > 0 and <= 256 }) throw new InvalidDataException("Chapters");
        foreach (var chapter in chapters)
        {
            if (chapter == null || string.IsNullOrWhiteSpace(chapter.Name) || chapter.Theme == null ||
                chapter.Cards is not { Length: > 0 and <= 256 } || !BookLanguage.Valid(chapter.Translations) ||
                chapter.Sound is { } sound && !Regex.IsMatch(sound, @"\A[a-z0-9_:/-]*\z"))
                throw new InvalidDataException("Chapter: " + chapter?.Name);
            foreach (var card in chapter.Cards)
            {
                if (card == null || !ValidId(card.Id) ||
                    card.Parent == null || string.IsNullOrWhiteSpace(card.Title) || card.Goal == null || card.Tip == null ||
                    !Events.Contains(card.Event) || card.Codes == null || card.Mods == null || !BookLanguage.Valid(card.Translations) ||
                    card.Mods.Any(string.IsNullOrWhiteSpace) ||
                    (card.Event == "read" ? card.Codes.Length != 0 : card.Codes.Length is 0 or > 64) ||
                    card.Codes.Any(code => card.Event == "all" ? string.IsNullOrEmpty(code) : !Code(code, true)) ||
                    card.Icon != null && !Code(card.Icon) || card.Recipes?.Any(code => !Code(code, true)) == true ||
                    card.Plan != null && !card.Plan.Valid())
                    throw new InvalidDataException("Card: " + card?.Id);
                if (!Cards.TryAdd(card.Id, card)) throw new InvalidDataException("Duplicate ID: " + card.Id);
            }
        }
        var path = new HashSet<string>();
        var heights = new Dictionary<string, int>();
        int Visit(string id)
        {
            if (!Cards.TryGetValue(id, out var card)) throw new InvalidDataException("Unknown ID: " + id);
            if (heights.TryGetValue(id, out int height)) return height;
            if (!path.Add(id) || path.Count > 128) throw new InvalidDataException("Cycle or depth > 128: " + id);
            height = card.Parent.Length > 0 ? Visit(card.Parent) : 0;
            if (card.Event == "all")
                foreach (var dependency in card.Codes)
                {
                    height = Math.Max(height, Visit(dependency));
                    if (Cards[dependency].Event == "read") throw new InvalidDataException("Read-only target: " + dependency);
                }
            path.Remove(id);
            if (height >= 128) throw new InvalidDataException("Depth > 128: " + id);
            return heights[id] = height + 1;
        }
        foreach (var id in Cards.Keys) Visit(id);
    }

    public string Parent(TechnologyNode card, HashSet<string> active)
    {
        var id = card.Parent;
        while (id.Length > 0 && !active.Contains(id)) id = Cards[id].Parent;
        return id;
    }
}
