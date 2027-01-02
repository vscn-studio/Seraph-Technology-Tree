using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace VssttMod;

// Match the product, not the icon. Several tasks display a tool or the
// installed form of an item rather than the output of its crafting recipe.
internal sealed class QuestRecipes(IWorldAccessor world)
{
    private List<GridRecipe>? recipesSource;
    private int recipesCount;
    private AssetIndex<GridRecipe>? index;
    private readonly Dictionary<string, GridRecipe[]> cache = [];

    internal static bool Visible(GridRecipe r) => r.Enabled && r.ShowInCreatedBy && r.Width is >=1 and <=3 &&
        r.Height is >=1 and <=3 && r.ResolvedIngredients is { Length: >0 } &&
        r.Output?.ResolvedItemStack?.Collectible is { IsMissing: false, Code: not null };

    public void Clear()
    {
        recipesSource = null;
        recipesCount = 0;
        index = null;
        cache.Clear();
    }

    public GridRecipe[] For(TechnologyNode? card)
    {
        if (card == null || (card.Recipes == null && card.Event is "all" or "read")) return [];
        if (world.GridRecipes is not { Count: > 0 } recipes)
        {
            if (recipesSource != null) Clear();
            return [];
        }
        if (!ReferenceEquals(recipes, recipesSource) || recipes.Count != recipesCount)
        {
            Clear();
            recipesSource = recipes;
            recipesCount = recipes.Count;
        }
        if (cache.TryGetValue(card.Id, out var found)) return found;
        index ??= new AssetIndex<GridRecipe>(
            recipes.Where(Visible),
            r => r.Output!.ResolvedItemStack!.Collectible.Code,
            buildRangeMin: false);
        string[] targets = card.Recipes ?? card.Codes;
        var matches = new List<GridRecipe>();
        foreach (string pattern in targets)
            index.CollectMatches(new AssetLocation(pattern), matches);
        return cache[card.Id] = matches.Count <= 1 ? matches.ToArray() : matches.Distinct().ToArray();
    }

    // The same code can have several handbook pages (attributes), and different recipes
    // for one page may yield different counts. Use the handbook's own identity rules.
    public string Page(ItemStack stack) =>
        stack.Collectible.GetCollectibleInterface<IHandBookPageCodeProvider>()?.HandbookPageCodeForStack(world, stack)
        ?? GuiHandbookItemStackPage.PageCodeForStack(stack);

    public ItemStack[] Products(GridRecipe[] recipes) => recipes
        .Select(r => r.Output!.ResolvedItemStack!)
        .DistinctBy(Page).Select(s => s.Clone()).ToArray();
}

internal sealed partial class QuestPageDialog
{
    private readonly QuestRecipes recipeIndex = new(api.World);
    private GridRecipe[] recipes = [];
    private ItemStack[] products = [];
    private bool showRecipe;
    private GuiElementScrollbar? productScroll;
    private ElementBounds? productPanel;
    private float productVisible, productTotal;

    private void Inspect(ItemStack stack)
    {
        if (stack == null) return;
        try
        {
            Follow(new LinkTextComponent("handbook://" + recipeIndex.Page(stack)));
        }
        catch (Exception ex) { capi.Logger.Debug("[vssttmod] Cannot inspect {0}: {1}", card?.Id, ex.Message); }
    }

    // Reuse a screenful of handbook slots, even when a material wildcard yields hundreds of products.
    private sealed class ProductIcon(ICoreClientAPI api, ItemStack stack, double size, Action<ItemStack> inspect)
        : SlideshowItemstackTextComponent(api, [stack], size, EnumFloat.Inline, inspect)
    {
        private bool visible = true;
        public void Bind(ItemStack? item)
        {
            visible = item != null;
            if (item != null) Itemstacks[0] = item;
            slot.Itemstack = item;
        }
        public override void RenderInteractiveElements(float dt, double x, double y, double z)
        {
            if (visible) base.RenderInteractiveElements(dt, x, y, z);
        }
    }

