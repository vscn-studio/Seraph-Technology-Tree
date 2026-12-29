using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VssttMod;

internal sealed partial class QuestPageDialog
{
    private CommandEntry[] localCommands = [];
    private CommandSnapshot? remote;
    private CommandEntry? selectedCommand;
    private string search = "", reply = "";
    private Action? updateCommandList;
    private GuiElementToggleButton? pressedFilter;
    private long replyUntil;
    private int category;
    private double commandOffset;
    private static readonly string[] Categories = ["frequent", "all", "player", "admin", "custom", "available"];

    private void OpenCommands()
    {
        selectedCommand = null;
        replyUntil = 0;
        category = 0;
        commandOffset = 0;
        search = "";
        RequestCommands();
    }

    private void RequestCommands()
    {
        localCommands = CommandIndex.Read(capi.ChatCommands, capi.World.Player, false, logger: capi.Logger);
        var channel = capi.Network?.GetChannel(TreeProgressSystem.Channel);
        if (channel?.Connected == true) channel.SendPacket(new CommandRequest());
    }

    internal void ReceiveCommands(CommandSnapshot snapshot)
    {
        remote = snapshot;
        if (!Commands || !IsOpened()) return;
        if (selectedCommand == null && updateCommandList != null)
        {
            updateCommandList();
            return;
        }
        if (selectedCommand?.Path.StartsWith('/') == true)
            selectedCommand = snapshot.Entries.FirstOrDefault(e => e.Path == selectedCommand.Path);
        dirty = true;
    }

    internal void CommandReply(string message, EnumChatType type)
    {
        if (!Commands || !IsOpened() || selectedCommand == null || replyUntil < Environment.TickCount64 ||
            type is not (EnumChatType.CommandSuccess or EnumChatType.CommandError or EnumChatType.Notification)) return;
        reply = (reply + "\n" + message).Trim();
        if (reply.Length > 4096) reply = reply[..4096] + "…";
        if (type != EnumChatType.Notification) replyUntil = 0;
        dirty = true;
    }

    private void SelectCommand(CommandEntry? entry)
    {
        selectedCommand = entry;
        replyUntil = 0;
        reply = "";
        offset = 0;
        dirty = true;
    }

    private void Query(CommandEntry entry)
    {
        if (!entry.Allowed || !CommandIndex.Queries.ContainsKey(entry.Path)) return;
        SelectCommand(entry);
        replyUntil = Environment.TickCount64 + 5000;
        // Keep this dialog and the pointer active. Never focus chat to read a response.
        capi.Gui.RequestFocus(this);
        if (entry.Path.StartsWith('.')) capi.TriggerChatMessage(entry.Path);
        else capi.SendChatMessage(entry.Path);
    }

    private void Insert(CommandEntry entry)
    {
        if (!entry.Allowed || !capi.LinkProtocols.TryGetValue("chattype", out var handler) ||
            entry.Path.Any(char.IsControl) || !entry.Path.StartsWith('/') && !entry.Path.StartsWith('.')) return;
        handler(new LinkTextComponent("chattype://" + entry.Path + " "));
        tree.TrackChatInput();
    }

    private Dictionary<string, string>? chineseCommands;
    private string Localize(string key, string fallback, bool code = false)
    {
        if (!Lang.CurrentLocale.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return fallback;
        chineseCommands ??= new(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            capi.Assets.Get(new AssetLocation("vssttmod:config/commands-zh-cn.json")).ToText()) ?? [],
            StringComparer.OrdinalIgnoreCase);
        if (!chineseCommands.TryGetValue(key, out var label)) return fallback;
        return code ? $"{label} ({fallback})" : label;
    }

    private string Describe(CommandEntry entry)
    {
        if (CommandIndex.Queries.TryGetValue(entry.Path, out var label)) return T("cmd-" + label);
        string text = Localize(entry.Path, entry.Description);
        return text == entry.Description && text.Length > 0 && Lang.HasTranslation(text, false, false)
            ? Lang.GetUnformatted(text) : text;
    }

