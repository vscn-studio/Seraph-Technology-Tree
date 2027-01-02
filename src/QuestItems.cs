using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace VssttMod;

// Preserves original registry order while indexing exact, prefix, and wildcard-domain lookups.
internal sealed class AssetIndex<T> where T : class
{
    private readonly T[] items;
    private readonly AssetLocation[] codes;
    private readonly Dictionary<string, DomainBucket> domains;
    private DomainBucket? all;
    private readonly bool buildRangeMin;

    private sealed class DomainBucket(int[] order)
    {
        public readonly int[] Order = order;
        public Dictionary<string, int>? FirstExact;
        public Dictionary<string, List<int>>? AllExact;
        public string[]? SortedPaths;
        public int[]? SortedOrder;
        public int[]? SegTree;
    }

    public AssetIndex(IEnumerable<T> source, System.Func<T, AssetLocation> code, bool buildRangeMin)
    {
        this.buildRangeMin = buildRangeMin;
        var itemList = new List<T>();
        var codeList = new List<AssetLocation>();
        var grouped = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var item in source)
        {
            var loc = code(item);
            int idx = itemList.Count;
            itemList.Add(item);
            codeList.Add(loc);
            if (!grouped.TryGetValue(loc.Domain, out var list))
                grouped.Add(loc.Domain, list = []);
            list.Add(idx);
        }
        items = itemList.ToArray();
        codes = codeList.ToArray();
        domains = new Dictionary<string, DomainBucket>(grouped.Count, StringComparer.Ordinal);
        foreach (var (domain, list) in grouped)
            domains.Add(domain, new DomainBucket(list.ToArray()));
    }

    private DomainBucket AllBucket()
    {
        if (all != null) return all;
        var order = new int[items.Length];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        return all = new DomainBucket(order);
    }

    private Dictionary<string, int> GetFirstExact(DomainBucket bucket)
    {
        if (bucket.FirstExact != null) return bucket.FirstExact;
        var map = new Dictionary<string, int>(bucket.Order.Length, StringComparer.OrdinalIgnoreCase);
        foreach (int idx in bucket.Order)
            map.TryAdd(codes[idx].Path, idx);
        return bucket.FirstExact = map;
    }

    private Dictionary<string, List<int>> GetAllExact(DomainBucket bucket)
    {
        if (bucket.AllExact != null) return bucket.AllExact;
        var map = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (int idx in bucket.Order)
        {
            string path = codes[idx].Path;
            if (!map.TryGetValue(path, out var list)) map.Add(path, list = []);
            list.Add(idx);
        }
        return bucket.AllExact = map;
    }

    private void EnsureSorted(DomainBucket bucket)
    {
        if (bucket.SortedPaths != null) return;
        int n = bucket.Order.Length;
        var paths = new string[n];
        var order = (int[])bucket.Order.Clone();
        for (int i = 0; i < n; i++) paths[i] = codes[order[i]].Path;
        Array.Sort(paths, order, StringComparer.OrdinalIgnoreCase);
        bucket.SortedPaths = paths;
        bucket.SortedOrder = order;
        if (!buildRangeMin) return;
        var tree = new int[n * 2];
        Array.Copy(order, 0, tree, n, n);
        for (int i = n - 1; i > 0; i--)
            tree[i] = Math.Min(tree[i << 1], tree[(i << 1) | 1]);
        bucket.SegTree = tree;
    }

    private static bool IsAllWildcard(string path, int from)
    {
        for (int i = from; i < path.Length; i++)
            if (path[i] != '*') return false;
        return true;
    }

    private static (int Lo, int Hi) PrefixRange(string[] sortedPaths, string prefix)
    {
        int l = 0, r = sortedPaths.Length;
        while (l < r)
        {
            int mid = (l + r) >>> 1;
            if (string.Compare(sortedPaths[mid], prefix, StringComparison.OrdinalIgnoreCase) < 0) l = mid + 1;
            else r = mid;
        }
        int lo = l;
        r = sortedPaths.Length;
        while (l < r)
        {
            int mid = (l + r) >>> 1;
            if (sortedPaths[mid].StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) l = mid + 1;
            else r = mid;
        }
        return (lo, l);
    }

    private static int RangeMin(int[] tree, int n, int l, int r)
    {
        int best = int.MaxValue;
        for (l += n, r += n; l < r; l >>= 1, r >>= 1)
        {
            if ((l & 1) != 0) best = Math.Min(best, tree[l++]);
            if ((r & 1) != 0) best = Math.Min(best, tree[--r]);
        }
        return best;
    }

    public T? FindFirst(AssetLocation pattern)
    {
        if (items.Length == 0 || string.IsNullOrEmpty(pattern.Path)) return null;
        string path = pattern.Path;
        if (pattern.Domain == "*" && path[0] == '*' && IsAllWildcard(path, 0)) return items[0];
        DomainBucket bucket;
        if (pattern.Domain == "*") bucket = AllBucket();
        else if (!domains.TryGetValue(pattern.Domain, out bucket!)) return null;

        if (path[0] == '@')
        {
            foreach (int idx in bucket.Order)
                if (WildcardUtil.Match(path, codes[idx].Path)) return items[idx];
            return null;
        }
        int star = path.IndexOf('*');
        if (star < 0)
            return GetFirstExact(bucket).TryGetValue(path, out int idx) ? items[idx] : null;
        bool trailingOnly = IsAllWildcard(path, star);
        if (star == 0)
        {
            if (trailingOnly) return items[bucket.Order[0]];
            foreach (int idx in bucket.Order)
                if (WildcardUtil.Match(path, codes[idx].Path)) return items[idx];
            return null;
        }
        EnsureSorted(bucket);
        var (lo, hi) = PrefixRange(bucket.SortedPaths!, path[..star]);
        if (lo >= hi) return null;
        if (trailingOnly)
            return items[RangeMin(bucket.SegTree!, bucket.SortedOrder!.Length, lo, hi)];
        int best = int.MaxValue;
        var sortedPaths = bucket.SortedPaths!;
        var sortedOrder = bucket.SortedOrder!;
        for (int i = lo; i < hi; i++)
        {
            int idx = sortedOrder[i];
            if (idx < best && WildcardUtil.Match(path, sortedPaths[i])) best = idx;
        }
        return best == int.MaxValue ? null : items[best];
    }

    public void CollectMatches(AssetLocation pattern, List<T> output)
    {
        if (items.Length == 0 || string.IsNullOrEmpty(pattern.Path)) return;
        string path = pattern.Path;
        if (pattern.Domain == "*" && path[0] == '*' && IsAllWildcard(path, 0))
        {
            output.AddRange(items);
            return;
        }
        DomainBucket bucket;
        if (pattern.Domain == "*") bucket = AllBucket();
        else if (!domains.TryGetValue(pattern.Domain, out bucket!)) return;

        if (path[0] == '@')
        {
            foreach (int idx in bucket.Order)
                if (WildcardUtil.Match(path, codes[idx].Path)) output.Add(items[idx]);
            return;
        }
        int star = path.IndexOf('*');
        if (star < 0)
        {
            if (GetAllExact(bucket).TryGetValue(path, out var list))
                foreach (int idx in list) output.Add(items[idx]);
            return;
        }
        bool trailingOnly = IsAllWildcard(path, star);
        if (star == 0)
        {
            if (trailingOnly)
                foreach (int idx in bucket.Order) output.Add(items[idx]);
            else
                foreach (int idx in bucket.Order)
                    if (WildcardUtil.Match(path, codes[idx].Path)) output.Add(items[idx]);
            return;
        }
        EnsureSorted(bucket);
        var (lo, hi) = PrefixRange(bucket.SortedPaths!, path[..star]);
        if (lo >= hi) return;
        if (hi - lo >= bucket.Order.Length / 2)
        {
            string prefix = path[..star];
            foreach (int idx in bucket.Order)
            {
                string candidate = codes[idx].Path;
                if (candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    (trailingOnly || WildcardUtil.Match(path, candidate)))
                    output.Add(items[idx]);
            }
            return;
        }
        var matched = new List<int>(hi - lo);
        var sortedPaths = bucket.SortedPaths!;
        var sortedOrder = bucket.SortedOrder!;
        for (int i = lo; i < hi; i++)
            if (trailingOnly || WildcardUtil.Match(path, sortedPaths[i])) matched.Add(sortedOrder[i]);
        matched.Sort();
        foreach (int idx in matched) output.Add(items[idx]);
    }
}

