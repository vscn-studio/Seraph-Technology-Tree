using System.Text.Json;
using System.Text.RegularExpressions;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed class Targets
{
    private readonly Dictionary<(string Event, string Code), List<string>> index = [];
    private readonly List<TechnologyNode> milestones = [];
    public HashSet<string> Active { get; } = [];

    public Targets(Catalog catalog, IEnumerable<(string Code, string Kind)> registry)
    {
        var groups = registry.ToLookup(r => (r.Kind, r.Code.Split(':')[0]));
        foreach (var card in catalog.Cards.Values)
        {
            if (card.Event == "all") { milestones.Add(card); continue; }
            var kind = card.Event switch { "kill" => "entity", "map" or "sketch" => "item", _ => "block" };
            foreach (var pattern in card.Codes)
            {
                var prefix = pattern.Split('*')[0];
                var match = new Regex(@"\A" + Regex.Escape(pattern).Replace(@"\*", ".*") + @"\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
                var domain = pattern.Split(':')[0];
                var candidates = domain.Contains('*') ? groups.Where(g => g.Key.Kind == kind).SelectMany(g => g) : groups[(kind, domain)];
                foreach (var (code, _) in candidates)
                {
                    if (!code.StartsWith(prefix, StringComparison.Ordinal) || !match.IsMatch(code)) continue;
                    Active.Add(card.Id);
                    Register(card.Event, code, card.Id);
                    if (card.GroundStorage && card.Event == "structure") Register("ground", code, card.Id);
                }
            }
        }
        bool added;
        do
        {
            added = false;
            foreach (var card in milestones)
                if (card.Codes.All(Active.Contains)) added |= Active.Add(card.Id);
        } while (added);
    }

    private void Register(string action, string code, string id)
    {
        var key = (action, code);
        if (!index.TryGetValue(key, out var ids)) index.Add(key, ids = []);
        if (!ids.Contains(id)) ids.Add(id);
    }

    public bool Matches(string action, string code) => index.ContainsKey((action, code));

    public bool Observe(HashSet<string> completed, string action, string code)
    {
        if (!index.TryGetValue((action, code), out var ids)) return false;
        var changed = false;
        foreach (var id in ids) changed |= completed.Add(id);
        if (changed) Evaluate(completed);
        return changed;
    }

    public void Evaluate(HashSet<string> completed)
    {
        bool added;
        do
        {
            added = false;
            foreach (var card in milestones)
                if (Active.Contains(card.Id) && card.Codes.All(completed.Contains))
                    added |= completed.Add(card.Id);
        } while (added);
    }
}

internal sealed class Ledger
{
    private readonly Dictionary<string, HashSet<string>> entries;
    public Ledger(byte[]? data = null)
    {
        entries = data == null ? [] : JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(data)
            ?? throw new InvalidDataException("Invalid technology ledger");
    }
    public byte[] Save() => JsonSerializer.SerializeToUtf8Bytes(entries);
    public HashSet<string> Read(Territory territory)
    {
        if (!territory.Allowed) return [];
        if (!entries.TryGetValue(territory.Key, out var done)) entries.Add(territory.Key, done = []);
        return done;
    }
}

internal static class TechnologyLinks
{
    public const string Protocol = "vssttmod";
    private const string Prefix = Protocol + "://";

    public static string For(TechnologyNode card)
    {
        string title = QuestBook.Plain(card.Title);
        return $"<a href=\"{Prefix}{card.Id}\">{title}</a>";
    }

    public static (int Chapter, string Id)? Resolve(Catalog tree, string? href)
    {
        if (href == null || !href.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        string id = href[Prefix.Length..];
        if (!tree.Cards.ContainsKey(id)) return null;
        int chapter = Array.FindIndex(tree.Chapters, ch => ch.Cards.Any(c => c.Id == id));
        return chapter < 0 ? null : (chapter, id);
    }
}

internal sealed class Progress
{
    public HashSet<string> Active = [];
    public HashSet<string> Done = [];
    public string Label = "";
    public int Revision { get; set; }
    public string? NoticeSince(Progress? previous, Catalog tree)
    {
        if (previous == null || previous.Revision != Revision) return null;
        var titles = tree.Cards.Values.Where(c => Done.Contains(c.Id) && !previous.Done.Contains(c.Id))
            .Select(TechnologyLinks.For).ToArray();
        if (titles.Length == 0) return null;
        // VTML treats ASCII spaces at component boundaries as font-sized padding.
        return Lang.Get("vssttmod:chat", string.Join(Lang.Get("vssttmod:chat-separator"), titles));
    }

    public static HashSet<string> Decode(string? text) =>
        new((text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries));
    public static string Encode(IEnumerable<string> values) => string.Join(",", values.Order(StringComparer.Ordinal));
}
