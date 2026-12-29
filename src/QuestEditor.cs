using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed partial class TechnologyTreeDialog
{
    private QuestPack? draft;
    private string selected = "", error = "";
    internal bool Saving { get; private set; }
    private int baseVersion;
    private EditForm? form;
    private enum Confirmation { DeleteChapter, DeleteCard, Discard }
    private Confirmation? confirm;
    internal bool Editing => draft != null;
    internal bool EditorBlocked => EditorOpen || Saving;
    internal bool CanEdit => canEdit;
    private static string T(string key) => Lang.Get("vssttmod:" + key);

    internal void BeginEdit()
    {
        if (!canEdit || Editing) return;
        bool reading = page.IsOpened();
        bool intro = reading && page.TaskId == null;
        page.TryClose();
        draft = source;
        baseVersion = Version;
        confirm = null;
        error = "";
        directory.ResetList();
        dirty = true;
        if (intro) EditIntroduction();
        else if (reading) EditCard();
    }

    internal void SelectDraft(int stage, string? id)
    {
        if (!Editing || EditorBlocked) return;
        chapter = stage;
        selected = id ?? Catalog.Chapters[stage].Cards[0].Id;
        focus = selected;
        directory.Reveal(chapter, id);
        error = "";
        dirty = true;
    }

    internal void Reorder(int from, int to, string? card, string target)
    {
        if (draft == null || EditorBlocked) return;
        if (card == null)
            Apply(draft.MoveChapter(from, to), to, chapter == from ? selected : null);
        else
        {
            var cards = draft.Chapters[from].Cards;
            Apply(draft.MoveCard(from, Array.FindIndex(cards, c => c.Id == card),
                Array.FindIndex(cards, c => c.Id == target)), from, card);
        }
    }

    private void Apply(QuestPack candidate, int index, string? id)
    {
        candidate.Validate();
        draft = candidate;
        form = null;
        confirm = null;
        error = "";
        SyncEditor();
        Display(candidate, index, id);
    }

    private void Prompt(Confirmation? next)
    {
        confirm = next;
        error = "";
        form = null;
        SyncEditor();
    }

    internal void DeleteChapter() => Prompt(Confirmation.DeleteChapter);

    private void ExitEditor()
    {
        Prompt(null);
        draft = null;
        Display(source, chapter, selected);
    }

    private void Confirm()
    {
        if (confirm == Confirmation.Discard) { ExitEditor(); return; }
        try
        {
            var id = confirm == Confirmation.DeleteChapter ? null : selected;
            Apply(draft!.Delete(chapter, id), chapter, id == null ? null : Catalog.Cards[id].Parent);
        }
        catch (InvalidDataException e)
        {
            Prompt(null);
            dirty = true;
            var parts = e.Message.Split('|');
            error = parts.Length == 2 ? Lang.Get("vssttmod:edit-required", parts[1]) : T(parts[0]);
        }
    }

    internal void SaveError(string reason)
    {
        Saving = false;
        error = T(reason);
        directory.ResetList();
        dirty = true;
    }

    private void Publish()
    {
        if (draft == null || EditorBlocked || baseVersion != Version || !canEdit) return;
        var channel = capi.Network.GetChannel(TreeProgressSystem.Channel);
        if (channel?.Connected != true) { SaveError("edit-offline"); return; }
        try
        {
            var bytes = QuestPack.Compress(draft.Serialize());
            Saving = true;
            dirty = true;
            directory.ResetList();
            channel.SendPacket(new BookSave { BaseVersion = baseVersion, Data = bytes });
        }
        catch (Exception e)
        {
            capi.Logger.Error("[vssttmod] Book upload failed: {0}", e);
            SaveError(e is InvalidDataException ? "edit-too-large" : "edit-offline");
        }
    }

    private void ComposeEditor()
    {
        var gui = capi.Gui.CreateCompo("vssttmod-editor", layout.Root(false))
            .AddShadedDialogBG(ElementBounds.Fixed(0, 0, layout.Width(false), layout.OuterHeight));
        var stage = Catalog.Chapters[chapter];
        BookTitle(gui, T("edit-book") + " · " + stage.Name, null);
        double h = layout.Height;
        EditButton(gui, "edit-root", 4, 0, 155, () => EditCard(""), !Saving);
        EditButton(gui, "edit-branch", 167, 0, 155, () => EditCard(selected), !Saving);
        EditButton(gui, "edit-card", 330, 0, 155, () => EditCard(), !Saving);
        EditButton(gui, "edit-delete", 493, 0, 155, () => Prompt(Confirmation.DeleteCard), !Saving);
        EditButton(gui, "edit-intro", 656, 0, 155, EditIntroduction, !Saving);
        viewport = Box(5, 48, 806, h - 123);
        view.SetLayout(layouts[chapter], 806, h - 123, focus);
        focus = null;
        gui.AddInset(Box(0, 43, 816, h - 113), 3, .85f)
            .AddInteractiveElement(new TechnologyCanvas(capi, viewport, layout.Fit, stage, view, Items,
                c => c.Goal, id => id == selected), "canvas");
        string status = Saving ? T("edit-saving") : baseVersion != Version ? T("edit-conflict") :
            !canEdit ? T("edit-denied") : error.Length > 0 ? error :
            Lang.Get("vssttmod:edit-selected", Catalog.Cards[selected].Title, selected);
        gui.AddStaticText(status, Font(16), Box(6, h-59, 510, 58));
        EditButton(gui, "edit-discard", 525, h-46, 133,
            () => { if (draft == source) ExitEditor(); else Prompt(Confirmation.Discard); }, !Saving);
        EditButton(gui, "edit-save", 668, h-46, 143, Publish, !Saving && canEdit && baseVersion == Version);
        SingleComposer = gui.Compose();
    }

    private sealed class EditForm
    {
        public Chapter? Stage;
        public TechnologyNode? Card;
        public Reading Lesson = new("", "");
        public bool New;
        public string Language = BookLanguage.Primary;
        public List<string> Languages = [];
        public string? AddingLanguage;
        public string LanguageError = "", Error = "";
        public CodePicker? Picker;
        public readonly Dictionary<ChoiceKind, string> Targets = [];
        public int Tab;
        public string Codes = "", Mods = "", Materials = "", Route = "0", Recipes = "";
    }

    private void ShowForm(EditForm value)
    {
        form = value;
        form.Languages = draft!.LanguageCodes();
        error = "";
        SyncEditor();
    }

    private TechnologyNode NewTask(string parent) =>
        new("task_" + Guid.NewGuid().ToString("N")[..10], parent, T("edit-new-title"), "", "", "read", [], []);

    internal void EditIntroduction() => ShowForm(new EditForm { Lesson = draft!.Guide.Introduction });

    internal void EditChapter(bool create) => ShowForm(new EditForm
    {
        New = create, Stage = create ? new Chapter(T("edit-new-stage"), "", [NewTask("")]) : draft!.Chapters[chapter]
    });

    private void EditCard(string? parent = null)
    {
        var card = parent == null ? draft!.Chapters[chapter].Cards.Single(c => c.Id == selected) : NewTask(parent);
        var lesson = draft!.Guide.Lessons.FirstOrDefault(l => l.Cards!.Contains(card.Id)) ?? new Reading("", "");
        ShowForm(new EditForm
        {
            Card = card, New = parent != null, Lesson = lesson,
            Codes = string.Join(", ", card.Codes), Mods = string.Join(", ", card.Mods),
            Materials = string.Join(", ", lesson.Materials ?? []), Recipes = string.Join(", ", card.Recipes ?? []),
            Route = (Array.IndexOf(draft.Guide.MainPath ?? [], card.Id) + 1).ToString()
        });
    }

    private static string[] Split(string value) => value.Split([',', '，', ' ', '\n', '\t'],
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();

    private void ApplyForm(EditForm f)
    {
        if (draft == null) return;
        void Invalid(int tab, string key)
        {
            f.Tab = tab;
            f.Error = T(key);
            editor.Refresh();
        }
        try
        {
            var book = f.Languages.Count > 2 ? draft with { Languages = f.Languages.Skip(2).ToArray() } : draft;
            if (f.Stage != null)
            {
                if (string.IsNullOrWhiteSpace(f.Stage.Name)) { f.Language = BookLanguage.Primary; Invalid(0, "edit-missing-name"); return; }
                int index = f.New ? draft.Chapters.Length : chapter;
                Apply(book.SetChapter(index, f.Stage), index, f.New ? null : selected);
            }
            else if (f.Card is { } card)
            {
                if (string.IsNullOrWhiteSpace(card.Title)) { f.Language = BookLanguage.Primary; Invalid(0, "edit-missing-name"); return; }
                if (!Catalog.ValidId(card.Id)) { Invalid(0, "edit-bad-id"); return; }
                if (f.New && Catalog.Cards.ContainsKey(card.Id)) { Invalid(0, "edit-duplicate"); return; }
                if (card.Parent.Length > 0 && (card.Id == card.Parent || !Catalog.Cards.ContainsKey(card.Parent)))
                    { Invalid(0, "edit-bad-parent"); return; }
                if (card.Icon != null && !Catalog.Code(card.Icon)) { Invalid(0, "edit-bad-icon"); return; }
                if (!int.TryParse(f.Route, out int route) || route < 0) { Invalid(0, "edit-bad-route"); return; }
                card = card with
                {
                    Codes = card.Event == "read" ? [] : Split(f.Codes), Mods = Split(f.Mods),
                    Recipes = Split(f.Recipes) is { Length: > 0 } recipes ? recipes : null,
                    GroundStorage = card.Event == "structure" && card.GroundStorage
                };
                if (card.Event == "all")
                {
                    if (card.Codes.Length is 0 or > 64 || card.Codes.Any(id => id == card.Id ||
                        !Catalog.Cards.TryGetValue(id, out var target) || target.Event == "read"))
                        { Invalid(2, "edit-bad-dependencies"); return; }
                }
                else if (card.Event != "read" && (card.Codes.Length is 0 or > 64 || card.Codes.Any(code => !Catalog.Code(code, true))))
                    { Invalid(2, "edit-bad-codes"); return; }
                if (card.Recipes?.Any(code => !Catalog.Code(code, true)) == true) { Invalid(2, "edit-bad-recipes"); return; }
                var lesson = f.Lesson;
                var materials = Split(f.Materials);
                if (materials.Length > 6 || materials.Any(code => !Catalog.Code(code))) { Invalid(2, "edit-bad-materials"); return; }
                if (!materials.SequenceEqual(lesson.Materials ?? []))
                    lesson = lesson with { Materials = materials.Length > 0 ? materials : null };
                Apply(book.SetCard(chapter, card, lesson, route), chapter, card.Id);
            }
            else Apply(book with { Guide = book.Guide with { Introduction = f.Lesson } }, chapter, selected);
        }
        catch (InvalidDataException e)
        {
            f.Error = T("edit-invalid") + "  " + e.Message;
            editor.Refresh();
        }
    }
}