// Per-world slots only. Prefer the same stacks (including attributes) that the handbook displays.
internal sealed class QuestItems(ICoreClientAPI api, Catalog catalog)
{
    private readonly Dictionary<string, DummySlot?> slots = [];
    private ItemStack[]? handbookSource;
    private AssetIndex<ItemStack>? handbook;
    private IList<Block>? blocksSource;
    private int blocksCount;
    private AssetIndex<Block>? blocks;

    private AssetIndex<ItemStack> Handbook()
    {
        var raw = ObjectCacheUtil.TryGet<ItemStack[]>(api, "handbookallstacks");
        if (handbook == null || !ReferenceEquals(raw, handbookSource))
        {
            if (handbook != null) slots.Clear();
            handbookSource = raw;
            handbook = new AssetIndex<ItemStack>(
                (raw ?? []).Where(s => s?.Collectible?.Code != null && !s.Collectible.IsMissing),
                s => s.Collectible.Code,
                buildRangeMin: true);
        }
        return handbook;
    }

    private AssetIndex<Block> Blocks()
    {
        var raw = api.World.Blocks;
        if (blocks == null || !ReferenceEquals(raw, blocksSource) || raw.Count != blocksCount)
        {
            if (blocks != null) slots.Clear();
            blocksSource = raw;
            blocksCount = raw.Count;
            blocks = new AssetIndex<Block>(
                raw.Where(b => b?.Code != null && !b.IsMissing),
                b => b.Code,
                buildRangeMin: true);
        }
        return blocks;
    }