    private string Usage(string syntax)
    {
        string value = System.Net.WebUtility.HtmlDecode(syntax);
        if (!Lang.CurrentLocale.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return value;
        // Translate known argument labels only. Never translate literal choices such as on/off.
        return System.Text.RegularExpressions.Regex.Replace(value, @"<[^<>]{1,48}>|\[[^\[\]]{1,48}\]", match =>
        {
            string label = match.Value[1..^1];
            return match.Value[0] + Localize("argument." + label, label) + match.Value[^1];
        });
    }

    private string Roles(CommandEntry entry) => string.Join(", ", entry.Roles
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(role => Localize("role." + role, role)));

    private string AccessLabel(CommandEntry entry, bool code = false) =>
        T(entry.Allowed ? "permitted" : "denied-command") + " \u00b7 " +
        (entry.Required.Length == 0 ? T(entry.Path.StartsWith('.') ? "local" : "server-command")
            : Localize("privilege." + entry.Required, entry.Required, code));

    private void CommandDetail(GuiComposer gui, CommandEntry entry, double h)
    {
        Button(gui, "back-list", T("back-list"), 4, 2, 78, () => SelectCommand(null));
        double x = 90;
        if (CommandIndex.Queries.ContainsKey(entry.Path))
        {
            Button(gui, "execute", T("run"), x, 2, 80, () => Query(entry), entry.Allowed);
            x += 88;
        }
        Button(gui, "insert", T("type"), x, 2, 112, () => Insert(entry), entry.Allowed);

        // Only local markup is trusted. The registry already escapes some parameter names.
        static string Text(string value) => QuestBook.Plain(value)
            .Replace("\r", "").Replace("\n", "<br>");
        static string Color(string text, string color) => $"<font color=\"{color}\">{Text(text)}</font>";
        static string Header(string text) => "<strong>" + Color(text, "#F4CE87") + "</strong>";
        var lines = new List<string> { Header(entry.Path) };
        string description = Describe(entry);
        if (!string.IsNullOrWhiteSpace(description)) lines[0] += "<br>" + Text(System.Net.WebUtility.HtmlDecode(description));
        void Detail(string key, string value, string color)
        {
            if (!string.IsNullOrWhiteSpace(value))
                lines.Add(Header(T(key)) + "<br>" + Color(value, color));
        }
        if (replyUntil > 0 || reply.Length > 0)
            Detail("result", reply.Length == 0 ? T("see-chat") : reply, "#FFF2C9");
        if (entry.Syntax != entry.Path) Detail("usage", Usage(entry.Syntax), "#AEDBFF");
        Detail("aliases", entry.Aliases, "#AEDBFF");
        Detail("access", AccessLabel(entry, true), entry.Allowed ? "#BDE4A2" : "#FFA99E");
        Detail("roles", Roles(entry), "#EBE3D7");
        if (entry.Allowed) lines.Add(Color(T("cmd-help"), "#DDCFBB"));
        ComposeBody(gui, string.Join("<br><br>", lines), 6, 47, h-6);
    }

    // The nutrition handbook places its native toggles beside the title, above the search field.
    private void CommandFilters(GuiComposer gui, double width, string title)
    {
        double scale = RuntimeEnv.GUIScale;
        double right = width - 82;
        var titleFont = CairoFont.WhiteSmallText();
        double reserved = Math.Min(width * .24, titleFont.GetTextExtents(title).XAdvance / scale + 26);
        titleFont.UnscaledFontsize *= Math.Min(1, (reserved-22)*scale / titleFont.GetTextExtents(title).XAdvance);
        gui.AddDialogTitleBar(title, () => TryClose(), titleFont);
        bool compact = width < 580;
        string[] labels = Categories.Select(id => T((compact ? "cmd-short-" : "cmd-") + id)).ToArray();
        var font = CairoFont.WhiteDetailText();
        double buttonWidth = Math.Min((right-reserved)/labels.Length-4,
            Math.Max(64, Math.Ceiling(labels.Max(label => font.GetTextExtents(label).XAdvance) / scale) + 14));
        font.UnscaledFontsize *= Math.Min(1, (buttonWidth-(compact ? 6 : 10))*scale /
            labels.Max(label => font.GetTextExtents(label).XAdvance));
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var bounds = ElementBounds.Fixed(right+4-(labels.Length-i)*(buttonWidth+4), 4, buttonWidth, 22);
            gui.AddToggleButton(labels[i], font.Clone(), _ =>
            {
                category = index;
                commandOffset = 0;
                updateCommandList?.Invoke();
            }, bounds, "cat-" + i);
        }
    }

