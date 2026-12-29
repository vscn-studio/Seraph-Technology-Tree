using ProtoBuf;
using Vintagestory.API.Config;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VssttMod;

[ProtoContract]
public sealed class TreeSnapshot
{
    [ProtoMember(1)] public string Active { get; set; } = "";
    [ProtoMember(2)] public string Done { get; set; } = "";
    [ProtoMember(3)] public string Label { get; set; } = "";
    [ProtoMember(4)] public int Revision { get; set; }
    [ProtoMember(5)] public byte[]? Book { get; set; }
    [ProtoMember(6)] public int BookVersion { get; set; }
    [ProtoMember(7)] public bool CanEdit { get; set; }
    [ProtoMember(8)] public bool Saved { get; set; }
}

[ProtoContract]
public sealed class BookSave
{
    [ProtoMember(1)] public int BaseVersion { get; set; }
    [ProtoMember(2)] public byte[] Data { get; set; } = [];
}

[ProtoContract]
public sealed class BookError
{
    [ProtoMember(1)] public string Reason { get; set; } = "";
}

public sealed class TreeProgressSystem : ModSystem
{
    internal const string Channel = "vssttmod";
    private const string Key = "vssttmod:territories-v1";
    private const string NativeKey = "vssttmod:native-claims-v1";
    private NativeClaimIds native = null!;
    private const string ConfigFile = "vssttmod.json";
    private readonly Dictionary<string, Session> sessions = [];
    private const string GroundStorage = "game:groundstorage";
    private Dictionary<int, string> structures = [];
    private QuestPackFile? bookFile;
    private byte[] bookData = [];
    private int bookVersion;
    private ICoreServerAPI server = null!;
    private Targets targets = null!;
    private Territories territories = null!;
    private Ledger? ledger;
    private string active = "";
    private int budget;
    private long tick;
    internal Catalog Tree { get; private set; } = null!;

    public override void Start(ICoreAPI api) =>
        api.Network.RegisterChannel(Channel).RegisterMessageType<TreeSnapshot>()
            .RegisterMessageType<CommandRequest>().RegisterMessageType<CommandSnapshot>()
            .RegisterMessageType<BookSave>().RegisterMessageType<BookError>();

    public override void StartServerSide(ICoreServerAPI api)
    {
        server = api;
        server.Network.GetChannel(Channel).SetMessageHandler<CommandRequest>(SendCommands)
            .SetMessageHandler<BookSave>(SaveBook);
        api.Event.SaveGameLoaded += Load;
        api.Event.GameWorldSave += Save;
        api.Event.ServerRunPhase(EnumServerRunPhase.WorldReady, Initialize);
        api.Event.PlayerNowPlaying += Join;
        api.Event.PlayerDisconnect += Leave;
        api.Event.DidPlaceBlock += Place;
        api.Event.DidBreakBlock += Break;
        api.Event.DidUseBlock += Use;
        api.Event.OnEntityDeath += Kill;
        tick = api.Event.RegisterGameTickListener(Flush, 400);
    }

    private void Load()
    {
        ledger = new Ledger(server.WorldManager.SaveGame.GetData(Key));
        native = new NativeClaimIds(server.WorldManager.SaveGame.GetData(NativeKey));
    }
    private void Save()
    {
        if (ledger == null) return;
        server.WorldManager.SaveGame.StoreData(Key, ledger.Save());
        native.Reconcile(server.World.Claims.All);
        server.WorldManager.SaveGame.StoreData(NativeKey, native.Save());
    }

    private void Initialize()
    {
        var config = server.LoadModConfig<TerritoryConfig>(ConfigFile);
        if (config == null) server.StoreModConfig(config = new(), ConfigFile);
        budget = Math.Clamp(config.BlocksPerPlayerPerTick, 0, 512);
        native.Reconcile(server.World.Claims.All);
        territories = new Territories(server, config, native);
        var path = Path.Combine(GamePaths.ModConfig, "vssttmod", "questbook.json");
        byte[] starter = server.Assets.Get(new AssetLocation("vssttmod:config/starter.json")).Data;
        try
        {
            bookFile = new QuestPackFile(path);
            Install(bookFile.Load(starter), false);
        }
        catch (Exception e)
        {
            server.Logger.Error("[vssttmod] Cannot load {0}, using read-only starter. {1}", path, e);
            bookFile = null;
            Install(QuestPack.Parse(starter), false);
        }
    }