    public void Clear()
    {
        slots.Clear();
        handbookSource = null;
        handbook = null;
        blocksSource = null;
        blocksCount = 0;
        blocks = null;
    }

    public DummySlot? Get(string id)
    {
        var stacks = Handbook();
        if (slots.TryGetValue(id, out var slot)) return slot;
        var card = catalog.Cards[id];
        if ((card.Icon ?? (card.Event == "read" ? "game:book-normal-darkbeige" : null)) is string code)
        {
            var key = new AssetLocation(code);
            var item = (CollectibleObject?)api.World.GetItem(key) ?? api.World.GetBlock(key);
            if (item != null && !item.IsMissing) return slots[id] = new DummySlot(new ItemStack(item));
        }
        if (card.Event == "all")
            return slots[id] = card.Codes.Select(Get).FirstOrDefault(s => s != null);
        if (card.Codes.Length == 0) return slots[id] = null;
        foreach (var pattern in card.Codes)
        {
            var stack = stacks.FindFirst(new AssetLocation(pattern));
            if (stack != null) return slots[id] = new DummySlot(stack.Clone());
        }
        var worldBlocks = Blocks();
        foreach (var pattern in card.Codes)
        {
            var block = worldBlocks.FindFirst(new AssetLocation(pattern));
            if (block != null) return slots[id] = new DummySlot(new ItemStack(block));
        }
        return slots[id] = null;
    }

    private readonly ElementBounds clip = ElementBounds.Fixed(0, 0, 1, 1);

    // Positions and slot width are physical pixels relative to the containing viewport.
    public void Render(ElementBounds viewport, string id, double x, double y, double width, float dt,
        bool rotate = false, CollectibleObject? item = null)
    {
        if (width < 1) return;
        double scale = Vintagestory.API.Config.RuntimeEnv.GUIScale;
        clip.ParentBounds = viewport;
        clip.fixedX = (x - width / 2) / scale;
        clip.fixedY = (y - width / 2) / scale;
        clip.fixedWidth = clip.fixedHeight = width / scale;
        clip.CalcWorldBounds();
        api.Render.PushScissor(clip, true);
        try
        {
            // Registry codes contain ':' and cannot collide with task IDs.
            if (item != null && !slots.ContainsKey(id)) slots[id] = new DummySlot(new ItemStack(item));
            if (Get(id) is { } slot)
            {
                float size = (float)(width * GuiElementPassiveItemSlot.unscaledItemSize / GuiElementPassiveItemSlot.unscaledSlotSize);
                api.Render.RenderItemstackToGui(slot, viewport.renderX + x, viewport.renderY + y, 450, size, -1, dt, true, rotate, false);
            }
        }
        catch (Exception e)
        {
            slots[id] = null;
            api.Logger.Warning("[vssttmod] Cannot render {0}: {1}", id, e.Message);
        }
        finally { api.Render.PopScissor(); }
    }
}
