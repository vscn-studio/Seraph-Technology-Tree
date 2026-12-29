using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using static VssttMod.TreeViewport;

namespace VssttMod;

// Native menu cells and inventory frames sit above the cached branch lines.
internal sealed class TechnologyCanvas : GuiElement
{
    private readonly TreeScrollLayer lines;
    private readonly Dictionary<string, GuiElementMainMenuCell> cells = [];
    private readonly TreeViewport view;
    private readonly QuestItems items;
    private readonly double fit;
    private const int Indent = 62, SlotSize = 46, RightMargin = 9;
    internal const double TextWidth = CardW - Indent - RightMargin;
    private int slot;

    public TechnologyCanvas(ICoreClientAPI api, ElementBounds bounds, double fit, Chapter stage, TreeViewport view,
        QuestItems items, System.Func<TechnologyNode, string> caption, System.Func<string, bool> done) : base(api, bounds)
    {
        this.view = view;
        this.items = items;
        this.fit = fit;
        double scale = fit * RuntimeEnv.GUIScale;
        lines = new TreeScrollLayer(api, bounds, scale, () => (view.X, view.Y, view.CanvasWidth, view.CanvasHeight),
            ctx => DrawBranches(ctx, stage, view, done));
        foreach (var card in stage.Cards)
        {
            var b = ElementBounds.Fixed(0, 0, (CardW - 2 * Indent) * fit, CardH * fit).WithParent(bounds);
            b.fixedPaddingX = Indent * fit;
            var entry = CardText(card.Title, caption(card), fit);
            cells[card.Id] = new GuiElementMainMenuCell(api, entry, b)
            {
                ShowModifyIcons = false, MainTextWidthSub = -(Indent - RightMargin) * scale, InsideClipBounds = bounds
            };
        }
    }

    internal static SavegameCellEntry CardText(string title, string goal, double fit)
    {
        double scale = fit * RuntimeEnv.GUIScale;
        double width = TextWidth * scale - 3;
        var heading = CairoFont.WhiteSmallText().WithFontSize((float)(16 * fit)).WithWeight(FontWeight.Bold);
        var detail = CairoFont.WhiteSmallText().WithFontSize((float)(13 * fit));
        detail.Color[3] *= .85;
        var text = new TextDrawUtil();
        string Shorten(CairoFont font, string value)
        {
            int n = value.Length;
            while (n > 0 && font.GetTextExtents(value[..n] + "…").XAdvance >= width) n--;
            return value[..n].TrimEnd() + "…";
        }
        if (heading.GetTextExtents(title).XAdvance >= width)
            heading.WithFontSize((float)(14 * fit));
        if (heading.GetTextExtents(title).XAdvance >= width) title = Shorten(heading, title);
        var lines = text.Lineize(detail, goal, width, EnumLinebreakBehavior.AfterWord);
        if (lines.Length > 2) goal = lines[0].Text.TrimEnd() + "\n" + Shorten(detail, lines[1].Text.TrimEnd());
        else if (lines.Length == 2 && lines[1].Text.Length <= 2 && Lang.CurrentLocale.StartsWith("zh"))
        {
            // Avoid leaving a single character at the end of a short Chinese objective.
            int split = (goal.Length + 1) / 2;
            int pause = goal.IndexOfAny(['、', '，', '。']);
            if (pause >= 0 && Math.Abs(split - pause - 1) <= 2) split = pause + 1;
            if (detail.GetTextExtents(goal[..split]).XAdvance < width && detail.GetTextExtents(goal[split..]).XAdvance < width)
                goal = goal.Insert(split, "\n");
        }
        double gap = 3 * scale;
        double height = text.GetLineHeight(heading) + gap + 2 + Math.Min(2, lines.Length) * text.GetLineHeight(detail);
        return new SavegameCellEntry
        {
            Title = title, TitleFont = heading, DetailText = goal, DetailTextFont = detail,
            LeftOffY = (float)Math.Max(4 * fit, (CardH * scale - height) / (2 * RuntimeEnv.GUIScale)),
            DetailTextOffY = gap
        };
    }

    public override void ComposeElements(Context ctx, ImageSurface surface)
    {
        Bounds.CalcWorldBounds();
        if (slot != 0) return;
        double size = scaled(GuiElementPassiveItemSlot.unscaledSlotSize);
        slot = GuiElementItemSlotGridBase.DrawSlotBackground(api, size, size,
            GuiStyle.DialogSlotBackColor, GuiStyle.DialogSlotFrontColor, null);
    }

    private static void DrawBranches(Context ctx, Chapter stage, TreeViewport view, System.Func<string, bool> done)
    {
        var ids = stage.Cards.Select(c => c.Id).ToHashSet();
        foreach (var card in stage.Cards.OrderBy(c => done(c.Id)))
        {
            if (!ids.Contains(card.Parent)) continue;
            var (x, y) = view.Point(card.Parent);
            var (cx, cy) = view.Point(card.Id);
            double joint = x + (CardW + PitchX) / 2;
            var color = done(card.Id) ? GuiStyle.ActiveButtonTextColor : GuiStyle.DialogHighlightColor;
            ctx.SetSourceRGB(color[0], color[1], color[2]);
            ctx.LineWidth = 2.5;
            ctx.MoveTo(x + CardW - 1, y + CardH / 2);
            ctx.LineTo(joint, y + CardH / 2);
            ctx.LineTo(joint, cy + CardH / 2);
            ctx.LineTo(cx + 1, cy + CardH / 2);
            ctx.Stroke();
        }
        var gold = GuiStyle.ActiveButtonTextColor;
        ctx.SetSourceRGB(gold[0], gold[1], gold[2]);
        ctx.LineWidth = 2.5;
        foreach (var card in stage.Cards.Where(c => done(c.Id)))
        {
            var (x, y) = view.Point(card.Id);
            GuiElement.RoundRectangle(ctx, x - 1, y - 1, CardW + 2, CardH + 2, GuiStyle.ElementBGRadius);
            ctx.Stroke();
        }
    }

    public override void RenderInteractiveElements(float dt)
    {
        lines.RenderInteractiveElements(dt);
        double scale = fit * RuntimeEnv.GUIScale;
        api.Render.PushScissor(Bounds, true);
        try
        {
            foreach (var (id, cell) in cells)
            {
                var (x, y) = view.Point(id);
                x -= view.X;
                y -= view.Y;
                if (x + CardW <= 0 || x >= view.Width || y + CardH <= 0 || y >= view.Height) continue;
                cell.Bounds.fixedX = x * fit;
                cell.Bounds.fixedY = y * fit;
                cell.Bounds.CalcWorldBounds();
                cell.OnRenderInteractiveElements(api, dt);
                double left = (x + 8) * scale, top = (y + (CardH - SlotSize) / 2) * scale;
                double size = SlotSize * scale;
                Render2DTexture(slot, Bounds.renderX + left, Bounds.renderY + top, size, size);
                items.Render(Bounds, id, left + size / 2, top + size / 2, (SlotSize - 4) * scale, dt);
            }
        }
        finally { api.Render.PopScissor(); }
    }

    public override void Dispose()
    {
        foreach (var cell in cells.Values) cell.Dispose();
        lines.Dispose();
        if (slot != 0) api.Render.GLDeleteTexture(slot);
        slot = 0;
        base.Dispose();
    }
}