    private void ComposeCommands(GuiComposer gui, double w, double h)
    {
        if (selectedCommand != null) { CommandDetail(gui, selectedCommand, h); return; }
        gui.AddTextInput(Box(5, 0, w-10, 31), value =>
        {
            if (value == search) return;
            search = value;
            if (category == 0 && search.Trim().Length > 0) category = 1;
            commandOffset = 0;
            updateCommandList?.Invoke();
        }, CairoFont.TextInput().WithFontSize((float)(17*layout.Fit)), "search");
        var font = Font(15);
        gui.AddDynamicText("", font, Box(8,h-26,w-16,24), "matches");

        const double rowHeight = 58;
        double listWidth = w-40, listHeight = h-76;
        var clip = Box(5, 42, listWidth, listHeight);
        gui.AddInset(clip, 3, .85f);

        // Keep the same input and visible controls when typing, scrolling or receiving a snapshot.
        CommandEntry[] entries = [];
        int count = (int)Math.Ceiling(listHeight / rowHeight) + 1;
        var rows = new Action<CommandEntry?,double>[count];
        gui.BeginClip(clip);
        for (int i = 0; i < count; i++) rows[i] = CommandRow(gui, i, listWidth);
        gui.EndClip();
        gui.AddDynamicText("", Font(16), Box(16,55,w-60,36), "empty");
        double scale = layout.Fit * RuntimeEnv.GUIScale;
        void ScrollList(float pixels)
        {
            commandOffset = pixels / scale;
            int first = Math.Clamp((int)(commandOffset / rowHeight), 0, Math.Max(0, entries.Length-count));
            for (int index = first; index < first+count; index++)
                rows[index % count](index < entries.Length ? entries[index] : null, index*rowHeight-commandOffset);
        }
        var bar = new GuiElementScrollbar(capi, ScrollList, Box(w-28,40,20,listHeight+4));
        gui.AddInteractiveElement(bar, "scroll");
        SingleComposer = gui.Compose();
        var input = SingleComposer.GetTextInput("search");
        input.SetPlaceHolderText(T("find-command"));
        if (search.Length > 0) input.SetValue(search);

        void Filter()
        {
            for (int i = 0; i < Categories.Length; i++)
                gui.GetToggleButton("cat-" + i).SetValue(category == i);
            string query = search.Trim();
            entries = localCommands.Concat(remote?.Entries ?? []).Where(e => category switch
            {
                0 => CommandIndex.Queries.ContainsKey(e.Path),
                2 => e.Access == CommandAccess.Player,
                3 => e.Access == CommandAccess.Admin,
                4 => e.Access == CommandAccess.Custom,
                5 => e.Allowed,
                _ => true
            }).Where(e => query.Length == 0 || e.Matches(query) ||
                Describe(e).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                AccessLabel(e).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                Roles(e).Contains(query, StringComparison.OrdinalIgnoreCase))
              .OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).ToArray();

            string role = remote == null ? T("sync-commands") : Localize("role." + remote.Role, remote.Role);
            string footer = Lang.Get("vssttmod:matches", entries.Length) + "     " + role;
            gui.GetDynamicText("matches").SetNewText(Fit(footer, font, w-24));
            gui.GetDynamicText("empty").SetNewText(entries.Length == 0 ?
                T(remote == null ? "sync-commands" : "no-results") : "");
            float height = (float)clip.InnerHeight;
            float total = Math.Max(height, (float)(entries.Length*rowHeight*scale));
            float wanted = (float)Math.Clamp(commandOffset*scale, 0, total-height);
            if (bar.CurrentYPosition > 0) bar.CurrentYPosition = 0;
            bar.SetHeights(height, total);
            if (total > height) bar.CurrentYPosition = wanted;
            ScrollList(total > height ? bar.CurrentYPosition : 0);
        }
        updateCommandList = Filter;
        Filter();
    }

    private Action<CommandEntry?,double> CommandRow(GuiComposer gui, int slot, double width)
    {
        double fit = layout.Fit;
        CommandEntry? bound = null;
        GuiElementDynamicText Label(string key, int size)
        {
            var label = new GuiElementDynamicText(capi, "", Font(size),
                ElementBounds.Fixed(10*fit, 0, (width-192)*fit, 25*fit));
            gui.AddInteractiveElement(label, key+"-"+slot);
            return label;
        }
        GuiElementTextButton RowButton(string key, string title, double x, double span, Action<CommandEntry> click)
        {
            var font = Font(15);
            var button = new GuiElementTextButton(capi, T(title), font, font.Clone(), () =>
            {
                if (bound != null) click(bound);
                return true;
            }, ElementBounds.Fixed(x*fit, 0, span*fit, 31*fit));
            gui.AddInteractiveElement(button, key+"-"+slot);
            return button;
        }
        var run = RowButton("run", "run", width-242, 62, Query);
        var info = RowButton("info", "info", width-174, 66, SelectCommand);
        var insert = RowButton("type", "type", width-102, 94, Insert);
        var path = Label("path", 17);
        var hint = Label("hint", 15);
        void Place(GuiElement element, double y)
        {
            element.Bounds.fixedY = y*fit;
            element.Bounds.CalcWorldBounds();
        }
        return (entry, y) =>
        {
            Place(path, y+5);
            Place(hint, y+30);
            Place(run, y+13);
            Place(info, y+13);
            Place(insert, y+13);
            if (entry == null)
            {
                bound = null;
                run.Visible = info.Visible = insert.Visible = false;
                run.Enabled = info.Enabled = insert.Enabled = false;
                path.SetNewText("");
                hint.SetNewText("");
                return;
            }
            if (bound == entry) return;
            bound = entry;
            info.Visible = info.Enabled = insert.Visible = true;
            bool quick = CommandIndex.Queries.ContainsKey(entry.Path);
            run.Visible = quick;
            run.Enabled = quick && entry.Allowed;
            insert.Enabled = entry.Allowed;
            double available = width - (quick ? 264 : 196);
            path.SetNewText(Fit(entry.Path, path.Font, available));
            hint.SetNewText(Fit(AccessLabel(entry) + "   " + Describe(entry), hint.Font, available));
        };
    }
}