    private void AddProducts(GuiComposer gui, double width, double y, double height)
    {
        double fit = layout.Fit;
        PreviewCaption(gui, Lang.Get("vssttmod:products", products.Length), y+height+18, width);
        if (products.Length <= 5)
        {
            double rowHeight = Math.Min(64, (height-12)/products.Length);
            double first = y+4+(height-products.Length*rowHeight)/2;
            double iconSize = Math.Floor((rowHeight-4)*fit);
            var font = Font(17);
            for (int i = 0; i < products.Length; i++)
            {
                var product = products[i];
                var icon = new ItemstackTextComponent(capi, product, iconSize, 0, EnumFloat.Inline, Inspect);
                string name;
                try { name = product.GetName(); }
                catch { name = product.Collectible.Code.Path; }
                var label = new LinkTextComponent(capi, Fit(name, font, width-rowHeight-34), font, _ => Inspect(product))
                    { VerticalAlign = EnumVerticalAlign.Middle, PaddingLeft = 6*fit };
                gui.AddRichtext([icon, label], Box(18, first+i*rowHeight, width-20, rowHeight), "product-"+i);
            }
            return;
        }

        const int columns = 5;
        double cell = Math.Floor((width-32)*fit/columns);
        int rows = Math.Max(1, (int)((height-16)*fit/cell));
        int totalRows = (products.Length+columns-1)/columns;
        int count = Math.Min(products.Length, rows*columns);
        bool scroll = totalRows > rows;
        double x = 8 + (width-(scroll ? 26 : 0)-Math.Min(count,columns)*cell/fit)/2;
        double top = y+4+(height-Math.Min(totalRows,rows)*cell/fit)/2;
        var icons = products.Take(count).Select(s => new ProductIcon(capi, s, cell, Inspect)).ToArray();
        gui.AddRichtext(icons, Box(x, top, Math.Min(count, columns)*cell/fit+2, Math.Min(rows,totalRows)*cell/fit+1), "products");
        if (scroll)
        {
            productVisible = (float)(rows*cell*RuntimeEnv.GUIScale);
            productTotal = (float)(totalRows*cell*RuntimeEnv.GUIScale);
            productScroll = new GuiElementScrollbar(capi, pixels =>
            {
                int start = Math.Clamp((int)Math.Round(pixels/(cell*RuntimeEnv.GUIScale)),0,totalRows-rows)*columns;
                for (int i = 0; i < icons.Length; i++) icons[i].Bind(products.ElementAtOrDefault(start+i));
            }, Box(width-16, y+8, 20, height-8));
            gui.AddInteractiveElement(productScroll, "product-scroll");
        }
    }

    // Keep tooltips outside the text scissor. These are examples for the task,
    // including tools and intermediate products, not a shaped crafting recipe.
    private bool AddMaterials(GuiComposer gui, double x, double y, double width)
    {
        if (card == null || !book.Lessons.TryGetValue(card.Id, out var lesson) || lesson.Materials == null)
            return false;
        var icons = new List<RichTextComponentBase>();
        foreach (string code in lesson.Materials.Take(6))
        {
            if (showRecipe && products.Length > 1 && products.Any(s => s.Collectible.Code.ToString() == code))
                continue;
            var key = new AssetLocation(code);
            var item = (CollectibleObject?)capi.World.GetItem(key) ?? capi.World.GetBlock(key);
            if (item == null || item.IsMissing || item.Code != key) continue;
            icons.Add(new ItemstackTextComponent(capi, new ItemStack(item), Math.Floor(46 * layout.Fit),
                0, EnumFloat.Inline, Inspect));
        }
        if (icons.Count == 0) return false;
        gui.AddRichtext(icons.ToArray(), Box(x, y, width, 48), "materials");
        return true;
    }

    private bool AddRecipe(GuiComposer gui, double width, double y, double height)
    {
        if (products.Length > 1)
        {
            AddProducts(gui, width, y, height);
            return true;
        }
        string productName = "";

        // Use the same components as the survival handbook, including trait and stack counts.
        // The native output slot truncates logical sizes before calculating its clip.
        double cell = Math.Floor(Math.Min((width-65)/4.3, (height-32)/3) * layout.Fit);
        double size = cell/layout.Fit;
        try
        {
            var grid = new SlideshowGridRecipeTextComponent(capi, recipes, cell, EnumFloat.Inline, Inspect,
                ObjectCacheUtil.TryGet<ItemStack[]>(capi, "handbookallstacks"))
                { VerticalAlign = EnumVerticalAlign.Top };
            var product = products[0];
            try { productName = product.GetName(); }
            catch (Exception ex) { capi.Logger.Debug("[vssttmod] Missing recipe title: {0}", ex.Message); }
            bool dynamicOutput = true;
            ItemStack Output()
            {
                if (!dynamicOutput) return product;
                try { return grid.GenerateCurrentVisibleOutputStack() ?? product; }
                catch (Exception ex)
                {
                    dynamicOutput = false;
                    capi.Logger.Debug("[vssttmod] Showing registered output for {0}: {1}", card?.Id, ex.Message);
                    return product;
                }
            }
            var output = new SlideshowItemstackTextComponent(capi, [product], cell, EnumFloat.Inline, Inspect)
            {
                VerticalAlign = EnumVerticalAlign.Middle, ShowStackSize = true,
                overrideCurrentItemStack = Output
            };
            var equals = new RichTextComponent(capi, " = ", Font(20)) { VerticalAlign = EnumVerticalAlign.Middle };
            double x = Math.Max(12, (width-4*size-36)/2+8);
            gui.AddRichtext([grid, equals, output], Box(x, y+4+(height-3*size-25)/2, width+8-x, height), "recipe");
        }
        catch (Exception error)
        {
            capi.Logger.Debug("[vssttmod] Recipe unavailable for {0}: {1}", card?.Id, error);
            return false;
        }
        string title = T(recipes.All(r => r.Shapeless) ? "shapeless" : "recipe");
        string name = Fit(productName, Font(15), width-78);
        PreviewCaption(gui, $"{title}\n{name}", y+height+18, width);
        return true;
    }
}
