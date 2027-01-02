using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VssttMod;

// A task or the single pack introduction occupies its own window. Closing it
// returns to the same branch, including its scroll position.
internal sealed partial class QuestPageDialog(ICoreClientAPI api, TechnologyTreeDialog tree, QuestBook book,
    Catalog catalog, QuestItems items) : QuestWindow(api)
{
    private TechnologyNode? card;
    internal string? TaskId => card?.Id;
    private GuiElementRichtext text = null!;
    private ElementBounds viewport = null!;
    private QuestPreview? preview;
    private double offset;
    private int step;
    private bool paused, enlarged;
    internal bool Commands { get; private set; }
    public override bool OnEscapePressed()
    {
        if (tree.EscapeHandled || tree.Covered || tree.ChatFocused) return false;
        tree.EscapeHandled = true;
        return TryClose();
    }
    private bool turning;
    private int lastX, lastY;
    private float yaw, pitch;
    public override double DrawOrder => .09;
    public override double InputOrder => .4;
    public override bool ShouldReceiveMouseEvents() => !tree.Covered && IsOpened();
    public override bool ShouldReceiveKeyboardEvents() => !tree.Covered && Focused;

    public void Show(TechnologyNode? target, bool commands = false)
    {
        preview = null;
        card = target;
        recipes = recipeIndex.For(card);
        products = recipeIndex.Products(recipes);
        updateCommandList = null;
        showRecipe = recipes.Length > 0 && card?.Plan == null;
        Commands = commands;
        if (commands) OpenCommands();
        paused = enlarged = false;
        offset = 0;
        yaw = -.58f;
        pitch = .5f;
        step = card?.Plan?.Stages.Length - 1 ?? 0;
        if (!IsOpened()) TryOpen();
        else
        {
            dirty = true;
            capi.Gui.RequestFocus(this);
        }
    }

    public void Refresh() => dirty = true;

    // The native word wrapper can clip long, unspaced Chinese phrases following a link.
    private sealed class WrappingText : RichTextComponent
    {
        public WrappingText(ICoreClientAPI api, RichTextComponent original)
            : base(api, original.DisplayText, original.Font)
        {
            linebreak = EnumLinebreakBehavior.AfterCharacter;
            PaddingLeft = original.PaddingLeft;
            PaddingRight = original.PaddingRight;
        }
    }

    private RichTextComponentBase[] Body(string body, CairoFont font)
    {
        var parts = VtmlUtil.Richtextify(capi, body, font, Follow);
        if (Commands || Lang.CurrentLocale.StartsWith("zh"))
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].GetType() == typeof(RichTextComponent) && parts[i] is RichTextComponent part &&
                    (part.DisplayText.Any(c => c >= 0x3400) || Commands && part.DisplayText.Length > 45))
                    parts[i] = new WrappingText(capi, part);
        return parts;
    }

    protected override void Compose()
    {
        turning = false;
        productScroll = null;
        productPanel = null;
        float angle = preview?.Angle ?? 0;
        preview = null;
        double w = QuestWindowLayout.Tree, h = layout.Height;
        var root = layout.Root(false);
        var gui = capi.Gui.CreateCompo("vssttmod-page", root)
            .AddShadedDialogBG(ElementBounds.Fixed(0, 0, root.fixedWidth, root.fixedHeight));
        updateCommandList = null;
        pressedFilter = null;
        string title = card?.Title ?? Lang.Get(Commands ? "vssttmod:commands" : "vssttmod:introduction");
        if (Commands && selectedCommand == null) CommandFilters(gui, root.fixedWidth, title);
        else BookTitle(gui, title, !Commands && tree.CanEdit ? tree.BeginEdit : null);
        if (Commands)
        {
            ComposeCommands(gui, w, h);
            return;
        }
        bool guide = capi.ModLoader.IsModEnabled("seraphguidepackage");
        if (card == null)
        {
            ComposeBody(gui, book.Page(catalog, null, tree.Status, guide), 6, 4, h-8);
            return;
        }

        var plan = card.Plan;
        if (!enlarged)
            gui.AddStaticText(card.Goal, Font(19), Box(6, 2, w-192, 51))
                .AddStaticText(tree.Status(card), Font(17), EnumTextOrientation.Right, Box(w-179, 4, 172, 48));
        if (card.Event == "read" && plan == null && recipes.Length == 0)
        {
            var nextPage = tree.Next(card.Id);
            if (nextPage != null)
                Button(gui, "suggest", Fit(T("suggest") + "   " + catalog.Cards[nextPage].Title, Font(16), 320),
                    w-348, h-41, 344, () => tree.OpenAt(book.Chapters[nextPage], nextPage));
            Button(gui, "return", T("return-tree"), 4, h-41, 160, () => TryClose());
            if (book.HasVideo(card)) Button(gui, "video", book.VideoLabel(card), 176, h-41, 160,
                () => capi.Gui.OpenLink(book.Video(card)));
            double start = AddMaterials(gui, 6, 55, w-48) ? 107 : 55;
            ComposeBody(gui, book.Page(catalog, card, tree.Status, guide), 6, start, h-52);
            return;
        }
        double split = Math.Round(.395 * w), y = enlarged ? 5 : 55, stepsY = h - 91;
        double size = stepsY - y - 18;
        double width = (enlarged ? w : split) - 16;
        if (plan == null && !showRecipe) size += 50;
        productPanel = Box(4, y, width + 8, size + 8);
        gui.AddInset(productPanel, 3, .85f);
        if (showRecipe) showRecipe = AddRecipe(gui, width, y, size);
        if (!showRecipe)
        {
            preview = new QuestPreview(capi, Box(8, y+4, width, size), items, card.Id, plan, step, yaw, pitch)
                { Paused = paused, Angle = angle };
            gui.AddInteractiveElement(preview, "preview");
        }
        if (plan != null && !showRecipe)
        {
            void ChangeStage(int direction)
            {
                step = (step + direction + plan.Stages.Length) % plan.Stages.Length;
                dirty = true;
            }
            Button(gui, "previous", "<", 4, stepsY, 36, () => ChangeStage(-1));
            Button(gui, "next", ">", width-24, stepsY, 36, () => ChangeStage(1));
            PreviewCaption(gui, $"{step+1}/{plan.Stages.Length}  {plan.Stages[step].Caption}", stepsY, width);
        }
        double controlsY = h - 41;
        var buttons = new List<(string Key,string Label,Action Click)>();
        if (!enlarged)
        {
            buttons.Add(("lookup", T("lookup"), () => Follow(new LinkTextComponent("lookup://item"))));
            if (book.HasVideo(card)) buttons.Add(("video", book.VideoLabel(card), () => capi.Gui.OpenLink(book.Video(card))));
            if (recipes.Length > 0)
                buttons.Add(("toggle-recipe", T(showRecipe ? "model" : "recipe"), () => { showRecipe = !showRecipe; dirty = true; }));
        }
        if (plan != null && !showRecipe)
        {
            buttons.Add(("size", T(enlarged ? "shrink" : "enlarge"), () => { enlarged = !enlarged; dirty = true; }));
            if (plan.Stages[step].Moving)
                buttons.Add(("pause", T(paused ? "play" : "pause"), () => { paused = !paused; dirty = true; }));
        }
        double scale = layout.Fit * RuntimeEnv.GUIScale;
        double x = 4;
        var font = Font(16);
        foreach (var button in buttons)
        {
            double buttonWidth = Math.Max(70, Math.Ceiling(font.GetTextExtents(button.Label).XAdvance / scale) + 26);
            Button(gui, button.Key, button.Label, x, controlsY, buttonWidth, button.Click);
            x += buttonWidth + 8;
        }
        if (enlarged)
        {
            SingleComposer = gui.Compose();
            return;
        }
        string? next = tree.Next(card.Id);
        string label = next == null ? T("return-tree") : T("suggest") + "   " + catalog.Cards[next].Title;
        double navWidth = Math.Min(w-x-4, Math.Min(300, font.GetTextExtents(label).XAdvance / scale + 30));
        Button(gui, next == null ? "return" : "suggest", Fit(label, font, navWidth-20),
            w-navWidth-4, controlsY, navWidth, () =>
            {
                if (next == null) TryClose();
                else tree.OpenAt(book.Chapters[next], next);
            });

        if (AddMaterials(gui, split+8, y, w-split-48)) y += 52;
        ComposeBody(gui, book.Page(catalog, card, tree.Status, guide), split+8, y, controlsY-11);
    }

    private void PreviewCaption(GuiComposer gui, string caption, double y, double width)
    {
        // Both arrows and the next row of controls keep their own hit areas.
        var util = new TextDrawUtil();
        double scale = layout.Fit * RuntimeEnv.GUIScale;
        double maxWidth = (width-72)*scale - 2;
        int size = enlarged ? 18 : 15;
        var font = Font(size);
        while (size > 12 && util.GetQuantityTextLines(font, caption, maxWidth) > 2)
            font = Font(--size);
        double height = util.GetMultilineTextHeight(font, caption, maxWidth) / scale;
        gui.AddStaticText(caption, font, EnumTextOrientation.Center,
            Box(44, y + Math.Max(-4, (34-height)/2), width-72, 44));
    }

    private static string T(string key) => Lang.Get("vssttmod:" + key);

    private void Button(GuiComposer gui, string key, string label, double x, double y, double width,
        Action click, bool enabled = true, bool selected = false)
    {
        var font = Font(16);
        var button = new GuiElementTextButton(capi, label, font, font.Clone(), () =>
        {
            if (enabled) click();
            return true;
        }, Box(x, y, width, 34)) { Enabled = enabled };
        button.SetActive(selected);
        gui.AddInteractiveElement(button, key);
    }

    private void ComposeBody(GuiComposer gui, string body, double x, double y, double bottom)
    {
        double w = QuestWindowLayout.Tree;
        viewport = Box(x, y, w - x - 36, bottom - y);
        gui.AddInset(viewport, 3, .85f).BeginClip(viewport)
            .AddRichtext(Body(body, Font(18)), ElementBounds.Fixed(12 * layout.Fit, 0, (w - x - 62) * layout.Fit, 1), "body")
            .EndClip();
        var bar = new GuiElementScrollbar(capi, Scroll, Box(w-28, y - 2, 20, bottom - y + 4));
        gui.AddInteractiveElement(bar, "scroll");
        double wanted = offset * RuntimeEnv.GUIScale * layout.Fit;
        SingleComposer = gui.Compose();
        productScroll?.SetHeights(productVisible, productTotal);
        text = SingleComposer.GetRichtext("body");
        float height = (float)viewport.InnerHeight;
        float total = Math.Max(height, (float)(text.TotalHeight + 24 * RuntimeEnv.GUIScale * layout.Fit));
        bar.SetHeights(height, total);
        // Native CurrentYPosition divides by zero when the full handle fits
        // and its rounded height is a fraction shorter than its track.
        if (total > height) bar.CurrentYPosition = (float)Math.Clamp(wanted, 0, total - height);
        Scroll(total > height ? bar.CurrentYPosition : 0);
    }

    private void Scroll(float pixels)
    {
        offset = pixels / RuntimeEnv.GUIScale / layout.Fit;
        text.Bounds.fixedY = (10 - offset) * layout.Fit;
        text.Bounds.CalcWorldBounds();
    }

    private void Follow(LinkTextComponent link)
    {
        var href = link.Href;
        capi.Event.EnqueueMainThreadTask(() =>
        {
            if (!IsOpened()) return;
            if (TechnologyLinks.Resolve(catalog, href) is { } target)
            {
                tree.OpenAt(target.Chapter, target.Id);
                return;
            }
            if (href == book.Video(card) || QuestBook.Sites.Any(site => href == "https://" + site))
            {
                capi.Gui.OpenLink(href);
                return;
            }
            if (href == "lookup://item" && card != null)
            {
                string? name = null;
                try { name = items.Get(card.Id)?.Itemstack?.GetName(); }
                catch (Exception e) { capi.Logger.Debug("[vssttmod] No item name for {0}: {1}", card.Id, e.Message); }
                href = "handbooksearch://" + (string.IsNullOrWhiteSpace(name) ? card.Title : name);
            }
            var protocol = href.Split(':')[0];
            if (protocol is not ("handbook" or "handbooksearch") ||
                !capi.LinkProtocols.TryGetValue(protocol, out var handler)) return;
            handler(new LinkTextComponent(href));
            tree.WatchOverlay();
        }, "vssttmod-task-link");
    }

    public override void OnMouseDown(MouseEvent args)
    {
        // Title bar dragging must not consume the filter buttons.
        if (!args.Handled && args.Button == EnumMouseButton.Left && updateCommandList != null)
        {
            for (int i = 0; i < Categories.Length; i++)
            {
                var filter = SingleComposer.GetToggleButton("cat-" + i);
                if (!filter.IsPositionInside(args.X, args.Y)) continue;
                pressedFilter = filter;
                filter.OnMouseDownOnElement(capi, args);
                args.Handled = true;
                return;
            }
        }
        if (!args.Handled && args.Button == EnumMouseButton.Left &&
            preview?.Bounds.PointInside(args.X, args.Y) == true)
        {
            if (preview.HasStructure)
            {
                turning = true;
                lastX = args.X;
                lastY = args.Y;
            }
            else Follow(new LinkTextComponent("lookup://item"));
            args.Handled = true;
            return;
        }
        base.OnMouseDown(args);
    }

    public override void OnMouseMove(MouseEvent args)
    {
        if (turning && preview != null)
        {
            preview.Yaw = yaw += (args.X - lastX) * .012f;
            preview.Pitch = pitch = Math.Clamp(pitch + (args.Y - lastY) * .01f, -.3f, 1.5f);
            lastX = args.X;
            lastY = args.Y;
            args.Handled = true;
            return;
        }
        base.OnMouseMove(args);
    }

    public override void OnMouseUp(MouseEvent args)
    {
        if (pressedFilter != null)
        {
            pressedFilter.OnMouseUp(capi, args);
            pressedFilter = null;
            args.Handled = true;
            return;
        }
        if (turning && args.Button == EnumMouseButton.Left) { turning = false; args.Handled = true; return; }
        base.OnMouseUp(args);
    }
    public override void UnFocus() { turning = false; base.UnFocus(); }
    public override void OnMouseWheel(MouseWheelEventArgs args)
    {
        if (!SingleComposer.Bounds.PointInside(capi.Input.MouseX, capi.Input.MouseY)) return;
        if (productScroll == null) base.OnMouseWheel(args);
        else
        {
            var bar = productPanel!.PointInside(capi.Input.MouseX, capi.Input.MouseY)
                ? productScroll : (GuiElementScrollbar)SingleComposer.GetElement("scroll");
            bar.OnMouseWheel(capi, args);
            args.SetHandled();
        }
    }
    public override void OnGuiClosed()
    {
        preview = null;
        updateCommandList = null;
        pressedFilter = null;
        base.OnGuiClosed();
        if (tree.IsOpened()) capi.Gui.RequestFocus(tree);
    }

    public override void Dispose()
    {
        recipeIndex.Clear();
        base.Dispose();
    }
}
