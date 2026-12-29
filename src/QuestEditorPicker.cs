using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed partial class TechnologyTreeDialog
{
    private QuestChoices? choices;

    private sealed class CodePicker(string key, ChoiceKind kind, ChoiceIndex index, string value)
    {
        public readonly string Key = key;
        public readonly ChoiceKind Kind = kind;
        public readonly ChoiceIndex Index = index;
        public readonly List<string> Selected = [.. Split(value)];
        public readonly int Limit = key switch
        {
            "edit-parent" or "edit-icon" or "edit-sound" => 1,
            "edit-materials" => 6,
            "edit-codes" or "edit-dependencies" => 64,
            _ => int.MaxValue
        };
        public string Query = "";
        public bool SelectedOnly;
        public int First;
    }

    // Clickable rows, labels and icons share a fixed number of slots. No controls are
    // recreated by filtering or by dragging the scrollbar through a large registry.
    private sealed class PickerIcons(ICoreClientAPI api, ElementBounds bounds, QuestItems items, QuestChoice?[] rows,
        Action advance) : GuiElement(api, bounds)
    {
        public override void RenderInteractiveElements(float dt)
        {
            double height = Bounds.InnerHeight / rows.Length;
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] is not { } entry || entry.Item == null && !entry.Task) continue;
                items.Render(Bounds, entry.Code, height/2, height*(i+.5), height*.82, dt, item: entry.Item);
            }
            advance();
        }
    }

    private sealed partial class EditorWindow
    {
        private void ComposePicker(EditForm f, CodePicker picker)
        {
            var index = picker.Index;
            bool tasks = picker.Kind is ChoiceKind.Parent or ChoiceKind.Dependencies;
            bool icons = tasks || picker.Kind is ChoiceKind.Collectible or ChoiceKind.Block or ChoiceKind.Product or ChoiceKind.Map;
            index.Advance();
            const double w = 614, height = 51;
            int capacity = Math.Clamp((int)((capi.Render.FrameHeight/RuntimeEnv.GUIScale-175)/height), 4, 6);
            int count = index.Loading ? capacity :
                Math.Clamp(Math.Max(index.Entries.Count, picker.Selected.Count), 2, capacity);
            double h = 104 + count*height;
            var gui = Window("picker", T(picker.Key), w, h);
            double indent = icons ? height+6 : 16;
            var visible = new QuestChoice?[count];
            var results = new List<QuestChoice>();
            GuiElementScrollbar bar = null!;
            GuiElementTextInput search = null!;
            var nameFont = Font(17);
            var codeFont = Font(14).WithColor(GuiStyle.ActiveButtonTextColor);

            void Rows()
            {
                for (int i = 0; i < count; i++)
                {
                    var button = gui.GetButton("pick-row-" + i);
                    var entry = visible[i] = results.ElementAtOrDefault(picker.First+i);
                    bool selected = entry != null && picker.Selected.Contains(entry.Code);
                    button.Visible = button.Enabled = entry != null;
                    button.SetActive(selected);
                    gui.GetDynamicText("pick-name-" + i).SetNewText(entry == null ? "" : Fit(entry.Name, nameFont, w-142-indent));
                    gui.GetDynamicText("pick-code-" + i).SetNewText(entry == null ? "" : Fit(entry.Code, codeFont, w-43-indent));
                    gui.GetDynamicText("pick-state-" + i).SetNewText(entry == null ? "" :
                        T(selected ? "pick-selected" : picker.Kind == ChoiceKind.Sound ? "pick-listen" : "pick-select"));
                }
                gui.GetButton("pick-only").SetActive(picker.SelectedOnly);
                gui.GetButton("edit-confirm").Enabled = picker.Selected.Count <= picker.Limit;
                gui.GetDynamicText("pick-empty").SetNewText(results.Count > 0 ? "" :
                    T(index.Loading ? "pick-loading" : "pick-empty"));
                string total = picker.Limit == int.MaxValue ? "" : " / " + picker.Limit;
                gui.GetDynamicText("pick-count").SetNewText(Lang.Get("vssttmod:pick-count",
                    results.Count, picker.Selected.Count + total) + (index.Loading ? " …" : ""));
            }

            void SetHeight(bool reset)
            {
                int first = reset ? 0 : Math.Min(picker.First, Math.Max(0, results.Count-count));
                float row = (float)(height*Scale);
                bar.SetHeights(count*row, Math.Max(count, results.Count)*row);
                picker.First = first;
                if (results.Count > count) bar.CurrentYPosition = first*row;
                Rows();
            }

            string[] words = [];
            void Match(QuestChoice entry)
            {
                foreach (var word in words) if (!entry.Matches(word)) return;
                results.Add(entry);
            }
            void Filter(bool reset)
            {
                results.Clear();
                words = picker.Query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (picker.SelectedOnly)
                {
                    foreach (string code in picker.Selected)
                        Match(index.Entries.GetValueOrDefault(code) ?? new QuestChoice(code, T("pick-manual")));
                }
                else foreach (var entry in index.Entries.Values) Match(entry);
                SetHeight(reset);
            }

            void Toggle(int i)
            {
                if (visible[i] is not { } entry) return;
                if (!picker.Selected.Remove(entry.Code))
                {
                    if (picker.Limit == 1) picker.Selected.Clear();
                    if (picker.Selected.Count >= picker.Limit)
                    {
                        gui.GetDynamicText("pick-count").SetNewText(Lang.Get("vssttmod:pick-limit", picker.Limit));
                        return;
                    }
                    picker.Selected.Add(entry.Code);
                    if (picker.Kind == ChoiceKind.Sound) capi.Gui.PlaySound(entry.Code, volume: .6f);
                }
                if (picker.SelectedOnly) Filter(false);
                else Rows();
            }

            gui.AddStaticText(T("pick-label"), Font(16), Box(0, 6, 62, 24));
            gui.AddTextInput(Box(64, 0, w-285, 34), query =>
            {
                if (query == picker.Query) return;
                picker.Query = query;
                Filter(true);
            }, InputFont(), "pick-search");
            EditButton(gui, "pick-reset", w-213, 0, 78, () => { search.SetValue(""); gui.FocusElement(search.TabIndex); });
            EditButton(gui, "pick-only", w-127, 0, 127, () =>
            {
                picker.SelectedOnly = !picker.SelectedOnly;
                search.SetValue("");
                Filter(true);
            });
            gui.AddInset(Box(0, 44, w-28, h-96), 3, .85f);
            for (int i = 0; i < count; i++)
            {
                int slot = i;
                double y = 48 + height*i;
                gui.AddInteractiveElement(new GuiElementTextButton(capi, "", Font(16), Font(16), () =>
                {
                    Toggle(slot);
                    return true;
                }, Box(4, y, w-36, height-2)), "pick-row-" + i);
                gui.AddDynamicText("", nameFont.Clone(), Box(indent, y+3, w-138-indent, 25), "pick-name-" + i);
                gui.AddDynamicText("", codeFont.Clone(), Box(indent, y+25, w-40-indent, 23), "pick-code-" + i);
                gui.AddDynamicText("", Font(15).WithOrientation(EnumTextOrientation.Right), Box(w-134, y+4, 90, 24), "pick-state-" + i);
            }
            gui.AddDynamicText("", Font(16), Box(18, 68, w-68, 55), "pick-empty");
            gui.AddDynamicText("", Font(15), Box(0, h-32, w-332, 32), "pick-count");
            EditButton(gui, "pick-clear", w-326, h-36, 112, () => { picker.Selected.Clear(); Filter(false); });
            EditButton(gui, "edit-cancel", w-206, h-36, 99, tree.CancelEditor);
            EditButton(gui, "edit-confirm", w-99, h-36, 99, () =>
            {
                if (picker.Selected.Count > picker.Limit) return;
                tree.editor.SingleComposer.GetTextInput(picker.Key).SetValue(string.Join(", ", picker.Selected));
                f.Picker = null;
                tree.SyncEditor();
            });
            var scrollBounds = Box(w-21, 44, 21, h-96);
            scrollBounds.fixedHeight = Math.Round(scrollBounds.fixedHeight);
            bar = new GuiElementScrollbar(capi, pixels =>
            {
                int first = Math.Clamp((int)Math.Round(pixels/(height*Scale)), 0, Math.Max(0, results.Count-count));
                if (first == picker.First) return;
                picker.First = first;
                Rows();
            }, scrollBounds);
            gui.AddInteractiveElement(bar, "pick-scroll");
            gui.AddInteractiveElement(new PickerIcons(capi, Box(4, 48, height, count*height), tree.Items, visible, () =>
            {
                if (!index.Loading) return;
                int previous = results.Count;
                index.Advance(picker.SelectedOnly ? null : Match);
                if (picker.SelectedOnly) Filter(false);
                else if (!index.Loading || results.Count != previous) SetHeight(false);
            }), "pick-icons");
            SingleComposer = gui.Compose();
            search = gui.GetTextInput("pick-search");
            search.SetPlaceHolderText(T("pick-search"));
            search.SetValue(picker.Query);
            gui.FocusElement(search.TabIndex);
            Filter(false);
        }
    }
}
