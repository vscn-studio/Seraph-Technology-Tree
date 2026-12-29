using System.Diagnostics;
using System.Text.RegularExpressions;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VssttMod;

internal enum ChoiceKind { Parent, Dependencies, Collectible, Block, Entity, Map, Product, Mod, Sound }

internal sealed record QuestChoice(string Code, string Name, string Aliases = "", CollectibleObject? Item = null, bool Task = false)
{
    public bool Matches(string query) => Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Name.Contains(query, StringComparison.OrdinalIgnoreCase) || Aliases.Contains(query, StringComparison.OrdinalIgnoreCase);
}

// Keep registry lookups on the client thread. Wildcard name resolution for large modpacks
// is spread over multiple frames and reused when another field opens the same list.
internal sealed class ChoiceIndex(IEnumerable<QuestChoice> source)
{
    public readonly Dictionary<string, QuestChoice> Entries = [];
    private IEnumerator<QuestChoice>? pending = source.GetEnumerator();
    public bool Loading => pending != null;

    public void Advance(Action<QuestChoice>? added = null)
    {
        long start = Stopwatch.GetTimestamp();
        while (pending != null)
        {
            if (!pending.MoveNext())
            {
                pending.Dispose();
                pending = null;
                break;
            }
            if (Entries.TryAdd(pending.Current.Code, pending.Current)) added?.Invoke(pending.Current);
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 5) break;
        }
    }
}

internal sealed class QuestChoices(ICoreClientAPI api)
{
    private readonly Dictionary<ChoiceKind, ChoiceIndex> cache = [];

    public static ChoiceKind Targets(string kind) => kind switch
    {
        "all" => ChoiceKind.Dependencies,
        "kill" => ChoiceKind.Entity,
        "map" or "sketch" => ChoiceKind.Map,
        _ => ChoiceKind.Block
    };

    public ChoiceIndex For(ChoiceKind kind, QuestPack book, string? id)
    {
        if (kind is ChoiceKind.Parent or ChoiceKind.Dependencies)
            return new(Tasks(book, id!, kind == ChoiceKind.Dependencies));
        if (!cache.TryGetValue(kind, out var index)) cache.Add(kind, index = new(Registry(kind)));
        return index;
    }

    // Resolve only the values being edited. Opening a form doesn't enumerate the world.
    public string? Label(ChoiceKind kind, string code, Catalog catalog)
    {
        if (kind is ChoiceKind.Parent or ChoiceKind.Dependencies)
            return catalog.Cards.GetValueOrDefault(code)?.Title;
        if (cache.GetValueOrDefault(kind)?.Entries.TryGetValue(code, out var choice) == true)
            return choice.Name;
        if (kind == ChoiceKind.Mod) return api.ModLoader.GetMod(code)?.Info?.Name;
        if (kind == ChoiceKind.Sound || !Catalog.Code(code)) return null;
        var key = new AssetLocation(code);
        if (kind == ChoiceKind.Entity) return Asset(key, "item-creature", null).Name;
        CollectibleObject? item = kind == ChoiceKind.Block ? null : api.World.GetItem(key);
        item ??= api.World.GetBlock(key);
        return item is { IsMissing: false } && item.Code == key ? Asset(key, item is Block ? "block" : "item", item).Name : null;
    }

    private static IEnumerable<QuestChoice> Tasks(QuestPack book, string id, bool dependencies)
    {
        // A new edge to any task already depending on us would close a cycle.
        var cards = book.Chapters.SelectMany(ch => ch.Cards).ToDictionary(c => c.Id);
        var excluded = new Dictionary<string, bool> { [id] = true, [""] = false };
        bool Exclude(string key)
        {
            if (excluded.TryGetValue(key, out bool skip)) return skip;
            var card = cards[key];
            return excluded[key] = Exclude(card.Parent) || card.Event == "all" && card.Codes.Any(Exclude);
        }
        foreach (var chapter in book.Chapters)
        foreach (var card in chapter.Cards)
        {
            if (Exclude(card.Id) || dependencies && card.Event == "read") continue;
            string title = card.Localized().Title + "  ·  " + BookLanguage.Choose(chapter.Name, chapter.NameEn,
                chapter.Translations, t => t.Name);
            string aliases = $"{card.Title} {card.TitleEn} {chapter.Name} {chapter.NameEn} " +
                string.Join(" ", card.Translations?.Values.Select(t => t.Title) ?? []) + " " +
                string.Join(" ", chapter.Translations?.Values.Select(t => t.Name) ?? []);
            yield return new(card.Id, title, aliases, Task: true);
        }
    }

    private static QuestChoice Asset(AssetLocation code, string type, CollectibleObject? item)
    {
        string key = $"{code.Domain}:{type}-{code.Path}";
        string? Translation(string language) =>
            Lang.AvailableLanguages.GetValueOrDefault(language)?.GetMatchingIfExists(key);
        string? name = Translation(Lang.CurrentLocale);
        string? english = Lang.CurrentLocale == "en" ? name : Translation("en");
        string? chinese = Lang.CurrentLocale == "zh-cn" ? name : Translation("zh-cn");
        return new(code.ToString(), name ?? english ?? chinese ?? code.Path, $"{english} {chinese}", item);
    }

    private IEnumerable<QuestChoice> Registry(ChoiceKind kind)
    {
        var world = api.World;
        if (kind == ChoiceKind.Mod)
        {
            foreach (var mod in api.ModLoader.Mods)
                if (mod.Info is { ModID.Length: > 0 } info) yield return new(info.ModID, info.Name ?? info.ModID);
            yield break;
        }
        if (kind == ChoiceKind.Sound)
        {
            foreach (var location in api.Assets.GetLocations("sounds/", "game").OrderBy(l => l.Path, StringComparer.Ordinal))
            {
                if (location.Domain != "game" || !Regex.IsMatch(location.Path, @"\Asounds/[a-z0-9_/-]+\.ogg\z")) continue;
                string path = location.Path[7..^4];
                yield return new(path, path[(path.LastIndexOf('/') + 1)..]);
            }
            yield break;
        }
        if (kind == ChoiceKind.Entity)
        {
            foreach (var entity in world.EntityTypes)
                if (entity?.Code is { } code && Catalog.Code(code.ToString()))
                    yield return Asset(code, "item-creature", null);
            yield break;
        }
        IEnumerable<CollectibleObject> items = kind switch
        {
            ChoiceKind.Product => (world.GridRecipes ?? []).Where(QuestRecipes.Visible)
                .Select(r => r.Output!.ResolvedItemStack!.Collectible),
            ChoiceKind.Map => world.Items.Where(i => i?.Code?.Domain == "immersivemaps"),
            ChoiceKind.Block => world.Blocks,
            _ => world.Items.Cast<CollectibleObject>().Concat(world.Blocks)
        };
        foreach (var item in items.Where(i => i?.Code != null && !i.IsMissing).DistinctBy(i => i.Code))
        {
            if (Catalog.Code(item.Code.ToString()))
                yield return Asset(item.Code, item is Block ? "block" : "item", item);
        }
    }
}