    // Build the entire index before committing anything. Failed saves keep the current book active.
    private void Install(QuestPack pack, bool persist)
    {
        var catalog = pack.Validate();
        var json = pack.Serialize();
        var compressed = QuestPack.Compress(json);
        var world = server.World;
        var blocks = world.Blocks.Where(b => b?.Code != null && !b.IsMissing);
        var next = new Targets(catalog, blocks.Select(b => (b.Code.ToString(), "block"))
            .Concat(world.Items.Where(i => i?.Code?.Domain == "immersivemaps" && !i.IsMissing).Select(i => (i.Code.ToString(), "item")))
            .Concat(world.EntityTypes.Where(e => e?.Code != null).Select(e => (e.Code.ToString(), "entity"))));
        var lookup = new Dictionary<int,string>();
        foreach (var b in blocks)
        {
            var code = b.Code.ToString();
            if (code == GroundStorage || next.Matches("structure", code)) lookup[b.Id] = code;
        }
        if (persist) bookFile!.Save(json);
        Tree = catalog;
        bookData = compressed;
        bookVersion++;
        targets = next;
        structures = lookup;
        active = Progress.Encode(targets.Active);
        server.Logger.Notification("[vssttmod] {0} cards, unavailable: {1}", Tree.Cards.Count,
            string.Join(", ", Tree.Cards.Values.Where(c => c.Event != "read" && !targets.Active.Contains(c.Id)).Select(c => c.Id)));
    }

    private bool CanEdit(IServerPlayer player) => bookFile != null && player.HasPrivilege(Privilege.controlserver);

    private void SaveBook(IServerPlayer player, BookSave request)
    {
        if (!sessions.TryGetValue(player.PlayerUID, out var session)) return;
        void Reject(string reason) => server.Network.GetChannel(Channel).SendPacket(new BookError { Reason = reason }, player);
        if (!CanEdit(player)) { Reject("edit-denied"); return; }
        if (request.BaseVersion != bookVersion) { Reject("edit-conflict"); return; }
        try { Install(QuestPack.Unpack(request.Data), true); }
        catch (Exception e)
        {
            server.Logger.Error("[vssttmod] Book save failed: {0}", e);
            Reject(e is IOException ? "edit-file-error" : "edit-invalid");
            return;
        }
        session.Saved = true;
        foreach (var client in sessions.Values) Sync(client);
    }

    private void Join(IServerPlayer player)
    {
        var session = new Session(player);
        sessions[player.PlayerUID] = session;
        Sync(session);
    }

    private void SendCommands(IServerPlayer player, CommandRequest request)
    {
        if (!sessions.TryGetValue(player.PlayerUID, out var session) ||
            Environment.TickCount64 < session.NextCommandRequest) return;
        session.NextCommandRequest = Environment.TickCount64 + 1500;
        var entries = CommandIndex.Read(server.ChatCommands, player, true, server.Server.Config,
            server.ModLoader.IsModEnabled("vsscsmod"), server.Logger);
        server.Network.GetChannel(Channel).SendPacket(new CommandSnapshot {
            Entries = entries, Role = player.Role?.Code ?? ""
        }, player);
    }

    private void Leave(IServerPlayer player) => sessions.Remove(player.PlayerUID);

    private void Flush(float dt)
    {
        if (targets == null) return;
        native.Reconcile(server.World.Claims.All);
        foreach (var session in sessions.Values) Sync(session);
    }

    private void Sync(Session session)
    {
        if (session.Player.Entity == null || targets == null || ledger == null) return;
        var here = session.Player.Entity.Pos.AsBlockPos;
        var area = territories.Resolve(session.Player, here);
        bool sendBook = session.BookVersion != bookVersion;
        bool canEdit = CanEdit(session.Player);
        bool changed = session.Area != area || sendBook || session.CanEdit != canEdit;
        if (session.Area.Key != area.Key) session.Revision++;
        session.Area = area;
        var done = ledger.Read(area);
        if (area.Allowed)
        {
            if (changed) targets.Evaluate(done);
            ObserveMap(targets, done, session.Player.InventoryManager?.ActiveHotbarSlot?.Itemstack);
            Survey(session, here, done);
        }
        if (!changed && session.Count == done.Count) return;
        session.Count = done.Count;
        server.Network.GetChannel(Channel).SendPacket(new TreeSnapshot {
            Active = active, Done = Progress.Encode(done.Where(targets.Active.Contains)),
            Label = area.LabelFor(session.Player.LanguageCode), Revision = session.Revision,
            Book = sendBook ? bookData : null, BookVersion = bookVersion, CanEdit = canEdit, Saved = session.Saved
        }, session.Player);
        session.BookVersion = bookVersion;
        session.CanEdit = canEdit;
        session.Saved = false;
    }

