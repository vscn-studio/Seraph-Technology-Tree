using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed partial class TechnologyTreeDialog
{
    private readonly EditorWindow editor, popup;
    internal bool EditorOpen => form != null || confirm != null;
    private bool Picking => form?.Picker != null || form?.AddingLanguage != null;
    private QuestWindow ActiveEditor => Picking ? popup : EditorOpen ? editor : this;

    // Keep the underlying composers (including their scroll positions) alive while editing.
    private void SyncEditor()
    {
        if (!IsOpened())
        {
            popup.Hide();
            editor.Hide();
            return;
        }
        bool restore = popup.IsOpened() && !Picking || editor.IsOpened() && !EditorOpen;
        if (!Picking) popup.Hide();
        if (!EditorOpen) editor.Hide();
        if (EditorOpen && !editor.IsOpened()) editor.TryOpen();
        if (Picking && !popup.IsOpened()) popup.TryOpen();
        if (restore && !Covered) capi.Gui.RequestFocus(ActiveEditor);
    }

    private void CancelEditor()
    {
        if (!Picking) { Prompt(null); return; }
        form!.Picker = null;
        form.AddingLanguage = null;
        SyncEditor();
    }

    private sealed partial class EditorWindow(TechnologyTreeDialog tree, bool child) : QuestWindow(tree.capi)
    {
        private double Scale => layout.Fit * RuntimeEnv.GUIScale;
        public override double DrawOrder => child ? .098 : .095;
        public override double InputOrder => child ? .30 : .35;
        public override bool ShouldReceiveMouseEvents() => IsOpened() && tree.ActiveEditor == this &&
            !tree.Covered && !tree.ChatFocused;
        public override bool ShouldReceiveKeyboardEvents() => ShouldReceiveMouseEvents() && Focused;

        internal void Refresh() => dirty = true;
        internal void Hide() { if (IsOpened()) base.TryClose(); }
        // The book hotkey hides the whole stack, preserving an unfinished draft.
        public override bool TryClose() => tree.TryClose();

        public override bool OnEscapePressed()
        {
            if (tree.EscapeHandled || !ShouldReceiveMouseEvents()) return false;
            tree.EscapeHandled = true;
            if (menu?.listMenu.IsOpened == true) menu.OnFocusLost();
            else tree.CancelEditor();
            return true;
        }

        public override void OnRenderGUI(float dt)
        {
            // Mouse-down on a dropdown can return focus to its owner after it opens a child.
            if (ShouldReceiveMouseEvents() && !Focused && (tree.Focused || tree.directory.Focused || tree.editor.Focused))
                capi.Gui.RequestFocus(this);
            capi.Render.RenderRectangle(0, 0, 0, capi.Render.FrameWidth, capi.Render.FrameHeight,
                child ? 0x46000000 : 0x64000000);
            base.OnRenderGUI(dt);
        }

        public override void OnMouseDown(MouseEvent args)
        {
            base.OnMouseDown(args);
            args.Handled = true;
        }

        public override void OnMouseUp(MouseEvent args)
        {
            base.OnMouseUp(args);
            args.Handled = true;
        }

        public override void OnMouseWheel(MouseWheelEventArgs args)
        {
            if (SingleComposer.Bounds.PointInside(capi.Input.MouseX, capi.Input.MouseY) ||
                menu?.listMenu.IsOpened == true) base.OnMouseWheel(args);
            args.SetHandled();
        }

        public override void OnGuiClosed()
        {
            menu = null;
            base.OnGuiClosed();
        }

        private GuiElementDropDown? menu;
        private void Menu(GuiComposer gui, string key, string[] codes, string[] labels, int selected,
            Action<string> change, double x, double y, double width)
        {
            gui.AddDropDown(codes, labels, selected, (code, _) => change(code), Box(x, y, width, 30), Font(16), key);
            menu = gui.GetDropDown(key);
            // Fractional row heights can produce a 0/0 handle position in the native compact scrollbar.
            menu.listMenu.Scale = Math.Round(30 * layout.Fit) / 30;
        }

        private GuiComposer Window(string name, string title, double width, double height, double? maxHeight = null)
        {
            double pad = GuiStyle.ElementToDialogPadding;
            double available = capi.Render.FrameHeight / RuntimeEnv.GUIScale - QuestWindowLayout.Top - pad - 12;
            double fit = Math.Min((capi.Render.FrameWidth / RuntimeEnv.GUIScale - 2*pad - 12) / width,
                available / (maxHeight ?? height));
            layout = new(Math.Clamp(fit, .25, 1), height, pad);
            // Keep the task tabs at the same screen position as the panel changes height.
            double y = (height - (maxHeight ?? height)) * layout.Fit / 2;
            double outer = width * layout.Fit + 2*pad;
            var root = ElementBounds.Fixed(EnumDialogArea.CenterMiddle, 0, y, outer, layout.OuterHeight);
            return capi.Gui.CreateCompo("vssttmod-" + name, root)
                .AddShadedDialogBG(ElementBounds.Fixed(0, 0, outer, layout.OuterHeight), alpha: .98f)
                .AddDialogTitleBar(title, tree.CancelEditor);
        }

        protected override void Compose()
        {
            menu = null;
            if (tree.confirm is { } question) ComposeConfirmation(question);
            else if (!child) ComposeForm(tree.form!);
            else if (tree.form!.Picker is { } picker) ComposePicker(tree.form, picker);
            else ComposeLanguage(tree.form);
        }

        private void ComposeConfirmation(Confirmation question)
        {
            var stage = tree.Catalog.Chapters[tree.chapter];
            const double width = 446;
            var font = CairoFont.WhiteSmallText().WithFontSize(17);
            string Name(string value) => value.Length > 60 ? value[..59] + "…" : value;
            var (title, message) = question switch
            {
                Confirmation.DeleteChapter => ("edit-delete-chapter",
                    Lang.Get("vssttmod:edit-confirm-chapter", Name(stage.Name), stage.Cards.Length)),
                Confirmation.DeleteCard => ("edit-delete",
                    Lang.Get("vssttmod:edit-confirm-card", Name(tree.Catalog.Cards[tree.selected].Title))),
                _ => ("edit-discard", T("edit-confirm-discard"))
            };
            double textHeight = Math.Ceiling(new TextDrawUtil().GetMultilineTextHeight(font, message,
                (width-4) * RuntimeEnv.GUIScale) / RuntimeEnv.GUIScale);
            var gui = Window("confirm", T(title), width, textHeight + 56);
            gui.AddStaticText(message, Font(17), Box(2, 2, width-4, textHeight+8));
            EditButton(gui, "edit-cancel", width-238, textHeight+20, 114, tree.CancelEditor);
            EditButton(gui, "edit-confirm", width-114, textHeight+20, 114, tree.Confirm);
            SingleComposer = gui.Compose();
        }
    }
}
