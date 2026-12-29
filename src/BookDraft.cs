namespace VssttMod;

// Copy on write. An open form, its draft and the last server snapshot never share mutable edits.
internal static class BookDraft
{
    private static T[] Move<T>(T[] source, int from, int to)
    {
        var list = source.ToList();
        list.RemoveAt(from);
        list.Insert(to, source[from]);
        return list.ToArray();
    }

    public static QuestPack MoveChapter(this QuestPack pack, int from, int to) =>
        pack with { Chapters = Move(pack.Chapters, from, to) };

    public static QuestPack SetChapter(this QuestPack pack, int index, Chapter chapter)
    {
        var chapters = pack.Chapters.ToList();
        if (index == chapters.Count) chapters.Add(chapter);
        else chapters[index] = chapter;
        return pack with { Chapters = chapters.ToArray() };
    }

    public static QuestPack MoveCard(this QuestPack pack, int index, int from, int to)
    {
        var chapter = pack.Chapters[index];
        return pack.SetChapter(index, chapter with { Cards = Move(chapter.Cards, from, to) });
    }

    private static Reading[] Without(Reading[] lessons, HashSet<string> ids) =>
        lessons.Select(l => l with { Cards = l.Cards!.Where(id => !ids.Contains(id)).ToArray() })
            .Where(l => l.Cards!.Length > 0).ToArray();

    public static QuestPack SetCard(this QuestPack pack, int index, TechnologyNode card, Reading lesson, int route)
    {
        var chapter = pack.Chapters[index];
        var cards = chapter.Cards.ToList();
        int position = cards.FindIndex(c => c.Id == card.Id);
        if (position < 0) cards.Add(card);
        else cards[position] = card;
        var guide = pack.Guide;
        var path = (guide.MainPath ?? []).Where(id => id != card.Id).ToList();
        if (route > 0) path.Insert(Math.Min(path.Count, route - 1), card.Id);
        var original = guide.Lessons.FirstOrDefault(l => l.Cards!.Contains(card.Id));
        var lessons = guide.Lessons;
        if (original != lesson)
        {
            lessons = Without(lessons, [card.Id]);
            if (lesson != new Reading("", ""))
                lessons = [.. lessons, lesson with { Cards = [card.Id] }];
        }
        return (pack.SetChapter(index, chapter with { Cards = cards.ToArray() }) with
        {
            Guide = guide with { Lessons = lessons, MainPath = path.ToArray() }
        }).UpdateCoverage();
    }

    private static QuestPack UpdateCoverage(this QuestPack pack)
    {
        if (pack.Coverage == null) return pack;
        var links = pack.Chapters.SelectMany(ch => ch.Cards)
            .SelectMany(c => c.Mods.Select(mod => (mod, c.Id))).ToLookup(x => x.mod, x => x.Id);
        return pack with { Coverage = pack.Coverage.Select(n => n with { Cards = links[n.ModId].ToArray() }).ToArray() };
    }

    public static QuestPack Delete(this QuestPack pack, int index, string? cardId)
    {
        var chapter = pack.Chapters[index];
        if (cardId == null ? pack.Chapters.Length <= 1 : chapter.Cards.Length <= 1)
            throw new InvalidDataException("edit-last");
        var removed = chapter.Cards.Where(c => cardId == null || c.Id == cardId).ToDictionary(c => c.Id);
        var ids = removed.Keys.ToHashSet();
        TechnologyNode Reparent(TechnologyNode card)
        {
            if (card.Event == "all" && card.Codes.Any(ids.Contains))
                throw new InvalidDataException("edit-required|" + card.Id);
            var parent = card.Parent;
            while (removed.TryGetValue(parent, out var previous)) parent = previous.Parent;
            return card with { Parent = parent };
        }
        var chapters = pack.Chapters.Where((_, i) => cardId != null || i != index)
            .Select(ch => ch with { Cards = ch.Cards.Where(c => !ids.Contains(c.Id)).Select(Reparent).ToArray() }).ToArray();
        var guide = pack.Guide;
        return (pack with
        {
            Chapters = chapters,
            IntroductionIcon = pack.IntroductionIcon is { } icon && ids.Contains(icon) ? null : pack.IntroductionIcon,
            Guide = guide with
            {
                MainPath = guide.MainPath?.Where(id => !ids.Contains(id)).ToArray(),
                Lessons = Without(guide.Lessons, ids),
                Videos = guide.Videos?.Where(v => !ids.Contains(v.Key)).ToDictionary()
            }
        }).UpdateCoverage();
    }
}