    // The maps extension writes the drawing only after saving and removes it on the last erased line.
    // This records work on the sheet, independently of the chief's optional territory submission.
    internal static void ObserveMap(Targets targets, HashSet<string> done, ItemStack? sheet)
    {
        if (sheet?.Item?.Code?.Domain != "immersivemaps" || sheet.StackSize != 1) return;
        string code = sheet.Item.Code.ToString();
        if (!targets.Matches("map", code) && !targets.Matches("sketch", code)) return;
        var data = sheet.Attributes;
        if (!data.HasAttribute("mapPositionX") || !data.HasAttribute("mapPositionZ") ||
            !data.HasAttribute("mapRotation") || !float.IsFinite(data.GetFloat("mapRotation")) ||
            data.GetTreeAttribute("vscncsAtlas")?.GetInt("version") == 1) return;
        targets.Observe(done, "map", code);
        if ((data.GetBytes("immersivemapsapi-drawing") ?? data.GetBytes("vsscsMapDrawing")) is { Length: > 0 })
            targets.Observe(done, "sketch", code);
    }

    // Visit the 11 x 11 x 7 neighbourhood in slices. Never request unloaded chunks.
    private void Survey(Session session, BlockPos center, HashSet<string> done)
    {
        var access = server.World.BlockAccessor;
        var pos = center.Copy();
        for (int i = 0; i < budget; i++)
        {
            int n = session.Cursor;
            session.Cursor = (n + 1) % (121 * 7);
            pos.X = center.X + n % 11 - 5;
            pos.Z = center.Z + n / 11 % 11 - 5;
            pos.Y = center.Y + n / 121 - 3;
            if (pos.Y < 0 || access.GetChunkAtBlockPos(pos) == null ||
                !structures.TryGetValue(access.GetBlockId(pos), out var code)) continue;
            if (territories.Resolve(session.Player, pos).Key != session.Area.Key) continue;
            ObservePlaced(pos, code, done);
        }
    }

    private void ObservePlaced(BlockPos pos, string code, HashSet<string> done)
    {
        targets.Observe(done, "structure", code);
        // Small vessels and tools may share one ground-storage block. Only count
        // explicitly displayable blocks, never backpacks or ordinary containers.
        if (code != GroundStorage ||
            server.World.BlockAccessor.GetBlockEntity(pos) is not IBlockEntityContainer ground) return;
        foreach (var slot in ground.Inventory)
            if (slot.Itemstack?.Block?.Code is { } displayed)
                targets.Observe(done, "ground", displayed.ToString());
    }

    private void Record(IServerPlayer? player, BlockPos pos, string action, AssetLocation? code)
    {
        if (player == null || ledger == null || targets == null || code == null) return;
        var text = code.ToString();
        bool ground = text == GroundStorage && action is "structure" or "use";
        if (!ground && !targets.Matches(action, text)) return;
        var area = territories.Resolve(player, pos);
        if (!area.Allowed) return;
        var done = ledger.Read(area);
        if (ground) ObservePlaced(pos, text, done);
        if (action != "structure" || !ground) targets.Observe(done, action, text);
    }

    private void Place(IServerPlayer player, int oldId, BlockSelection sel, ItemStack stack)
    {
        var code = server.World.BlockAccessor.GetBlock(sel.Position)?.Code;
        Record(player, sel.Position, "place", code);
        Record(player, sel.Position, "structure", code);
    }
    private void Break(IServerPlayer player, int oldId, BlockSelection sel) =>
        Record(player, sel.Position, "break", server.World.GetBlock(oldId)?.Code);
    private void Use(IServerPlayer player, BlockSelection sel) =>
        Record(player, sel.Position, "use", server.World.BlockAccessor.GetBlock(sel.Position)?.Code);
    private void Kill(Entity victim, DamageSource source) =>
        Record((source?.GetCauseEntity() as EntityPlayer)?.Player as IServerPlayer, victim.Pos.AsBlockPos, "kill", victim.Code);

    public override void Dispose()
    {
        if (server != null)
        {
            // Mod disposal precedes the final world save in Vintage Story.
            // Commit mod data while the savegame is still open, then detach events.
            Save();
            server.Event.UnregisterGameTickListener(tick);
            server.Event.SaveGameLoaded -= Load;
            server.Event.GameWorldSave -= Save;
            server.Event.PlayerNowPlaying -= Join;
            server.Event.PlayerDisconnect -= Leave;
            server.Event.DidPlaceBlock -= Place;
            server.Event.DidBreakBlock -= Break;
            server.Event.DidUseBlock -= Use;
            server.Event.OnEntityDeath -= Kill;
            sessions.Clear();
        }
        base.Dispose();
    }

    private sealed class Session(IServerPlayer player)
    {
        public readonly IServerPlayer Player = player;
        public Territory Area;
        public int Count = -1;
        public int Cursor;
        public long NextCommandRequest;
        public int Revision;
        public int BookVersion;
        public bool CanEdit, Saved;
    }
}
