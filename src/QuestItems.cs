using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace VssttMod;

// Per-world slots only. Prefer the same stacks (including attributes) that the handbook displays.
internal sealed class QuestItems(ICoreClientAPI api, Catalog catalog)
{
    private readonly Dictionary<string, DummySlot?> slots = [];
    private ILookup<string, ItemStack>? handbook;
    private ILookup<string, Block>? blocks;

    public DummySlot? Get(string id)
    {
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
        handbook ??= (ObjectCacheUtil.TryGet<ItemStack[]>(api, "handbookallstacks") ?? [])
            .Where(s => s?.Collectible?.Code != null && !s.Collectible.IsMissing)
            .ToLookup(s => s.Collectible.Code.Domain);
        foreach (var pattern in card.Codes)
        {
            var key = new AssetLocation(pattern);
            var entries = key.Domain.Contains('*') ? handbook.SelectMany(g => g) : handbook[key.Domain];
            var stack = entries.FirstOrDefault(s => WildcardUtil.Match(key, s.Collectible.Code));
            if (stack != null) return slots[id] = new DummySlot(stack.Clone());
        }
        blocks ??= api.World.Blocks.Where(b => b?.Code != null && !b.IsMissing).ToLookup(b => b.Code.Domain);
        foreach (var pattern in card.Codes)
        {
            var key = new AssetLocation(pattern);
            var entries = key.Domain.Contains('*') ? blocks.SelectMany(g => g) : blocks[key.Domain];
            var block = entries.FirstOrDefault(b => WildcardUtil.Match(key, b.Code));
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
