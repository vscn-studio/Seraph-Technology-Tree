using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.API.Common;

namespace VssttMod;

// The gap is measured between the outer edges, including the dialog padding.
internal readonly record struct QuestWindowLayout(double Fit, double Height, double Padding)
{
    public const double Directory = 480, Tree = 816, Gap = 12, Top = 43;
    public static QuestWindowLayout Measure(int width, int height, double scale)
    {
        double pad = GuiStyle.ElementToDialogPadding;
        double available = height / scale - 2 * pad - 64;
        double fit = Math.Clamp(Math.Min((width / scale - 4 * pad) / (Directory + Gap + Tree), available / 432), .25, 1);
        return new(fit, Math.Clamp(available / fit, 432, 576), pad);
    }

    public double Width(bool left) => (left ? Directory : Tree) * Fit + 2 * Padding;
    public double OuterHeight => Top + Height * Fit + Padding;
    public ElementBounds Root(bool left) => ElementBounds.Fixed(EnumDialogArea.CenterMiddle,
        (left ? -Tree - Gap : Directory + Gap) * Fit / 2 + (left ? -Padding : Padding), 0, Width(left), OuterHeight);
    public ElementBounds Box(double x, double y, double w, double h) =>
        ElementBounds.Fixed(Padding + x * Fit, Top + y * Fit, w * Fit, h * Fit);
    public CairoFont Font(double size) => CairoFont.WhiteSmallText().WithFontSize((float)(size * Fit));
}

internal abstract class QuestWindow(ICoreClientAPI api) : GuiDialog(api)
{
    private (int Width, int Height, float Scale) screen;
    protected QuestWindowLayout layout;
    protected bool dirty;
    public override bool PrefersUngrabbedMouse => true;
    public override bool UnregisterOnClose => true;
    public override string ToggleKeyCombinationCode => TechnologyTreeDialog.Hotkey;
    protected ElementBounds Box(double x, double y, double w, double h) => layout.Box(x, y, w, h);
    protected CairoFont Font(double size) => layout.Font(size);
    private (int, int, float) Screen => (capi.Render.FrameWidth, capi.Render.FrameHeight, RuntimeEnv.GUIScale);
    protected abstract void Compose();
    // Title buttons share the command filter row. The draggable title normally handles the press first.
    private GuiElementToggleButton? titleAction, pressedTitle;
    protected void BookTitle(GuiComposer gui, string title, Action? edit)
    {
        double width = layout.Width(false);
        var font = CairoFont.WhiteSmallText();
        double max = (width - (edit == null ? 96 : 168)) * RuntimeEnv.GUIScale;
        while (title.Length > 1 && font.GetTextExtents(title).XAdvance > max) title = title[..^1];
        gui.AddDialogTitleBar(title, () => TryClose(), font);
        if (edit == null) return;
        gui.AddToggleButton(Lang.Get("vssttmod:edit"), CairoFont.WhiteDetailText(), _ => edit(),
            ElementBounds.Fixed(width - 146, 4, 64, 22), "edit");
        titleAction = gui.GetToggleButton("edit");
    }

    public override void OnMouseDown(MouseEvent args)
    {
        if (!args.Handled && args.Button == EnumMouseButton.Left && titleAction?.IsPositionInside(args.X, args.Y) == true)
        {
            pressedTitle = titleAction;
            titleAction.OnMouseDownOnElement(capi, args);
            args.Handled = true;
            return;
        }
        base.OnMouseDown(args);
    }

    public override void OnMouseUp(MouseEvent args)
    {
        if (pressedTitle == null) { base.OnMouseUp(args); return; }
        pressedTitle.OnMouseUp(capi, args);
        pressedTitle = null;
        args.Handled = true;
    }

    protected void EditButton(GuiComposer gui, string key, double x, double y, double width, Action click,
        bool enabled = true, bool active = false, string? elementKey = null)
    {
        var font = Font(16);
        var button = new GuiElementTextButton(capi, Lang.Get("vssttmod:" + key), font, font.Clone(), () =>
        {
            if (enabled) click();
            return true;
        }, Box(x, y, width, 34)) { Enabled = enabled };
        button.SetActive(active);
        gui.AddInteractiveElement(button, elementKey ?? key);
    }

    protected string Fit(string value, CairoFont font, double width)
    {
        value = value.Replace('\n',' ').Replace('\r',' ');
        if (font.GetTextExtents(value).XAdvance <= width * layout.Fit * RuntimeEnv.GUIScale) return value;
        int lo = 0, hi = value.Length;
        while (lo+1 < hi)
        {
            int mid = (lo+hi)/2;
            if (font.GetTextExtents(value[..mid]+"…").XAdvance < width * layout.Fit * RuntimeEnv.GUIScale) lo=mid;
            else hi=mid;
        }
        return value[..lo]+"…";
    }

