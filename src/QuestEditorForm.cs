using System.Globalization;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed partial class TechnologyTreeDialog
{
    private sealed partial class EditorWindow
    {
        private string LanguageName(string code)
        {
            if (code == BookLanguage.Primary) return T("edit-primary") + "  ·  zh-cn";
            if (code == BookLanguage.English) return "English  ·  en";
            try
            {
                string name = CultureInfo.GetCultureInfo(code).NativeName;
                if (name != code && Font(16).GetTextExtents(name + "  ·  " + code).XAdvance < 198 * Scale)
                    return name + "  ·  " + code;
            }
            catch (CultureNotFoundException) { }
            return code;
        }

        private void LanguageMenu(GuiComposer gui, EditForm f, double x, double y)
        {
            Menu(gui, "edit-language", [.. f.Languages, "+"],
                [.. f.Languages.Select(LanguageName), T("edit-add-language")], f.Languages.IndexOf(f.Language), code =>
            {
                if (code == "+")
                {
                    gui.GetDropDown("edit-language").SetSelectedValue(f.Language);
                    f.AddingLanguage = f.LanguageError = "";
                    tree.SyncEditor();
                }
                else if (f.Language != code)
                {
                    f.Language = code;
                    dirty = true;
                }
            }, x, y, 238);
        }

        private CairoFont InputFont() => CairoFont.TextInput().WithFontSize((float)(17*layout.Fit));

        private void ComposeLanguage(EditForm f)
        {
            const double width = 460;
            var gui = Window("language", T("edit-language-title"), width, 108);
            var options = Lang.AvailableLanguages.Keys.Where(c => BookLanguage.Valid(c) && !f.Languages.Contains(c))
                .Order().ToArray();
            gui.AddStaticText(T("edit-language-code"), Font(15), Box(0, 0, width, 23));
            gui.AddTextInput(Box(0, 23, options.Length > 0 ? 212 : width, 32), s =>
            {
                if (s != f.AddingLanguage && f.LanguageError.Length > 0)
                {
                    f.LanguageError = "";
                    gui.GetDynamicText("language-error").SetNewText("");
                }
                f.AddingLanguage = s;
            }, InputFont(), "edit-language-code");
            if (options.Length > 0)
            {
                Menu(gui, "edit-installed", ["", .. options], [T("edit-installed"), .. options.Select(LanguageName)], 0,
                    code => gui.GetTextInput("edit-language-code").SetValue(code), 222, 24, 238);
            }
            gui.AddDynamicText(f.LanguageError, Font(15).WithColor(GuiStyle.ErrorTextColor),
                Box(0, 65, 244, 44), "language-error");
            EditButton(gui, "edit-cancel", 252, 72, 98, tree.CancelEditor);
            EditButton(gui, "edit-confirm", 360, 72, 100, () =>
            {
                string code = BookLanguage.Normalize(f.AddingLanguage!);
                if (!BookLanguage.Valid(code))
                {
                    f.LanguageError = T("edit-language-invalid");
                    gui.GetDynamicText("language-error").SetNewText(f.LanguageError);
                    gui.FocusElement(gui.GetTextInput("edit-language-code").TabIndex);
                    return;
                }
                if (!f.Languages.Contains(code)) f.Languages.Add(code);
                f.Language = code;
                f.AddingLanguage = null;
                tree.editor.Refresh();
                tree.SyncEditor();
            });
            SingleComposer = gui.Compose();
            var input = gui.GetTextInput("edit-language-code");
            input.SetValue(f.AddingLanguage!);
            gui.FocusElement(input.TabIndex);
        }

        private void ComposeForm(EditForm f)
        {
            const double taskWidth = 694, maxHeight = 448;
            bool read = f.Card?.Event == "read";
            double w = f.Stage != null ? 520 : taskWidth;
            double h = f.Stage != null ? 240 : f.Card == null ? 376 :
                f.Tab == 0 ? 406 : f.Tab == 1 ? maxHeight : read ? 258 : 322;
            string name = f.Stage != null ? "chapter" : f.Card == null ? "intro" : "task";
            string title = f.Stage != null ? f.New ? "edit-new-stage" : "edit-chapter" :
                f.Card == null ? "edit-intro" : f.New ? "edit-new-title" : "edit-card";
            var gui = Window(name, T(title), w, h, f.Card != null ? maxHeight : null);
            var setup = new List<Action>();
            void ClearError(string _)
            {
                if (f.Error.Length == 0) return;
                f.Error = "";
                gui.GetDynamicText("form-error").SetNewText("");
            }
            void Field(string key, double y, string? value, Action<string> change, double x = 0, double width = taskWidth)
            {
                gui.AddStaticText(T(key), Font(15), Box(x, y, width, 23));
                var bounds = Box(x, y+23, width, 32);
                if (key == "edit-route")
                {
                    gui.AddNumberInput(bounds, change, InputFont(), key);
                    gui.GetNumberInput(key).IntMode = true;
                }
                else gui.AddTextInput(bounds, change, InputFont(), key);
                setup.Add(() =>
                {
                    var field = gui.GetTextInput(key);
                    var handler = field.OnTextChanged;
                    field.OnTextChanged = null;
                    field.SetValue(value ?? "");
                    field.OnTextChanged = handler;
                    field.OnTextChanged += ClearError;
                    if (key == "edit-parent") field.SetPlaceHolderText(T("edit-no-parent"));
                    if (key == "edit-codes") field.SetPlaceHolderText("game:firepit-*");
                    if (key == "edit-recipes") field.SetPlaceHolderText(T("edit-auto"));
                });
            }
            void Selectable(string key, double y, string? value, Action<string> change, ChoiceKind kind,
                double x = 0, double width = taskWidth)
            {
                double button = width < 500 ? 74 : 92;
                var source = tree.choices ??= new(capi);
                var font = Font(15).WithColor(GuiStyle.ActiveButtonTextColor);
                double left = Math.Min(width-40, font.GetTextExtents(T(key)).XAdvance/Scale+12);
                string Caption(string? text)
                {
                    var names = Split(text ?? "").Take(6).Select(code => source.Label(kind, code, tree.Catalog))
                        .Where(name => !string.IsNullOrWhiteSpace(name));
                    return Fit(string.Join(" · ", names), font, width-left-4);
                }
                Field(key, y, value, text =>
                {
                    change(text);
                    gui.GetDynamicText(key+"-name").SetNewText(Caption(text));
                }, x, width-button-7);
                gui.AddDynamicText(Caption(value), font, Box(x+left, y, width-left, 23), key+"-name");
                EditButton(gui, "edit-pick", x+width-button, y+22, button, () =>
                {
                    var index = source.For(kind, tree.draft!, f.Card?.Id);
                    f.Picker = new(key, kind, index, gui.GetTextInput(key).GetText());
                    tree.SyncEditor();
                }, elementKey: key+"-pick");
            }
            void Article(double y, double height, string value, Action<string> change)
            {
                gui.AddStaticText(T("edit-body"), Font(15), Box(0, y + (f.Card == null ? 6 : 0), 300, 23));
                double header = f.Card == null ? 41 : 23;
                var clip = Box(0, y+header, w-29, height-header);
                var inner = ElementBounds.Fixed(0, 0, clip.fixedWidth, clip.fixedHeight);
                var area = new GuiElementTextArea(capi, inner, change, InputFont()) { Autoheight = false };
                gui.AddInset(clip, 3, .85f).BeginClip(clip).AddInteractiveElement(area, "edit-body").EndClip();
                void Scroll(float pixels)
                {
                    inner.fixedY = -pixels / RuntimeEnv.GUIScale;
                    inner.CalcWorldBounds();
                }
                var bar = new GuiElementScrollbar(capi, Scroll, Box(w-21, y+header, 20, height-header));
                gui.AddInteractiveElement(bar, "article-scroll");
                setup.Add(() =>
                {
                    double line = area.Font.GetFontExtents().Height;
                    float visible = (float)clip.InnerHeight;
                    float total = visible;
                    void Move(double pos)
                    {
                        float top = (float)Math.Clamp(pos, 0, total-visible);
                        if (total > visible) bar.CurrentYPosition = top;
                        Scroll(top);
                    }
                    void Resize(string text)
                    {
                        float before = total > visible ? bar.CurrentYPosition : 0;
                        total = Math.Max(visible, (float)Math.Ceiling((area.Lineize(text).Count+1)*line));
                        inner.fixedHeight = total / RuntimeEnv.GUIScale;
                        inner.CalcWorldBounds();
                        bar.SetHeights(visible, total);
                        Move(before);
                    }
                    area.OnTextChanged = Resize;
                    area.SetValue(value ?? "", false);
                    area.OnTextChanged += change;
                    area.OnTextChanged += ClearError;
                    area.OnCursorMoved = (_, top) =>
                    {
                        if (total <= visible) return;
                        if (top < bar.CurrentYPosition) Move(top);
                        else if (top + line > bar.CurrentYPosition + visible) Move(top + line - visible);
                    };
                });
            }

            string language = f.Language;
            var lesson = f.Lesson.TextIn(language);
            void WriteLesson(LessonText next) => f.Lesson = f.Lesson.WithText(language, lesson = next);
            if (f.Card != null)
            {
                string[] keys = ["edit-basic", "edit-lesson", "edit-rules"];
                var tabs = keys.Select((key, i) => new GuiTab { Name = T(key), DataInt = i }).ToArray();
                gui.AddHorizontalTabs(tabs, Box(0, 0, 360, 33), tab =>
                {
                    if (tab == f.Tab) return;
                    f.Tab = tab;
                    f.Error = "";
                    dirty = true;
                }, Font(17), Font(17), "edit-tabs");
                var strip = gui.GetHorizontalTabs("edit-tabs");
                strip.unscaledTabPadding = 15*layout.Fit;
                strip.unscaledTabSpacing = 4*layout.Fit;
                strip.activeElement = f.Tab;
            }
            if (f.Tab != 2)
            {
                if (f.Stage == null)
                    gui.AddStaticText(T("edit-language"), Font(15), EnumTextOrientation.Right, Box(w-335, 6, 86, 24));
                LanguageMenu(gui, f, w-238, f.Stage != null ? 24 : 1);
            }

            if (f.Stage != null)
            {
                var stage = f.Stage.TextIn(language);
                void Write(ChapterText next) => f.Stage = f.Stage.WithText(language, stage = next);
                Field("edit-name", 0, stage.Name, v => Write(stage with { Name = v }), width: w-250);
                gui.AddStaticText(T("edit-language"), Font(15), Box(w-238, 0, 238, 23));
                Field("edit-theme", 65, stage.Theme, v => Write(stage with { Theme = v }), width: w);
                Selectable("edit-sound", 130, f.Stage.Sound, v => f.Stage = f.Stage with { Sound = Optional(v) },
                    ChoiceKind.Sound, width: w);
            }
            else if (f.Card == null)
            {
                Article(0, h-52, lesson.Text, v => WriteLesson(lesson with { Text = v }));
            }
            else if (f.Tab == 0)
            {
                var card = f.Card.TextIn(language);
                void Write(TaskText next) => f.Card = f.Card.WithText(language, card = next);
                Field("edit-title", 44, card.Title, v => Write(card with { Title = v }), 0, 340);
                if (f.New) Field("edit-id", 44, f.Card.Id, v => f.Card = f.Card with { Id = v.Trim() }, 354, 340);
                else gui.AddStaticText("ID    " + Fit(f.Card.Id, Font(16), 300), Font(16), Box(354, 72, 340, 28));
                Field("edit-goal", 108, card.Goal, v => Write(card with { Goal = v }));
                Field("edit-tip", 172, card.Tip, v => Write(card with { Tip = v }));
                Selectable("edit-parent", 236, f.Card.Parent, v => f.Card = f.Card with { Parent = v.Trim() },
                    ChoiceKind.Parent, 0, 340);
                Field("edit-route", 236, f.Route, v => f.Route = v, 354, 340);
                Selectable("edit-icon", 300, f.Card.Icon, v => f.Card = f.Card with { Icon = Optional(v) },
                    ChoiceKind.Collectible, 0, 340);
                Selectable("edit-mods", 300, f.Mods, v => f.Mods = v, ChoiceKind.Mod, 354, 340);
            }
            else if (f.Tab == 1)
            {
                Field("edit-prepare", 44, lesson.Prepare, v => WriteLesson(lesson with { Prepare = v }));
                Article(108, h-224, lesson.Text, v => WriteLesson(lesson with { Text = v }));
                Field("edit-result", h-106, lesson.Result, v => WriteLesson(lesson with { Result = v }));
            }
            else
            {
                gui.AddStaticText(T("edit-event"), Font(16), Box(0, 53, 114, 26));
                Menu(gui, "edit-event", Catalog.Events, Catalog.Events.Select(k => T("event-" + k)).ToArray(),
                    Array.IndexOf(Catalog.Events, f.Card.Event), kind =>
                {
                    if (kind == f.Card.Event) return;
                    if (!read) f.Targets[QuestChoices.Targets(f.Card.Event)] = f.Codes;
                    f.Codes = f.Targets.GetValueOrDefault(QuestChoices.Targets(kind), "");
                    f.Card = f.Card with { Event = kind };
                    f.Error = "";
                    dirty = true;
                }, 118, 47, 222);
                if (f.Card.Event == "structure")
                {
                    gui.AddSwitch(on => f.Card = f.Card with { GroundStorage = on }, Box(358, 47, 30, 30),
                        "edit-ground", 30*layout.Fit, 4*layout.Fit);
                    gui.GetSwitch("edit-ground").On = f.Card.GroundStorage;
                    gui.AddStaticText(T("edit-ground"), Font(16), Box(398, 53, w-398, 26));
                }
                if (!read)
                    Selectable(f.Card.Event == "all" ? "edit-dependencies" : "edit-codes", 88, f.Codes,
                        v => f.Codes = v, QuestChoices.Targets(f.Card.Event));
                Selectable("edit-materials", h-170, f.Materials, v => f.Materials = v, ChoiceKind.Collectible);
                Selectable("edit-recipes", h-106, f.Recipes, v => f.Recipes = v, ChoiceKind.Product);
            }

            gui.AddDynamicText(f.Error, Font(15).WithColor(GuiStyle.ErrorTextColor),
                Box(0, h-44, w-260, 46), "form-error");
            EditButton(gui, "edit-cancel", w-248, h-36, 106, tree.CancelEditor);
            EditButton(gui, "edit-apply", w-132, h-36, 132, () => tree.ApplyForm(f));
            SingleComposer = gui.Compose();
            foreach (var initialize in setup) initialize();
        }

        private static string? Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
