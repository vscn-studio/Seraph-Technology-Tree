using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VssttMod;

public sealed class TreeClientSystem : ModSystem
{
    private ICoreClientAPI api = null!;
    private TechnologyTreeDialog? dialog;
    private Progress? progress;

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

    public override void StartClientSide(ICoreClientAPI api)
    {
        this.api = api;
        api.Input.RegisterHotKey(TechnologyTreeDialog.Hotkey, Lang.Get("vssttmod:hotkey"), GlKeys.N, HotkeyType.GUIOrOtherControls);
        BindHotkey();
        api.RegisterLinkProtocol(TechnologyLinks.Protocol, OpenTechnology);
        api.Network.GetChannel(TreeProgressSystem.Channel).SetMessageHandler<TreeSnapshot>(Receive)
            .SetMessageHandler<BookError>(packet => dialog?.SaveError(packet.Reason))
            .SetMessageHandler<CommandSnapshot>(packet => dialog?.ReceiveCommands(packet));
        api.Event.ChatMessage += Chat;
        api.Event.LeaveWorld += Reset;
    }

    private void BindHotkey() => api.Input.SetHotKeyHandler(TechnologyTreeDialog.Hotkey, _ =>
    {
        if (api.World?.Player == null) return false;
        if (dialog == null) api.ShowChatMessage(Lang.Get("vssttmod:syncing-book"));
        else dialog.Toggle();
        return true;
    });

    private void OpenTechnology(LinkTextComponent link)
    {
        if (api.World?.Player == null) return;
        if (dialog == null || dialog.Editing ||
            TechnologyLinks.Resolve(dialog.Catalog, link.Href) is not { } target) return;
        dialog.OpenAt(target.Chapter, target.Id);
    }

    private void Receive(TreeSnapshot packet)
    {
        if (packet.Book != null)
        {
            try
            {
                var pack = QuestPack.Unpack(packet.Book);
                pack.Validate();
                if (dialog == null) dialog = new TechnologyTreeDialog(api, pack, packet.BookVersion);
                else dialog.Install(pack, packet.BookVersion, packet.Saved);
                progress = null;
            }
            catch (Exception e)
            {
                api.Logger.Error("[vssttmod] Book sync failed: {0}", e);
                api.ShowChatMessage(Lang.Get("vssttmod:edit-invalid"));
                return;
            }
        }
        if (dialog == null || dialog.Version != packet.BookVersion) return;
        dialog.SetPermission(packet.CanEdit);
        var tree = dialog.Catalog;
        var next = new Progress { Active = Progress.Decode(packet.Active), Done = Progress.Decode(packet.Done), Label = packet.Label, Revision = packet.Revision };
        if (!dialog.Editing && next.NoticeSince(progress, tree) is { } message)
        {
            api.ShowChatMessage(message);
            api.Gui.PlaySound("tutorialstepsuccess", volume: .85f);
        }
        progress = next;
        dialog.Update(next);
    }

    private void Chat(int group, string message, EnumChatType type, string data) =>
        dialog?.CommandReply(message, type);

    private void Reset()
    {
        dialog?.TryClose();
        dialog?.Dispose();
        dialog = null;
        progress = null;
        if (api != null) BindHotkey();
    }

    public override void Dispose()
    {
        if (api != null)
        {
            api.Event.LeaveWorld -= Reset;
            api.Event.ChatMessage -= Chat;
            if (api.LinkProtocols.TryGetValue(TechnologyLinks.Protocol, out var handler) && handler == OpenTechnology)
                api.LinkProtocols.Remove(TechnologyLinks.Protocol);
        }
        Reset();
        base.Dispose();
    }
}