    private void Rebuild()
    {
        screen = Screen;
        layout = QuestWindowLayout.Measure(screen.Width, screen.Height, screen.Scale);
        dirty = false;
        pressedTitle = titleAction = null;
        ClearComposers();
        Compose();
    }

    public override void OnGuiOpened() => Rebuild();
    public override void OnRenderGUI(float dt)
    {
        if (dirty || screen != Screen) Rebuild();
        base.OnRenderGUI(dt);
    }

    public override void OnGuiClosed()
    {
        pressedTitle = titleAction = null;
        ClearComposers();
        base.OnGuiClosed();
    }
}

internal sealed class QuestDirectory(ICoreClientAPI api, TechnologyTreeDialog tree)
    : QuestWindow(api)
{
    private readonly List<ConfigItem> entries = [];
    private DirectoryList list = null!;
    private ElementBounds viewport = null!;
    private GuiElementScrollbar scrollbar = null!;
    private int expanded = -1;
    private double offset;
    private int pressed = -1, drop = -1, pressY;
    private bool dragging;

    internal void ResetList()
    {
        pressed = drop = -1;
        dragging = false;
        expanded = tree.Editing ? tree.SelectedChapter : -1;
        reveal = (tree.SelectedChapter, tree.SelectedTask);
        dirty = true;
    }
    private (int Chapter, string? Task)? reveal;
    public override double DrawOrder => .08;
    public override bool ShouldReceiveRenderEvents() => IsOpened() && !tree.ChatFocused;
    public override bool ShouldReceiveMouseEvents() => !tree.EditorOpen && !tree.Covered && !tree.ChatFocused && IsOpened();
    public override bool ShouldReceiveKeyboardEvents() => !tree.EditorOpen && !tree.Covered && Focused;
    public override bool OnEscapePressed() => !tree.EscapeHandled && !tree.Covered && !tree.ChatFocused &&
        !tree.EditorOpen && base.OnEscapePressed();

    // Keep the native hover texture and both persistent states on the same
    // row bounds, including the icon and the expand/collapse column.
    private sealed class DirectoryList(ICoreClientAPI client, List<ConfigItem> rows, CairoFont font,
        ElementBounds bounds, QuestDirectory directory)
        : GuiElementConfigList(client, rows, (_, _) => { }, font, bounds)
    {
        private LoadedTexture selected = new(client), open = new(client);

        public override void ComposeTextElements(Cairo.Context ctx, Cairo.ImageSurface surface)
        {
            base.ComposeTextElements(ctx, surface);
            using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, 4, 4);
            using var fill = new Cairo.Context(image);
            fill.Operator = Cairo.Operator.Source;
            void Shade(double[] color, double opacity, ref LoadedTexture texture)
            {
                fill.SetSourceRGBA(color[0], color[1], color[2], opacity);
                fill.Paint();
                generateTexture(image, ref texture);
            }
            Shade(GuiStyle.ActiveButtonTextColor, .35, ref selected);
            Shade(GuiStyle.DialogHighlightColor, .22, ref open);
        }

        public override void RenderInteractiveElements(float dt)
        {
            foreach (var row in items)
            {
                var entry = (Entry)row.Data;
                var shade = directory.Selected(entry) ? selected :
                    entry.Heading && entry.Chapter == directory.expanded ? open : null;
                if (shade == null) continue;
                api.Render.Render2DTexturePremultipliedAlpha(shade.TextureId, (int)innerBounds.absX,
                    (int)innerBounds.absY + (int)row.posY, innerBounds.InnerWidth, row.height);
            }
            base.RenderInteractiveElements(dt);
        }

        public override void Dispose()
        {
            selected.Dispose();
            open.Dispose();
            base.Dispose();
        }
    }

    private bool Selected(Entry entry)
    {
        if (dragging) return drop >= 0 && ReferenceEquals(entries[drop].Data, entry);
        if (entry.Chapter != tree.SelectedChapter) return false;
        if (entry.Chapter < 0) return true;
        if (entry.Heading) return tree.SelectedTask == null || expanded != entry.Chapter;
        return tree.SelectedTask == entry.Id;
    }

    protected override void Compose()
    {
        const double top = 4;
        viewport = Box(12, top, 432, layout.Height - top - 53);
        list = new DirectoryList(capi, entries, Font(18),
            ElementBounds.Fixed(3 * layout.Fit, 0, 426 * layout.Fit, viewport.fixedHeight), this)
            { leftWidthRel = .81, rightWidthRel = .15 };
        BuildEntries();
        var gui = capi.Gui.CreateCompo("vssttmod-directory", layout.Root(true))
            .AddShadedDialogBG(ElementBounds.Fixed(0, 0, layout.Width(true), layout.OuterHeight))
            .AddDialogTitleBar(Lang.Get("vssttmod:directory"), () => TryClose())
            .AddInset(viewport, 3, .85f)
            .BeginClip(viewport)
            .AddInteractiveElement(list, "chapters")
            .EndClip();
        scrollbar = new GuiElementScrollbar(capi, Scroll, Box(450, top - 5, 20, layout.Height - top - 44));
        gui.AddInteractiveElement(scrollbar, "scroll");
        void Button(string key, double x, ActionConsumable click)
        {
            var font = Font(16);
            gui.AddInteractiveElement(new GuiElementTextButton(capi, Lang.Get("vssttmod:" + key), font, font.Clone(),
                click, Box(x, layout.Height - 41, 218, 34)), key);
        }
        if (tree.Editing)
        {
            bool enabled = !tree.Saving;
            EditButton(gui, "edit-add-chapter", 12, layout.Height-41, 148, () => tree.EditChapter(true), enabled);
            EditButton(gui, "edit-chapter", 167, layout.Height-41, 146, () => tree.EditChapter(false), enabled);
            EditButton(gui, "edit-delete-chapter", 320, layout.Height-41, 146, tree.DeleteChapter, enabled);
        }
        else
        {
            Button("continue", 12, tree.Continue);
            Button("commands", 247, tree.ShowCommands);
        }
        SingleComposer = gui.Compose();
        UpdateScroll();
    }

    private sealed record Entry(int Chapter, string Id, bool Heading);
    private void BuildEntries()
    {
        entries.Clear();
        // Reserve the icon column inside the native text area using the active font.
        double space = Math.Max(1, list.stdFont.GetTextExtents("\u00a0").XAdvance);
        string Indent(int width) => new('\u00a0', (int)Math.Ceiling(width * layout.Fit * RuntimeEnv.GUIScale / space));
        string main = Indent(43), child = Indent(60);
        entries.Add(new ConfigItem { Key = main + Lang.Get("vssttmod:introduction"), Value = "",
            Data = new Entry(-1, tree.IntroductionIcon, false) });
        for (int i = 0; i < tree.Catalog.Chapters.Length; i++)
        {
            var chapter = tree.Catalog.Chapters[i];
            entries.Add(new ConfigItem { Key = main + chapter.Name, Value = i == expanded ? "-" : "+",
                Data = new Entry(i, chapter.Cards[0].Id, true) });
            if (expanded != i) continue;
            foreach (var card in chapter.Cards)
                entries.Add(new ConfigItem { Key = child + card.Title, Value = tree.Editing ? "≡" : tree.Completed(card.Id) ? Lang.Get("vssttmod:done") : "",
                    Data = new Entry(i, card.Id, false) });
        }
    }

    private void Click(int index, int mouseX)
    {
        var entry = (Entry)entries[index].Data;
        bool fold = mouseX >= list.innerBounds.absX + list.innerBounds.InnerWidth * (1 - list.rightWidthRel) - 8 * layout.Fit * RuntimeEnv.GUIScale;
        if (tree.Editing && entry.Chapter < 0) tree.EditIntroduction();
        else if (tree.Editing && (!fold || !entry.Heading)) tree.SelectDraft(entry.Chapter, entry.Heading ? null : entry.Id);
        else if (entry.Chapter < 0) tree.ShowIntroduction();
        else if (!entry.Heading) tree.OpenAt(entry.Chapter, entry.Id);
        else if (fold)
        {
            expanded = expanded == entry.Chapter ? -1 : entry.Chapter;
            reveal = (entry.Chapter, null);
            Refresh();
        }
        else tree.ShowChapter(entry.Chapter);
    }

    internal void Reveal(int chapter, string? task)
    {
        reveal = (chapter, task);
        if (!dirty && IsOpened() && list != null) UpdateScroll();
    }

    internal void Refresh()
    {
        if (!dirty && IsOpened() && list != null)
        {
            BuildEntries();
            list.Refresh();
            UpdateScroll();
        }
    }

    private void UpdateScroll()
    {
        var visible = (float)viewport.InnerHeight;
        var total = Math.Max(visible, (float)list.innerBounds.InnerHeight + 5 * RuntimeEnv.GUIScale);
        double target = offset * layout.Fit * RuntimeEnv.GUIScale;
        if (reveal is { } focus)
        {
            bool child = expanded == focus.Chapter && focus.Task != null;
            var row = entries.First(e => e.Data is Entry r && r.Chapter == focus.Chapter &&
                (child ? !r.Heading && r.Id == focus.Task : r.Heading));
            double height = row.height * (!child && expanded == focus.Chapter ? 3 : 1);
            target = Math.Clamp(target, row.posY + Math.Min(visible, height + 5 * RuntimeEnv.GUIScale) - visible, row.posY);
            reveal = null;
        }
        scrollbar.SetHeights(visible, total);
        if (total > visible) scrollbar.CurrentYPosition = (float)Math.Clamp(target, 0, total - visible);
        Scroll(total > visible ? scrollbar.CurrentYPosition : 0);
    }

    private void Scroll(float pixels)
    {
        offset = pixels / RuntimeEnv.GUIScale / layout.Fit;
        list.innerBounds.fixedY = 5 - pixels / RuntimeEnv.GUIScale;
        list.innerBounds.CalcWorldBounds();
    }

    public override void OnMouseDown(MouseEvent args)
    {
        // Include the icon gutter in the same row's hit area.
        if (!args.Handled && args.Button == EnumMouseButton.Left && viewport.PointInside(args.X, args.Y))
        {
            int index = RowAt(args.Y);
            if (index >= 0 && !tree.EditorBlocked)
            {
                if (tree.Editing && index > 0) { pressed = index; pressY = args.Y; }
                else Click(index, args.X);
            }
            args.Handled = true;
            return;
        }
        base.OnMouseDown(args);
    }

    private int RowAt(int mouseY)
    {
        double y = mouseY - list.innerBounds.absY;
        return entries.FindIndex(e => y >= e.posY && y < e.posY + e.height);
    }

    private int DropRow(int mouseX, int mouseY)
    {
        if (!viewport.PointInside(mouseX, mouseY)) return -1;
        int row = RowAt(mouseY);
        if (row <= 0) return -1;
        var from = (Entry)entries[pressed].Data;
        var target = (Entry)entries[row].Data;
        if (from.Heading) return entries.FindIndex(e => e.Data is Entry r && r.Heading && r.Chapter == target.Chapter);
        return !target.Heading && from.Chapter == target.Chapter ? row : -1;
    }

    public override void OnMouseMove(MouseEvent args)
    {
        if (pressed < 0) { base.OnMouseMove(args); return; }
        if (Math.Abs(args.Y - pressY) > 4 * layout.Fit * RuntimeEnv.GUIScale) dragging = true;
        if (dragging) drop = DropRow(args.X, args.Y);
        args.Handled = true;
    }

    public override void OnMouseUp(MouseEvent args)
    {
        if (pressed < 0 || args.Button != EnumMouseButton.Left) { base.OnMouseUp(args); return; }
        int from = pressed, to = DropRow(args.X, args.Y);
        pressed = drop = -1;
        bool reorder = dragging;
        dragging = false;
        if (!reorder && viewport.PointInside(args.X, args.Y) && RowAt(args.Y) == from) Click(from, args.X);
        else if (reorder && to > 0 && to != from)
        {
            var start = (Entry)entries[from].Data;
            var end = (Entry)entries[to].Data;
            tree.Reorder(start.Chapter, end.Chapter, start.Heading ? null : start.Id, end.Id);
        }
        args.Handled = true;
    }

    public override void OnRenderGUI(float dt)
    {
        tree.EscapeHandled = false;
        tree.WatchOverlay();
        if (dragging && viewport.PointInside(capi.Input.MouseX, capi.Input.MouseY))
        {
            double edge = 22 * layout.Fit * RuntimeEnv.GUIScale;
            double y = capi.Input.MouseY - viewport.absY;
            int direction = y < edge ? -1 : y > viewport.InnerHeight - edge ? 1 : 0;
            if (direction != 0 && list.innerBounds.InnerHeight > viewport.InnerHeight)
            {
                scrollbar.CurrentYPosition = (float)Math.Clamp(scrollbar.CurrentYPosition + direction * dt * edge * 12,
                    0, list.innerBounds.InnerHeight - viewport.InnerHeight);
                Scroll(scrollbar.CurrentYPosition);
                drop = DropRow(capi.Input.MouseX, capi.Input.MouseY);
            }
        }
        base.OnRenderGUI(dt);
        double scale = RuntimeEnv.GUIScale * layout.Fit;
        capi.Render.PushScissor(viewport, true);
        try
        {
            foreach (var row in entries)
            {
                double y = list.innerBounds.renderY - viewport.renderY + row.posY;
                if (y + row.height < 0 || y > viewport.InnerHeight) continue;
                var entry = (Entry)row.Data;
                tree.Items.Render(viewport, entry.Id, (entry.Heading || entry.Chapter < 0 ? 28 : 44) * scale,
                    y + row.height / 2, Math.Min(row.height, 31 * scale), dt);
            }
        }
        finally { capi.Render.PopScissor(); }
    }

    public override void OnMouseWheel(MouseWheelEventArgs args)
    {
        if (SingleComposer.Bounds.PointInside(capi.Input.MouseX, capi.Input.MouseY)) base.OnMouseWheel(args);
    }

    public override void OnGuiClosed()
    {
        pressed = drop = -1;
        dragging = false;
        base.OnGuiClosed();
        tree.TryClose();
    }
}
