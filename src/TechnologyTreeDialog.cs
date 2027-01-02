using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed partial class TechnologyTreeDialog : QuestWindow
{
    internal const string Hotkey = "vssttmod-opentree";
    internal Catalog Catalog { get; private set; } = null!;
    internal QuestItems Items { get; private set; } = null!;
    private QuestPack source;
    internal string IntroductionIcon => (draft ?? source).IntroductionIcon is string id && Catalog.Cards.ContainsKey(id)
        ? id : Catalog.Chapters[0].Cards[0].Id;
    internal int Version { get; private set; }
    private bool canEdit;
    private TreeLayout[] layouts = [];
    private readonly TreeViewport view = new();
    private readonly QuestDirectory directory;
    private QuestPageDialog page = null!;
    private QuestBook book = null!;
    private GuiDialog? overlay;
    public override double DrawOrder => .07;
    internal bool EscapeHandled { get; set; }
    private GuiDialog? chat;
    internal bool ChatFocused => chat?.Focused == true && chat.IsOpened();
    internal bool Covered => overlay?.IsOpened() == true;

    internal void TrackChatInput() =>
        chat = capi.Gui.LoadedGuis.FirstOrDefault(d => d.ToggleKeyCombinationCode == "beginchat");

    internal void ReceiveCommands(CommandSnapshot snapshot) => page.ReceiveCommands(snapshot);
    internal void CommandReply(string message, EnumChatType type) => page.CommandReply(message, type);

    public override bool OnEscapePressed() => !EscapeHandled && !Covered && !ChatFocused &&
        !EditorOpen && base.OnEscapePressed();

    // Escape is broadcast to all dialogs, including the ones behind the handbook.
    internal void WatchOverlay()
    {
        if (overlay != null) return;
        overlay = capi.Gui.LoadedGuis.FirstOrDefault(d => d.IsOpened() &&
            (d.ToggleKeyCombinationCode == "handbook" || d is GuiDialogConfirm));
        if (overlay != null) overlay.OnClosed += RestoreFocus;
    }

    private void RestoreFocus()
    {
        if (overlay != null) overlay.OnClosed -= RestoreFocus;
        overlay = null;
        EscapeHandled = true;
        if (IsOpened()) capi.Gui.RequestFocus(page.IsOpened() ? page : ActiveEditor);
    }
    private Progress progress = new();
    private int chapter;
    private string? focus;
    private ElementBounds viewport = null!;
    private double Scale => layout.Fit * RuntimeEnv.GUIScale;

    internal TechnologyTreeDialog(ICoreClientAPI api, QuestPack pack, int version = 0) : base(api)
    {
        source = pack;
        Version = version;
        directory = new QuestDirectory(api, this);
        editor = new EditorWindow(this, false);
        popup = new EditorWindow(this, true);
        Display(pack, 0);
    }

    private void Display(QuestPack pack, int index, string? id = null)
    {
        Catalog = new Catalog(pack.Chapters.Select(ch => ch.Localized()).ToArray());
        layouts = Catalog.Chapters.Select(ch => new TreeLayout(ch)).ToArray();
        Items = new QuestItems(capi, Catalog);
        chapter = Math.Clamp(index, 0, pack.Chapters.Length - 1);
        var cards = Catalog.Chapters[chapter].Cards;
        selected = cards.FirstOrDefault(c => c.Id == id)?.Id ?? cards[0].Id;
        focus = selected;
        if (!Editing)
        {
            page?.TryClose();
            page?.Dispose();
            book = new QuestBook(Catalog, pack);
            page = new QuestPageDialog(capi, this, book, Catalog, Items);
        }
        directory.ResetList();
        dirty = true;
    }

    internal void Install(QuestPack pack, int version, bool saved)
    {
        source = pack;
        Version = version;
        if (Editing && !saved)
        {
            SaveError("edit-conflict");
            return;
        }
        draft = null;
        Saving = false;
        form = null;
        confirm = null;
        SyncEditor();
        int location = Array.FindIndex(pack.Chapters, ch => ch.Cards.Any(c => c.Id == selected));
        Display(pack, Math.Max(0, location), selected);
        if (saved) capi.ShowChatMessage(Lang.Get("vssttmod:edit-saved"));
    }

    internal void SetPermission(bool allowed)
    {
        if (canEdit == allowed) return;
        canEdit = allowed;
        if (!allowed && Editing) SaveError("edit-denied");
        dirty = true;
        page.Refresh();
    }

    public override bool TryOpen()
    {
        if (!directory.IsOpened() && !directory.TryOpen()) return false;
        if (base.TryOpen()) { SyncEditor(); return true; }
        directory.TryClose();
        return false;
    }

    public override bool ShouldReceiveRenderEvents() => IsOpened() && !page.IsOpened();
    public override bool ShouldReceiveMouseEvents() => !EditorOpen && !Covered && IsOpened() && !page.IsOpened();
    public override bool ShouldReceiveKeyboardEvents() => !EditorOpen && !Covered && Focused && !page.IsOpened();

    internal void Update(Progress value)
    {
        progress = value;
        if (Editing) return;
        dirty = true;
        directory.Refresh();
        page.Refresh();
    }

    internal bool Completed(string id) => progress.Done.Contains(id) && progress.Active.Contains(id);
    internal string? SelectedTask => Editing ? selected : page.IsOpened() ? page.TaskId : null;
    internal int SelectedChapter => page.IsOpened() && page.TaskId == null ? (page.Commands ? -2 : -1) : chapter;

    private string CardCaption(TechnologyNode card)
    {
        if (card.Event == "read") return card.Goal;
        if (!progress.Active.Contains(card.Id)) return Lang.Get("vssttmod:unavailable") + " · " + card.Goal;
        if (card.Event == "all" && !Completed(card.Id))
            return $"{card.Codes.Count(Completed)}/{card.Codes.Length} · {card.Goal}";
        return card.Goal;
    }

    internal string Status(TechnologyNode card)
    {
        if (card.Event == "read") return Lang.Get("vssttmod:reading");
        if (!progress.Active.Contains(card.Id)) return Lang.Get("vssttmod:unavailable");
        if (Completed(card.Id)) return Lang.Get("vssttmod:learned");
        return card.Event == "all" ? Lang.Get("vssttmod:progress", card.Codes.Count(Completed), card.Codes.Length)
            : Lang.Get("vssttmod:unlearned");
    }

    protected override void Compose()
    {
        if (Editing) { ComposeEditor(); return; }
        var stage = Catalog.Chapters[chapter];
        int done = stage.Cards.Count(c => Completed(c.Id)), available = stage.Cards.Count(c => progress.Active.Contains(c.Id));
        double h = layout.Height;
        viewport = Box(5, 42, 806, h - 88);
        view.SetLayout(layouts[chapter], 806, h - 88, focus);
        focus = null;
        string label = string.IsNullOrEmpty(progress.Label) ? Lang.Get("vssttmod:syncing") : progress.Label;
        var gui = capi.Gui.CreateCompo("vssttmod-tree", layout.Root(false))
            .AddShadedDialogBG(ElementBounds.Fixed(0, 0, layout.Width(false), layout.OuterHeight));
        BookTitle(gui, Lang.Get("vssttmod:title") + " · " + stage.Name, canEdit ? BeginEdit : null);
        bool reading = stage.Cards.All(c => c.Event == "read");
        gui.AddStaticText(stage.Theme, Font(16), Box(8, 7, reading ? 800 : 528, 32));
        if (!reading) gui.AddStaticText(Lang.Get("vssttmod:stage-count", done, available), Font(15), Box(544, 7, 121, 28))
            .AddStatbar(Box(666, 12, 140, 12), GuiStyle.ActiveButtonTextColor, "stage");
        gui.AddInset(Box(0, 37, 816, h - 78), 3, .85f)
            .AddInteractiveElement(new TechnologyCanvas(capi, viewport, layout.Fit, stage, view, Items, CardCaption, Completed), "canvas")
            .AddStaticText(label, Font(15), Box(8, h - 31, 578, 30))
            .AddStaticText(Lang.Get("vssttmod:total-count", progress.Done.Count(progress.Active.Contains), progress.Active.Count),
                Font(15), EnumTextOrientation.Right, Box(591, h - 31, 215, 30));
        if (reading) { SingleComposer = gui.Compose(); return; }
        var bar = gui.GetStatbar("stage");
        bar.ShowValueOnHover = false;
        bar.SetLineInterval(1);
        SingleComposer = gui.Compose();
        bar.SetValues(done, 0, Math.Max(1, available));
    }

    private void Select(int index, string? id = null)
    {
        var stage = Catalog.Chapters[index];
        if (chapter != index && !string.IsNullOrWhiteSpace(stage.Sound) && stage.SoundVolume > 0)
            capi.Gui.PlaySound(stage.Sound, volume: Math.Min(1f, stage.SoundVolume));
        chapter = index;
        focus = id ?? stage.Cards[0].Id;
        selected = focus;
        dirty = true;
        directory.Reveal(index, id);
    }

    internal void ShowChapter(int index)
    {
        page.TryClose();
        Select(index);
        capi.Gui.RequestFocus(this);
    }

    internal string? Next(string? id) => book.Next(Catalog, id,
        key => Catalog.Cards[key].Event == "read" || progress.Active.Contains(key), Completed);

    internal bool Continue()
    {
        if (Next(null) is string id) OpenAt(book.Chapters[id], id);
        else ShowChapter(chapter);
        return true;
    }

    internal bool ShowCommands() { page.Show(null, true); return true; }
    internal void ShowIntroduction() => page.Show(null);

    internal void OpenAt(int index, string id)
    {
        Select(index, id);
        if (!IsOpened() && !TryOpen()) return;
        page.Show(Catalog.Cards[id]);
    }

    private double X(MouseEvent e) => (e.X - viewport.renderX) / Scale;
    private double Y(MouseEvent e) => (e.Y - viewport.renderY) / Scale;
    public override void OnMouseDown(MouseEvent args)
    {
        if (!EditorBlocked && !args.Handled && args.Button == EnumMouseButton.Left && viewport.PointInside(args.X, args.Y))
        {
            view.Press(X(args), Y(args));
            args.Handled = true;
            return;
        }
        base.OnMouseDown(args);
    }

    public override void OnMouseMove(MouseEvent args)
    {
        if (view.Holding)
        {
            view.Drag(X(args), Y(args));
            args.Handled = true;
            return;
        }
        base.OnMouseMove(args);
    }

    public override void OnMouseUp(MouseEvent args)
    {
        if (view.Holding && args.Button == EnumMouseButton.Left)
        {
            if (view.Release(X(args), Y(args)) is { } id)
            {
                capi.Gui.PlaySound("menubutton_press", volume: .6f);
                directory.Reveal(chapter, id);
                if (Editing) SelectDraft(chapter, id);
                else
                {
                    selected = id;
                    page.Show(Catalog.Cards[id]);
                }
            }
            args.Handled = true;
            return;
        }
        base.OnMouseUp(args);
    }

    public override void OnMouseWheel(MouseWheelEventArgs args)
    {
        if (!EditorBlocked && !args.IsHandled && viewport.PointInside(capi.Input.MouseX, capi.Input.MouseY))
        {
            var keys = capi.Input.KeyboardKeyState;
            view.Wheel(args.deltaPrecise != 0 ? args.deltaPrecise : args.delta,
                keys[(int)GlKeys.ShiftLeft] || keys[(int)GlKeys.ShiftRight]);
            args.SetHandled();
            return;
        }
        base.OnMouseWheel(args);
    }

    public override void UnFocus()
    {
        view.Cancel();
        base.UnFocus();
    }

    public override void OnGuiClosed()
    {
        if (overlay != null) overlay.OnClosed -= RestoreFocus;
        overlay = chat = null;
        SyncEditor();
        page.TryClose();
        directory.TryClose();
        base.OnGuiClosed();
    }

    public override void Dispose()
    {
        popup.Dispose();
        editor.Dispose();
        page.Dispose();
        directory.Dispose();
        Items.Clear();
        base.Dispose();
    }
}
