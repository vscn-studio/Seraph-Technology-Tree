using System.Reflection;
using System.Runtime.InteropServices;
using Cairo;
using Path = System.IO.Path;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.API.Common.Entities;
using VssttMod;
using static Capture;

class Program
{
    [DllImport("kernel32", CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string path);
    static readonly string Game = Environment.GetEnvironmentVariable("VS_GAME") ?? @"D:\MVL\Release\1.22.8";
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    static QuestPack Pack => QuestPack.Parse(File.ReadAllBytes("books/seraph/questbook.json"));
    static void Main()
    {
        Directory.SetCurrentDirectory(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../")));
        Directory.CreateDirectory("artifacts");
        SetDllDirectory(Path.Combine(Game, "Lib"));
        TestLanguages.Load(".", Game);
        VerifyModels();
        VerifyLookupIndex();
        VerifyCommands();
        VerifyBookServer();
        GuiStyle.StandardFontName = "Microsoft YaHei";
        foreach (var language in new[] { "zh-cn", "en" })
        {
            Lang.ChangeLanguage(language);
            var catalog = new Catalog(Pack.Chapters.Select(ch => ch.Localized()).ToArray());
            foreach (float scale in new[] { 1f, 1.5f, 2f }) Windows(catalog, language, scale);
            Chat(catalog, language);
        }
    }

    private static void VerifyLookupIndex()
    {
        ItemStack Stack(string code, int id, bool missing = false) =>
            new(new PreviewItem { Code = new AssetLocation(code), ItemId = id, IsMissing = missing });
        Block MakeBlock(string code, int id, bool missing = false) =>
            new() { Code = new AssetLocation(code), BlockId = id, IsMissing = missing };
        GridRecipe Recipe(string output, bool enabled = true, bool show = true) => new()
        {
            Enabled = enabled, ShowInCreatedBy = show, Width = 1, Height = 1,
            ResolvedIngredients = [new CraftingRecipeIngredient { Code = new AssetLocation("game:stick"), Quantity = 1 }],
            Output = new CraftingRecipeIngredient { Code = new AssetLocation(output), Quantity = 1,
                ResolvedItemStack = new ItemStack(new PreviewItem { Code = new AssetLocation(output) }) }
        };

        var rawStacks = new ItemStack[]
        {
            Stack("other:alpha", 1),
            Stack("game:missing", 2, missing: true),
            Stack("game:chest-west", 3),
            Stack("game:chest-east", 4),
            Stack("game:CHEST-east", 5),
            Stack("game:claypot-blue-fired", 6),
            Stack("game:claypot-blue-raw", 7),
            Stack("game:claypot-red-fired", 8),
            Stack("game:toolmold-pickaxe-fired-north", 9),
            Stack("game:ore-graded-nativecopper-rich", 10),
            Stack("game:knappingsurface", 11),
            Stack("game:knappingsurface-flint", 12),
            Stack("game:chest", 13),
            Stack("modularbeds:woodbed-hay-head", 14),
            Stack("modularbeds:woodbed-feather-cover", 15),
            Stack("solo:only", 16),
            Stack("game:shared-item", 17),
            Stack("other:shared-item", 18),
        };
        var rawBlocks = new List<Block>
        {
            MakeBlock("game:blockonly-one", 101),
            MakeBlock("game:blockonly-two", 102),
            MakeBlock("game:shared-block", 103),
            MakeBlock("game:missing-block", 104, missing: true),
            MakeBlock("game:chest-block", 105),
        };
        var patterns = new[]
        {
            "game:chest-east", "Game:CHEST-EAST", "game:missing", "game:chest-*", "game:chest*",
            "game:claypot-*-fired", "game:toolmold-*-fired-*", "game:ore-*-nativecopper-*",
            "game:knappingsurface*", "modularbeds:*bed-hay*", "modularbeds:*bed-*cover*",
            "game:*", "*:*", "*:shared-item", "*:chest-*", "*:claypot-*-fired", "*:nonexistent-*",
            "game*:*", "solo:*", "solo:only", "solo:nope", "game:**", "game:z*", "game:a*"
        };

        var validStacks = rawStacks.Where(s => s?.Collectible?.Code != null && !s.Collectible.IsMissing).ToArray();
        var stackIndex = new AssetIndex<ItemStack>(validStacks, s => s.Collectible.Code, buildRangeMin: true);
        foreach (string p in patterns)
        {
            var key = new AssetLocation(p);
            var expected = validStacks.FirstOrDefault(s => Vintagestory.API.Util.WildcardUtil.Match(key, s.Collectible.Code));
            var actual = stackIndex.FindFirst(key);
            Check(ReferenceEquals(expected, actual), $"AssetIndex.FindFirst mismatch for {p}: expected {expected?.Collectible.Code}, got {actual?.Collectible.Code}");
        }
        Check(stackIndex.FindFirst(new AssetLocation("game:chest"))?.Collectible.Id == 13, "exact vs prefix distinction");
        Check(stackIndex.FindFirst(new AssetLocation("game:chest-east"))?.Collectible.Id == 4, "lowest index on case collision");
        Check(stackIndex.FindFirst(new AssetLocation("game:chest-*"))?.Collectible.Id == 3, "lowest original index for prefix wildcard");
        Check(stackIndex.FindFirst(new AssetLocation("solo:*"))?.Collectible.Id == 16, "single-item domain wildcard");

        var rawRecipes = new List<GridRecipe>
        {
            Recipe("other:alpha"),
            Recipe("game:chest-west"),
            Recipe("game:chest-east"),
            Recipe("game:chest-east"),
            Recipe("game:CHEST-east"),
            Recipe("game:claypot-blue-fired"),
            Recipe("game:claypot-blue-raw"),
            Recipe("game:claypot-red-fired"),
            Recipe("game:disabled-item", enabled: false),
            Recipe("game:hidden-item", show: false),
            Recipe("game:basket-a"),
            Recipe("game:basket-b"),
            Recipe("game:basket-c"),
            Recipe("game:basket-d"),
            Recipe("game:basket-e"),
            Recipe("game:basket-f"),
            Recipe("game:basket-g"),
            Recipe("game:basket-h"),
            Recipe("game:basket-i"),
            Recipe("game:basket-j"),
            Recipe("game:basket-k"),
            Recipe("modularbeds:woodbed-hay-head"),
            Recipe("solo:only"),
        };
        var visibleRecipes = rawRecipes.Where(QuestRecipes.Visible).ToList();
        var recipeIdx = new AssetIndex<GridRecipe>(visibleRecipes, r => r.Output!.ResolvedItemStack!.Collectible.Code, buildRangeMin: false);
        foreach (string p in patterns.Concat(["game:basket-*", "game:b*"]))
        {
            var key = new AssetLocation(p);
            var expected = visibleRecipes.Where(r => Vintagestory.API.Util.WildcardUtil.Match(key, r.Output!.ResolvedItemStack!.Collectible.Code)).ToList();
            var actual = new List<GridRecipe>();
            recipeIdx.CollectMatches(key, actual);
            Check(expected.SequenceEqual(actual), $"AssetIndex.CollectMatches mismatch for {p}: expected {expected.Count}, got {actual.Count}");
        }

        // Verify QuestItems two-phase precedence, Clear(), and reload on handbookallstacks / Blocks swap.
        var cards = new[]
        {
            new TechnologyNode("block_first", "", "B", "g", "t", "place", ["game:blockonly-*", "game:chest-east"], []),
            new TechnologyNode("handbook_hit", "", "H", "g", "t", "place", ["game:chest-*"], []),
            new TechnologyNode("all_card", "", "A", "g", "t", "all", ["block_first", "handbook_hit"], []),
            new TechnologyNode("any_card", "", "Y", "g", "t", "place", ["*:*"], []),
            new TechnologyNode("miss_card", "", "M", "g", "t", "place", ["game*:*"], []),
        };
        var testCatalog = new Catalog([new Chapter("Ch", "Th", cards)]);
        var cache = new Dictionary<string, object>();
        var worldBlocks = new List<Block>(rawBlocks);
        var worldRecipes = new List<GridRecipe>(rawRecipes);
        var world = Proxy<IClientWorldAccessor>((name, args) => name switch
        {
            "get_Blocks" => worldBlocks,
            "get_GridRecipes" => worldRecipes,
            "GetItem" => null,
            "GetBlock" => null,
            _ => null
        });
        var capi = Proxy<ICoreClientAPI>((name, args) => name switch
        {
            "get_ObjectCache" => cache,
            "get_World" => world,
            _ => null
        });
        var questItems = new QuestItems(capi, testCatalog);
        // Initially handbookallstacks is missing -> block_first falls back to blocks.
        Check(questItems.Get("block_first")?.Itemstack?.Block?.BlockId == 101, "blocks fallback when handbook missing");
        Check(questItems.Get("handbook_hit")?.Itemstack?.Block?.BlockId == 105, "blocks fallback for chest-*");
        Check(questItems.Get("any_card")?.Itemstack?.Block?.BlockId == 101, "blocks fallback for *:*");
        Check(questItems.Get("miss_card") == null, "wildcard domain game*:* does not match game");
        // Populating handbookallstacks invalidates stale slots and resolves handbook first (precedence).
        cache["handbookallstacks"] = rawStacks;
        Check(questItems.Get("block_first")?.Itemstack?.Item?.Id == 4, "handbook wins over earlier blocks-only pattern");
        Check(questItems.Get("handbook_hit")?.Itemstack?.Item?.Id == 3, "handbook chest-* lowest index");
        Check(questItems.Get("any_card")?.Itemstack?.Item?.Id == 1, "handbook *:* returns first valid stack");
        Check(questItems.Get("all_card")?.Itemstack?.Item?.Id == 4, "all card resolves first dependency");
        questItems.Clear();
        cache["handbookallstacks"] = new[] { Stack("game:chest-east", 99) };
        Check(questItems.Get("handbook_hit")?.Itemstack?.Item?.Id == 99, "Clear() and reload pick up new handbook stacks");

        // Verify QuestRecipes deduplication, reload on list replacement / count change, and Clear().
        var qr = new QuestRecipes(world);
        var multiPatternCard = new TechnologyNode("multi", "", "M", "g", "t", "place", ["game:chest-east", "game:chest-*"], []);
        var found = qr.For(multiPatternCard);
        Check(found.Length == 4 && found[0] == rawRecipes[2] && found[1] == rawRecipes[3] && found[2] == rawRecipes[4] && found[3] == rawRecipes[1],
            "QuestRecipes preserves per-pattern order and deduplicates");
        worldRecipes.Add(Recipe("game:chest-north"));
        var foundAfterAppend = qr.For(multiPatternCard);
        Check(foundAfterAppend.Length == 5 && foundAfterAppend[^1] == worldRecipes[^1], "QuestRecipes detects in-place recipe append");
        worldRecipes.Clear();
        Check(qr.For(multiPatternCard).Length == 0, "QuestRecipes returns empty after recipes cleared");
        worldRecipes.Add(Recipe("game:chest-south"));
        Check(qr.For(multiPatternCard).Length == 1, "QuestRecipes rebuilds after repopulate");
        qr.Clear();
        Check(qr.For(multiPatternCard).Length == 1, "QuestRecipes works cleanly after Clear()");

        Console.WriteLine("PASS lookup index equivalence, wildcard semantics, and lifecycle reload/cleanup");
    }

    private static void VerifyCommands()
    {
        // Build a real 1.22 command tree, including an inherited permission, root alias,
        // an administrative override, and a role granted only a mod privilege.
        var lib=Assembly.LoadFrom(Path.Combine(Game,"VintagestoryLib.dll"));
        var api=Proxy<ICoreAPI>((name,_)=>name=="get_Side"?EnumAppSide.Server:null);
        var commands=(IChatCommandApi)Activator.CreateInstance(lib.GetType("Vintagestory.Common.ChatCommandApi")!,api)!;
        commands.Create("camp").RequiresPrivilege("chat").WithAlias("c")
            .BeginSubCommand("role").RequiresPrivilege("camp.edit")
            .BeginSubCommand("list").WithRootAlias("camproles").EndSubCommand()
            .BeginSubCommand("remove").RequiresPrivilege("controlserver").EndSubCommand();
        commands.Create("vsscsmod").RequiresPrivilege("chat");
        commands.Create("vscncs").RequiresPrivilege("chat");
        var player=new Caller { CallerPrivileges=["chat","camp.edit"] };
        IPlayerRole Role(string code,string privilege) => Proxy<IPlayerRole>((name,_)=>name switch
        {
            "get_Code"=>code, "get_Privileges"=>new List<string>{privilege}, _=>null
        });
        var config=Proxy<Vintagestory.API.Server.IServerConfig>((name,_)=>name switch
        {
            "get_DefaultRoleCode"=>"survivor",
            "get_Roles"=>new List<IPlayerRole> { Role("survivor","chat"), Role("chief","camp.edit") }, _=>null
        });
        var entries=CommandIndex.Read(commands,player,true,config,true);
        using var ms=new MemoryStream();
        Check(ProtoBuf.Serializer.DeepClone(new CommandRequest()) != null,"metadata request serialization");
        ProtoBuf.Serializer.Serialize(ms,new CommandSnapshot { Role="chief", Entries=entries });
        ms.Position=0;
        var snapshot=ProtoBuf.Serializer.Deserialize<CommandSnapshot>(ms);
        Check(snapshot.Role=="chief","active role serialization");
        var index=snapshot.Entries.ToDictionary(e=>e.Path);
        Check(index["/camp"].Aliases=="/c" && index["/camp"].Access==CommandAccess.Player,"root alias");
        var list=index["/camp role list"];
        Check(list.Allowed && list.Access==CommandAccess.Custom && list.Roles=="chief" &&
            list.Required=="camp.edit" && list.Aliases=="/camproles","inherited custom permission and role");
        Check(index["/camp role remove"] is { Allowed:false, Access:CommandAccess.Admin } &&
            !index["/vsscsmod resetall"].Allowed && index["/vsscsmod cluster info"].Allowed,
            "administrative overrides and civilization command permissions");
        Console.WriteLine("PASS command registry, nested permissions, aliases, roles and network serialization");
    }

    private sealed class BookPlayer(string uid) : Vintagestory.Server.ServerPlayer(null!,
        new Vintagestory.Server.ServerWorldPlayerData { EntityPlayer = new EntityPlayer() })
    {
        public bool Privileged;
        protected override void Init() { }
        public override string PlayerUID => uid;
        public override bool HasPrivilege(string code) => Privileged && code == Privilege.controlserver;
    }

    // Exercise the real server installation, join and publish handlers with two simulated connections.
    private static void VerifyBookServer()
    {
        var mod = new TreeProgressSystem();
        void Inject(string key,object value) => mod.GetType().GetField(key,Fields)!.SetValue(mod,value);
        void Invoke(string key,params object[] args) => mod.GetType().GetMethod(key,Fields)!.Invoke(mod,args);
        var replies = new Dictionary<string,object>();
        var channel = Proxy<IServerNetworkChannel>((method,args) =>
        {
            if (method=="SendPacket")
            {
                var player=((IServerPlayer[])args[^1]!).Single();
                replies[player.PlayerUID]=args[0] is TreeSnapshot sync ? ProtoBuf.Serializer.DeepClone(sync) : args[0]!;
            }
            return null;
        });
        var network = Proxy<IServerNetworkAPI>((name,_)=>name=="GetChannel"?channel:null);
        var logger = Proxy<ILogger>((_,_)=>null);
        var world = Proxy<IServerWorldAccessor>((name,_)=>name switch
        {
            "get_Blocks"=>new List<Block>{new(){BlockId=1,Code=new AssetLocation("game:firepit-cold")}},
            "get_Items"=>new List<Item>(), "get_EntityTypes"=>new List<EntityProperties>(), _=>null
        });
        var server = Proxy<ICoreServerAPI>((name,_)=>name switch
        {
            "get_World"=>world, "get_Network"=>network, "get_Logger"=>logger, _=>null
        });
        var author = new BookPlayer("author") { Privileged=true };
        var reader = new BookPlayer("reader");
        var temp = Directory.CreateTempSubdirectory("book-server");
        try
        {
            var file = new QuestPackFile(Path.Combine(temp.FullName,"questbook.json"));
            var starter = file.Load(File.ReadAllBytes("assets/vssttmod/config/starter.json"));
            Inject("server",server);
            Inject("territories",new Territories(_=>{}));
            Inject("ledger",new Ledger());
            Inject("bookFile",file);
            Invoke("Install",starter,false);
            Invoke("Join",author);
            Invoke("Join",reader);
            Check(replies["reader"] is TreeSnapshot { CanEdit:false, BookVersion:1, Book:not null } &&
                replies["author"] is TreeSnapshot { CanEdit:true, BookVersion:1, Book:not null }, "per-player join");
            var book = Pack;
            int expectedCount = book.Validate().Cards.Count;
            var request = new BookSave { BaseVersion=1, Data=QuestPack.Compress(book.Serialize()) };
            Invoke("SaveBook",reader,request);
            Check(replies["reader"] is BookError { Reason:"edit-denied" },"reader publish denied");
            author.Privileged=false;
            Invoke("SaveBook",author,request);
            Check(replies["author"] is BookError { Reason:"edit-denied" },"revoked privilege");
            author.Privileged=true;
            Invoke("SaveBook",author,new BookSave{BaseVersion=1,Data=QuestPack.Compress("{}"u8.ToArray())});
            Check(replies["author"] is BookError { Reason:"edit-invalid" } && mod.Tree.Cards.Count==9,
                "invalid upload rejected before replacing the active catalog");
            Invoke("SaveBook",author,request);
            Check(replies["author"] is TreeSnapshot { Saved:true, BookVersion:2 } &&
                replies["reader"] is TreeSnapshot { Saved:false, BookVersion:2, Book: { } data } &&
                QuestPack.Unpack(data).Validate().Cards.Count==expectedCount &&
                mod.Tree.Cards.Count==expectedCount && file.Load([]).Validate().Cards.Count==expectedCount,
                "server broadcast, file and progress catalog agree");
            Invoke("SaveBook",author,request);
            Check(replies["author"] is BookError { Reason:"edit-conflict" }, "stale revision rejected");
            Console.WriteLine("PASS book join, privilege changes, invalid upload, publication, broadcast and conflict");
        }
        finally { temp.Delete(true); }
    }

    private static void VerifyModels()
    {
        var pack = Environment.GetEnvironmentVariable("VS_PACK");
        var tree = Pack.Validate();
        var parts = tree.Cards.Values.Select(c => c.Plan).OfType<QuestBlueprint.Plan>().Distinct()
            .SelectMany(p=>p.Stages).SelectMany(s=>s.Parts).Where(p=>p.Shape!=null).ToArray();
        int count = 0;
        foreach (var group in parts.GroupBy(p=>p.Shape!))
        {
            var loc = new AssetLocation(group.Key);
            string json;
            if (loc.Domain=="game") json=File.ReadAllText(Path.Combine(Game,"assets","survival",loc.Path));
            else
            {
                if (pack==null) continue;
                var archive=Directory.GetFiles(pack,loc.Domain+"*.zip").Single(path=>
                    !Path.GetFileName(path).Contains("debug"));
                using var zip=System.IO.Compression.ZipFile.OpenRead(archive);
                using var reader=new StreamReader(zip.GetEntry($"assets/{loc.Domain}/{loc.Path}")!.Open());
                json=reader.ReadToEnd();
            }
            var shape=Newtonsoft.Json.JsonConvert.DeserializeObject<Shape>(json)!;
            Check(shape.Elements.Length>0,group.Key);
            foreach (var path in group.SelectMany(p=>p.Elements??[]).Distinct())
            {
                var partsAtLevel=shape.Elements;
                foreach (string name in path.Split('/').TakeWhile(n=>n!="*"))
                    partsAtLevel=partsAtLevel.Single(x=>x.Name==name).Children ?? [];
                Check(partsAtLevel.Length>0, group.Key + " " + path);
            }
            count++;
        }
        Console.WriteLine($"PASS {count} installed model files and selected parts");
    }

    private sealed class ChatWindow(ICoreClientAPI api) : GuiDialog(api)
    {
        public override string ToggleKeyCombinationCode => "beginchat";
        public override double DrawOrder => 0;
    }

    private sealed class Handbook(ICoreClientAPI api) : GuiDialog(api)
    {
        public override string ToggleKeyCombinationCode => "handbook";
        public override double DrawOrder => .2;
    }

    private sealed class PreviewMod : Mod { }

    private sealed class PreviewItem : Item
    {
        public PreviewItem() : base(1) { }
        public override void OnCreatedByCrafting(ItemSlot[] slots,ItemSlot output, IRecipeBase recipe) { }
        public override string GetHeldItemName(ItemStack stack) => Code.Path;
    }

    private sealed class Ref : MeshRef { public override bool Initialized => true; }

    // Let Vintage Story compose the actual dialogs and intercept only the client services.
    static void Windows(Catalog catalog, string language, float scale)
    {
        RuntimeEnv.GUIScale = scale;
        int w = scale == 2 ? 1280 : 1920, h = scale == 2 ? 720 : 1080;
        var window = ElementBounds.Fixed(0, 0, w/scale, h/scale).WithEmptyParent();
        window.CalcWorldBounds();
        using var image = new ImageSurface(Format.Argb32, w, h);
        using var ctx = new Context(image);
        var textures = new Dictionary<int, ImageSurface>();
        var stack = new Stack<ElementBounds>();
        var rowShades = new List<(double X, double Y, double Width, double Height, bool Hover)>();
        int sequence = 0, drawn = 0, mx = -1, my = -1, blocks = 0, effects = 0;
        var uploads = new List<MultiTextureMeshRef>();
        var transforms = new List<float[]>();
        var dialogs = new List<GuiDialog>();
        var sounds = new List<string>();
        var system = new TreeProgressSystem();
        typeof(TreeProgressSystem).GetProperty("Tree", Fields)!.SetValue(system, catalog);
        var stacks = File.ReadLines("tests/fixtures/registry.txt").Where(x => !x.StartsWith('!') && !x.StartsWith('@'))
            .Select((code,i) => new ItemStack(new Block{Code=new AssetLocation(code),BlockId=i+1})).ToArray();
        var mapTargets = new Targets(catalog, [("immersivemaps:map-papyrus","item")]);
        HashSet<string> learned = [];
        var sheet = new ItemStack(new PreviewItem { Code=new AssetLocation("immersivemaps:map-papyrus") });
        void ObserveSheet() => TreeProgressSystem.ObserveMap(mapTargets, learned, sheet);
        ObserveSheet();
        Check(learned.Count==0,"blank map");
        sheet.Attributes.SetInt("mapPositionX",1);
        sheet.Attributes.SetInt("mapPositionZ",1);
        sheet.Attributes.SetFloat("mapRotation",float.NaN);
        ObserveSheet();
        Check(learned.Count==0,"invalid map");
        sheet.Attributes.SetFloat("mapRotation",0);
        ObserveSheet();
        Check(learned.SetEquals(["waymap"]),"drawn map");
        sheet.Attributes.SetBytes("immersivemapsapi-drawing",[1,2,3]);
        ObserveSheet();
        Check(learned.SetEquals(["waymap","council"]),"saved drawing");
        var cache = new Dictionary<string,object>{{"handbookallstacks",stacks}};
        var logger = Proxy<ILogger>((name,args) => {
            if (name is "Error" or "Warning" or "Debug") throw new Exception(args[0] + " " +
                string.Join(" ", args.OfType<object[]>().SelectMany(x => x)));
            return null;
        });
        var fire = File.ReadAllText(Path.Combine(Game, "assets/survival/blocktypes/wood/firepit.json"));
        var definitions = Newtonsoft.Json.Linq.JObject.Parse(fire)["particlePropertiesByType"]!["firepit-lit"]!
            .ToObject<AdvancedParticleProperties[]>()!;
        Check(definitions.Length > 0, "original firepit emitters");
        CraftingRecipeIngredient Ingredient(string code) => new() {
            Code = new AssetLocation(code), Quantity=1,
            ResolvedItemStack = new ItemStack(new PreviewItem { Code = new AssetLocation(code) })
        };
        var gridRecipes = new List<GridRecipe> {
            new() { Width=2, Height=2, Output=Ingredient("game:firestarter"),
                ResolvedIngredients=[Ingredient("game:drygrass"), Ingredient("game:stick"), Ingredient("game:stick"), null] },
            new() { Enabled=false, Output=Ingredient("game:firestarter"), ResolvedIngredients=[Ingredient("game:stick")] },
            new() { ShowInCreatedBy=false, Output=Ingredient("game:firestarter"), ResolvedIngredients=[Ingredient("game:stick")] }
        };
        for (int i=0; i<34; i++)
            gridRecipes.Add(new GridRecipe { Width=1, Height=1, Output=Ingredient("game:basket-normal-reed"),
                ResolvedIngredients=[Ingredient("game:reed-"+i)] });
        gridRecipes.Add(new GridRecipe { Width=1, Height=1, Output=Ingredient("game:basket-normal-reed"),
            ResolvedIngredients=[Ingredient("game:papyrus")] });
        foreach(string map in new[] { "map-papyrus","map-parchment","map-papyrus","paper-papyrus","charcoal-pencil" })
            gridRecipes.Add(new GridRecipe { Width=1, Height=1, Output=Ingredient("immersivemaps:"+map),
                ResolvedIngredients=[Ingredient("game:papyrus")] });
        for(int i=0;i<63;i++)
            gridRecipes.Add(new GridRecipe { Width=1, Height=1, Output=Ingredient("game:stationarybasket-"+i),
                ResolvedIngredients=[Ingredient("game:papyrus")] });
        var registeredItems = new[] { "game:flint", "game:firestarter", "immersivemaps:map-papyrus", "game:stick",
            "game:drygrass", "game:firewood", "game:clay-blue" }.Select(code =>
                (Item)new PreviewItem { Code=new AssetLocation(code) }).ToList();
        var registeredBlocks = stacks.Select(st => st.Block!).ToList();
        registeredBlocks.Add(new Block { Code = new AssetLocation("game:firepit-lit"), BlockId = 9000 });
        var world = Proxy<IClientWorldAccessor>((name,args) => name switch {
            "get_Blocks" => registeredBlocks,
            "get_Items" => registeredItems,
            "get_EntityTypes" => new List<EntityProperties> { new() { Code = new AssetLocation("game:wolf-eurasian-adult-male") } },
            "get_GridRecipes" => gridRecipes,
            "GetItem" => new PreviewItem(){Code=(AssetLocation)args[0]!},
            "GetBlock" => new Block { Code=(AssetLocation)args[0]!, BlockId=2,
                ParticleProperties=definitions },
            "get_Rand" => Random.Shared, "get_Logger" => logger, _ => null
        });
        var shader = Proxy<IShaderProgram>((method,args) => {
            if (method=="UniformMatrix" && (string)args[0]! == "modelMatrix")
                transforms.Add(((float[])args[1]!).ToArray());
            return null;
        });
        var tessellator = Proxy<ITesselatorAPI>((method,args) => {
            if (method=="TesselateBlock") args[1]=CubeMeshUtil.GetCube();
            if (method=="TesselateShape") args[2]=CubeMeshUtil.GetCube();
            return null;
        });
        var render = Proxy<IRenderAPI>((method,args) => {
            switch (method)
            {
                case "get_ScissorStack": return stack;
                case "get_FrameWidth": return w;
                case "get_FrameHeight": return h;
                case "get_CurrentActiveShader": return shader;
                case "get_CurrentProjectionMatrix": case "get_CurrentModelviewMatrix": return new Matrixf().Values;
                case "BitmapCreateFromPng": return new BitmapExternal(new MemoryStream((byte[])args[0]!), logger);
                case "PushScissor":
                    var box=(ElementBounds)args[0]!;
                    stack.Push(box);
                    ctx.Save(); ctx.Rectangle(box.renderX, box.renderY, box.InnerWidth, box.InnerHeight); ctx.Clip();
                    break;
                case "PopScissor": stack.Pop(); ctx.Restore(); break;
                case "RenderRectangle":
                    if (args[5] is int color && (color & 0xffffff)==0)
                    {
                        ctx.Save();
                        ctx.SetSourceRGBA(0,0,0, (uint)color/16777216/255d);
                        ctx.Rectangle(Convert.ToDouble(args[0]),Convert.ToDouble(args[1]),
                            Convert.ToDouble(args[3]),Convert.ToDouble(args[4]));
                        ctx.Fill(); ctx.Restore();
                    }
                    break;
                case "Render2DLoadedTexture":
                    if (args[0] is LoadedTexture loaded && textures.TryGetValue(loaded.TextureId, out var bitmap))
                    {
                        ctx.Save(); ctx.SetSourceSurface(bitmap,Convert.ToInt32(args[1]),Convert.ToInt32(args[2]));
                        ctx.Paint(); ctx.Restore();
                    }
                    break;
                case "Render2DTexture": case "Render2DTexturePremultipliedAlpha": case "RenderTexture":
                    if (args[0] is not int texture || !textures.TryGetValue(texture,out var layer)) break;
                    var b=args[1] as ElementBounds;
                    double x=b?.renderX ?? Convert.ToDouble(args[1]), y=b?.renderY ?? Convert.ToDouble(args[2]);
                    double width=b?.OuterWidth ?? Convert.ToDouble(args[3]), height=b?.OuterHeight ?? Convert.ToDouble(args[4]);
                    if (width<=0 || height<=0 || layer.Width==0 || layer.Height==0) break;
                    Check(double.IsFinite(x+y+width+height), $"invalid {method} at {x},{y} ({width} x {height})");
                    if (layer is { Width: 4, Height: 4 } or { Width: 200, Height: 10 })
                        rowShades.Add((x, y, width, height, layer.Width == 200));
                    ctx.Save(); ctx.Translate(x,y); ctx.Scale(width/layer.Width,height/layer.Height);
                    ctx.SetSourceSurface(layer,0,0); ctx.Paint(); ctx.Restore();
                    break;
                case "RenderItemstackToGui":
                    var clip=stack.Peek();
                    bool recipeSlot=Convert.ToDouble(args[3]) is 100 || Convert.ToDouble(args[3])==100*RuntimeEnv.GUIScale;
                    Check(args[0] is DummySlot && (recipeSlot || !(bool)args[9]!) &&
                        (float)args[4]! <= clip.InnerWidth*(recipeSlot ? .58 : .54)+1 &&
                        Math.Abs((double)args[1]! - clip.renderX - clip.InnerWidth/2)<2 &&
                        Math.Abs((double)args[2]! - clip.renderY - clip.InnerHeight/2)<2, "item size or scissor");
                    drawn++; break;
                case "UploadMultiTextureMesh":
                    var uploaded=new MultiTextureMeshRef([new Ref()],[1]);
                    uploads.Add(uploaded); return uploaded;
                case "RenderMultiTextureMesh": blocks++; break;
                case "UploadMesh": return new Ref();
                case "RenderMesh": effects++; break;
            }
            return null;
        });
        var protocols = new Dictionary<string,Action<LinkTextComponent>>();
        var sent = new List<string>();
        string? external = null, typed = null;
        ICoreClientAPI api = null!;
        IconUtil? icons = null;
        var gui = Proxy<IGuiAPI>((method,args) => {
            switch (method)
            {
                case "OpenLink": external=(string)args[0]!; break;
                case "get_LoadedGuis": return dialogs;
                case "RequestFocus":
                    foreach (var other in dialogs.Where(d=>d.Focused && d!=args[0])) other.UnFocus();
                    ((GuiDialog)args[0]!).Focus(); break;
                case "RegisterDialog": dialogs.AddRange((GuiDialog[])args[0]!); break;
                case "get_WindowBounds": return window;
                case "get_Icons": return icons ??= new IconUtil(api);
                case "CreateCompo":
                    ((ElementBounds)args[1]!).ParentBounds=window;
                    return Activator.CreateInstance(typeof(GuiComposer),Fields,null,[api,args[1],args[0]],null);
                case "PlaySound":
                    string path = (string)args[0]!;
                    Check(new[]{"game","survival"}.Any(dir=>File.Exists(Path.Combine(Game,"assets",dir,"sounds",path+".ogg"))),
                        "missing sound "+path);
                    sounds.Add(path); break;
                case "LoadCairoTexture": case "LoadOrUpdateCairoTexture":
                    var surface=(ImageSurface)args[0]!;
                    var copy=new ImageSurface(Format.Argb32,surface.Width,surface.Height);
                    using (var context=new Context(copy)) { context.SetSourceSurface(surface,0,0); context.Paint(); }
                    int key=++sequence;
                    textures[key]=copy;
                    if (args.Length==2) return key;
                    var dest=(LoadedTexture)args[2]!;
                    dest.TextureId=key; dest.Width=copy.Width; dest.Height=copy.Height;
                    break;
            }
            return null;
        });
        var assets = Proxy<IAssetManager>((name,args) => {
            if (name == "GetLocations") return new List<AssetLocation> {
                new("game:sounds/block/torch.ogg"), new("game:sounds/effect/anvilhit1.ogg"),
                new("other:sounds/block/torch.ogg"), new("game:sounds/block/torch.json") };
            if (name is not ("Get" or "TryGet")) return null;
            var loc=(AssetLocation)args[0]!;
            return Proxy<IAsset>((key,_) => key switch {
                "ToText" => File.ReadAllText("assets/"+loc.Domain+"/"+loc.Path),
                "get_Data" => File.ReadAllBytes(Game+"/assets/"+loc.Domain+"/"+loc.Path),
                "ToObject" => new Shape(), _ => null
            });
        });
        var events = Proxy<IClientEventAPI>((name,args) => {
            if(name=="EnqueueMainThreadTask")((Action)args[0]!)();
            return null;
        });
        var keys = new bool[512];
        var input=Proxy<IInputAPI>((method,_)=>method switch {"get_MouseX"=>mx,"get_MouseY"=>my,
            "get_KeyboardKeyStateRaw" or "get_KeyboardKeyState" => keys, _=>null});
        var previewMod = new PreviewMod();
        typeof(Mod).GetProperty("Info")!.SetValue(previewMod,new ModInfo { ModID="testmod", Name="Test Pack" });
        var loader=Proxy<IModLoader>((name,_)=>name switch {
            "get_Mods" => new Mod[] { previewMod }, "IsModEnabled" => true, "GetModSystem" => system, _ => null
        });
        BookSave? upload = null;
        var channel = Proxy<IClientNetworkChannel>((name,args) =>
        {
            if (name == "get_Connected") return true;
            if (name == "SendPacket" && args[0] is BookSave save) upload = ProtoBuf.Serializer.DeepClone(save);
            return null;
        });
        var network = Proxy<IClientNetworkAPI>((name,_) => name == "GetChannel" ? channel : null);
        object? Record(string value) { sent.Add(value); return null; }
        api=Proxy<ICoreClientAPI>((name,args) => name switch {
            "get_Network"=>network,
            "get_ClassRegistry"=>Proxy<IClassRegistryAPI>((_,_)=>null),
            "get_ElapsedMilliseconds"=>100L,
            "TriggerChatMessage" or "SendChatMessage"=>Record((string)args[0]!),
            "get_Gui"=>gui, "get_Render"=>render, "get_Input"=>input, "get_World"=>world, "get_Assets"=>assets,
            "get_Event"=>events, "get_ModLoader"=>loader, "get_Logger"=>logger, "get_ObjectCache"=>cache,
            "get_Tesselator"=>tessellator, "get_LinkProtocols"=>protocols, _=>null
        });
        using var handbook = new Handbook(api);
        using var chat = new ChatWindow(api);
        dialogs.Add(chat);
        string? openedPage = null;
        protocols["handbook"] = link => { openedPage=link.Href; handbook.TryOpen(); };
        string expectedItem="firestarter";
        protocols["handbooksearch"] = link =>
        {
            Check(link.Href == "handbooksearch://"+expectedItem, "handbook searches the displayed item");
            handbook.TryOpen();
        };
        protocols["chattype"] = link => typed = link.Href;
        var items=new QuestItems(api,catalog);
        foreach (var id in catalog.Cards.Keys) items.Render(window,id,40,40,32,.016f);
        Check(drawn==catalog.Cards.Count && items.Get("knap")!.Itemstack!.Collectible.Code.Path=="flint", "runtime icons");
        int plans=0;
        foreach (var plan in catalog.Cards.Values.Select(c => c.Plan).OfType<QuestBlueprint.Plan>().Distinct())
        {
            plans++;
            for (int i=0;i<plan.Stages.Length;i++)
            {
                var stage=plan.Stages[i];
                int start=blocks, before=effects, uploaded=uploads.Count;
                using var preview=new QuestPreview(api,window,items,"fire",plan,i,.3f,.5f);
                preview.RenderInteractiveElements(.08f);
                preview.Yaw+=.5f;
                preview.RenderInteractiveElements(.08f);
                Check(blocks-start==2*stage.Parts.Length && uploads.Count-uploaded==stage.Parts.Length &&
                    !transforms[^(stage.Parts.Length+1)].SequenceEqual(transforms[^1]), "cached, rotating block meshes "+stage.Caption);
                if (stage.Moving)
                {
                    var first = transforms.TakeLast(stage.Parts.Length).ToArray();
                    preview.RenderInteractiveElements(.08f);
                    var second = transforms.TakeLast(stage.Parts.Length).ToArray();
                    for (int j=0;j<first.Length;j++)
                        Check(first[j].SequenceEqual(second[j]) == (stage.Parts[j].Spin == QuestBlueprint.Axis.None),
                            "rotation isolated to moving components " + stage.Caption);
                    preview.Paused = true;
                    preview.RenderInteractiveElements(.08f);
                    Check(transforms.TakeLast(stage.Parts.Length).Zip(second).All(p=>p.First.SequenceEqual(p.Second)),
                        "paused drive");
                }
                Check((effects>before)==stage.Parts.Any(p=>p.Code=="game:firepit-lit"),"emitter "+stage.Caption);
            }
        }
        Check(plans>=17 && uploads.All(mesh=>mesh.Disposed), "mesh lifetime");
        using var tree=new TechnologyTreeDialog(api,Pack);
        tree.Update(new Progress { Active=[..catalog.Cards.Keys], Done=["fire","knap"], Label="Seraph" });
        tree.TryOpen();
        var left=dialogs.OfType<QuestDirectory>().Single();
        var a=left.SingleComposer.Bounds; var b2=tree.SingleComposer.Bounds;
        var layout=QuestWindowLayout.Measure(w,h,scale);
        double s=scale*layout.Fit;
        Check(a.absX>=-1 && a.absX+a.OuterWidth<b2.absX && Math.Abs(a.absY-b2.absY)<1 &&
            b2.absX+b2.OuterWidth<=w+1,$"independent dialogs {a.absX} {a.OuterWidth} {b2.absX} {b2.OuterWidth}");
        Check(Math.Abs(b2.absX - a.absX - a.OuterWidth - 12*s)<2, "compact window gap");
        var textUtil = new TextDrawUtil();
        foreach (var card in catalog.Cards.Values)
        {
            var entry = TechnologyCanvas.CardText(card.Title,card.Goal,layout.Fit);
            double width = TechnologyCanvas.TextWidth*s;
            int Lines(CairoFont font, string text) => textUtil.GetQuantityTextLines(font, text, width, EnumLinebreakBehavior.AfterWord);
            int details=Lines(entry.DetailTextFont,entry.DetailText);
            double bottom = entry.LeftOffY*scale + textUtil.GetLineHeight(entry.TitleFont) +
                entry.DetailTextOffY + 2 + details*textUtil.GetLineHeight(entry.DetailTextFont);
            Check(Lines(entry.TitleFont,entry.Title)==1 && details is 1 or 2 && bottom<TreeViewport.CardH*s-1,
                $"card text overflow {card.Id} {bottom} / {TreeViewport.CardH*s} {entry.DetailText}");
        }
        void RenderDialogs()
        {
            foreach(var d in dialogs.Where(d=>d.ShouldReceiveRenderEvents()).OrderBy(d=>d.DrawOrder).ToArray())
            {
                d.OnRenderGUI(.016f);
                if (d is not QuestWindow || d.DrawOrder <= .09) continue;
                var b = d.SingleComposer.Bounds;
                Check(b.absX >= -1 && b.absY >= -1 && b.absX+b.OuterWidth <= w+1 &&
                    b.absY+b.OuterHeight <= h+1,"editor window fits the screen");
            }
        }
        void Frame(string title)
        {
            rowShades.Clear();
            ctx.SetSourceRGB(.15,.15,.15); ctx.Paint();
            RenderDialogs();
            Check(stack.Count==0 && ctx.Status==Cairo.Status.Success,"scissor and Cairo state " + title + " " + ctx.Status);
            image.WriteToPng($"artifacts/windows-{language}-{scale}-{title}.png");
        }
        var list=left.SingleComposer.GetConfigList("chapters");
        void Row(int row, double part)
        {
            mx=(int)(list.innerBounds.absX+list.innerBounds.InnerWidth*part);
            my=(int)(list.innerBounds.absY+list.items[row].posY+list.items[row].height/2);
            var click=new MouseEvent(mx,my,EnumMouseButton.Left,0);
            left.OnMouseDown(click);
            Check(click.Handled,"directory click");
            mx=my=-1;
        }
        int collapsedRows = 1 + catalog.Chapters.Length;
        Row(1,.87); Check(list.items.Count==collapsedRows+catalog.Chapters[0].Cards.Length && list.items[1].Value=="-", "expand");
        Frame("tree");
        var cells=(Dictionary<string,GuiElementMainMenuCell>)typeof(TechnologyCanvas).GetField("cells",Fields)!
            .GetValue(tree.SingleComposer.GetElement("canvas"))!;
        Check(cells["knap"].cellEntry.DetailText.Replace("\n","").Trim() != Lang.Get("vssttmod:learned") &&
            cells["fire"].cellEntry.DetailText.StartsWith(catalog.Cards["fire"].Goal.Split(' ')[0]),"show task goal");
        mx=(int)(list.innerBounds.absX+40*s);
        my=(int)(list.innerBounds.absY+list.items[3].posY+list.items[3].height/2);
        bool CoversIcon(bool hover) => rowShades.Any(r=>r.Hover==hover && r.X<=mx && r.X+r.Width>mx+300*s &&
            my>=r.Y && my<r.Y+r.Height);
        rowShades.Clear();
        left.OnRenderGUI(.016f);
        Check(CoversIcon(true),"native hover covers icon and text");
        int iconX=mx, iconY=my;
        Row(3,.095);
        Check(tree.SelectedTask=="fire","task icon click");
        Frame("selection");
        mx=iconX; my=iconY;
        Check(CoversIcon(false) && rowShades.Count(r=>!r.Hover)==2,"expanded group and selected task");
        dialogs.OfType<QuestPageDialog>().Single().TryClose();
        Row(1,.87); Check(list.items.Count==collapsedRows && list.items[1].Value=="+", "collapse");
        Row(0,.1);
        var page=dialogs.OfType<QuestPageDialog>().Single();
        Check(!tree.ShouldReceiveRenderEvents() && page.IsOpened(),"separate introduction");
        Frame("intro");
        void ClickLink(string element, string href)
        {
            page.SingleComposer.GetRichtext(element).Components.OfType<LinkTextComponent>().Single(l=>l.Href==href).Trigger();
        }
        ClickLink("body","https://github.com/vscn-studio");
        Check(external=="https://github.com/vscn-studio","community URL");
        void Press(string key)
        {
            var button=page.SingleComposer.GetElement(key).Bounds;
            mx=(int)(button.absX+button.InnerWidth/2);
            my=(int)(button.absY+button.InnerHeight/2);
            page.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            page.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            mx=my=-1;
            page.OnRenderGUI(.016f);
        }
        tree.ReceiveCommands(new CommandSnapshot { Role="player", Entries = [
            new() { Path=".time", Allowed=true }, new() { Path="/help", Allowed=true },
            new() { Path="/land info", Allowed=true },
            new() { Path="/ban", Required="ban", Access=CommandAccess.Admin, Roles="sumod, crmod, admin",
                Syntax="/ban &lt;player name&gt; &lt;duration&gt; &lt;reason&gt;", Description="Ban a player" },
            new() { Path="/tribe invite", Syntax="/tribe invite <"+new string('a',580)+"/off>",
                Description="<a href='invalid'>example</a>", Required="tribe.manage", Access=CommandAccess.Custom, Allowed=true },
            ..Enumerable.Range(0, 864).Select(i => new CommandEntry
                { Path=$"/world {i:D3}", Allowed=true, Required="chat", Description="List test" })
        ]});
        tree.ShowCommands();
        Frame("commands");
        Check(new[] {"refresh","clear","search-button"}.All(k=>page.SingleComposer.GetElement(k)==null),
            "no separate search, clear or refresh buttons");
        Press("type-1");
        Check(sent.Count==0 && typed=="chattype:///help ","insert without running");
        chat.TryOpen();
        chat.Focus();
        Check(!left.ShouldReceiveRenderEvents() && page.ShouldReceiveMouseEvents()
            && !page.OnEscapePressed(), "chat input leaves right dialog interactive");
        chat.UnFocus();
        chat.TryClose();
        Press("run-0");
        Check(!chat.IsOpened() && page.ShouldReceiveMouseEvents() && left.ShouldReceiveMouseEvents(),
            "query keeps pointer and both windows active");
        tree.CommandReply("12:00",EnumChatType.CommandSuccess);
        Frame("reply");
        var back=page.SingleComposer.GetButton("back-list").Bounds;
        var run=page.SingleComposer.GetButton("execute").Bounds;
        var insert=page.SingleComposer.GetButton("insert").Bounds;
        Check(Math.Abs(run.absX-back.absX-back.OuterWidth-8*s)<2 &&
            Math.Abs(insert.absX-run.absX-run.OuterWidth-8*s)<2,"left-aligned detail actions");
        Press("back-list");
        Press("run-2");
        Check(sent.SequenceEqual([".time","/land info"]), "client and server queries");
        Press("back-list");
        Press("cat-1");
        var commandBounds=page.SingleComposer.Bounds;
        Check(Math.Abs(commandBounds.absY-a.absY)<1 && Math.Abs(commandBounds.OuterHeight-a.OuterHeight)<1 &&
            Math.Abs(commandBounds.OuterWidth-b2.OuterWidth)<1, "command window aligns with directory and tree");
        var listBar=(GuiElementScrollbar)page.SingleComposer.GetElement("scroll");
        mx=(int)(listBar.Bounds.absX-20*s);
        my=(int)(listBar.Bounds.absY+60*s);
        page.OnMouseWheel(new MouseWheelEventArgs { deltaPrecise=-1 });
        Check(listBar.CurrentYPosition>0, "wheel scrolls command list");
        listBar.ScrollToBottom();
        Frame("commands-bottom");
        double bottomOffset=listBar.CurrentYPosition;
        var lastRow=Enumerable.Range(0,(int)Math.Ceiling((layout.Height-76)/58)+1)
            .Single(i=>((GuiElementDynamicText)page.SingleComposer.GetElement("path-"+i)).GetText()=="/world 863");
        Press("type-"+lastRow);
        Check(typed=="chattype:///world 863 ", "bottom command button uses the visible entry");
        Press("info-"+lastRow);
        Press("back-list");
        Check(Math.Abs(((GuiElementScrollbar)page.SingleComposer.GetElement("scroll")).CurrentYPosition-bottomOffset)<1,
            "back from command detail keeps list offset");
        Press("cat-3");
        Check(!page.SingleComposer.GetButton("type-0").Enabled,"restricted commands disabled");
        var query=page.SingleComposer.GetTextInput("search");
        query.SetValue("no-such-command!");
        Check(!page.SingleComposer.GetButton("info-0").Visible,"empty search hides rows");
        query.SetValue(language=="zh-cn" ? "\u5c01\u7981" : "Ban a player");
        Check(page.SingleComposer.GetButton("info-0").Visible, "translated search restores matching row");
        Press("info-0");
        Frame("admin-detail");
        var bodyText=string.Concat(page.SingleComposer.GetRichtext("body").Components.OfType<RichTextComponent>().Select(p=>p.DisplayText));
        Check(bodyText.Contains(language=="zh-cn" ? "<\u65f6\u957f>" : "<duration>") && (language!="zh-cn" || bodyText.Contains("\u7ba1\u7406\u5458")),
            "escaped syntax and role translations");
        Check(page.SingleComposer.GetElement("execute")==null &&
            Math.Abs(page.SingleComposer.GetButton("insert").Bounds.absX-run.absX)<2,"omit unavailable query without gap");
        Press("back-list");
        page.SingleComposer.GetTextInput("search").SetValue("");
        Press("cat-4");
        Press("type-0");
        Check(typed=="chattype:///tribe invite " && sent.Count==2, "custom privilege, insert only");
        page.SingleComposer.GetTextInput("search").SetValue("tribe.manage");
        Check(page.SingleComposer.GetToggleButton("cat-4").On,"live search keeps the selected filter");
        Press("info-0");
        var customDetail=page.SingleComposer.GetRichtext("body");
        Check(customDetail.TotalHeight>0 && !customDetail.Components.OfType<LinkTextComponent>().Any() &&
            customDetail.Components.OfType<RichTextComponent>().SelectMany(part=>part.Lines)
                .All(line=>line.Bounds.X+line.Bounds.Width<=customDetail.Bounds.InnerWidth+4*s),
            "wrap long usage options and keep remote text inert");
        void OpenTask(string id)
        {
            tree.OpenAt(Array.FindIndex(catalog.Chapters,ch=>ch.Cards.Any(c=>c.Id==id)),id);
            page.OnRenderGUI(.016f);
        }
        OpenTask("waymap");
        Frame("map-products");
        Check(Enumerable.Range(0,4).All(i => page.SingleComposer.GetRichtext("product-"+i).Components.Length==2) &&
            page.SingleComposer.GetElement("product-4")==null && page.SingleComposer.GetElement("materials")==null &&
            page.SingleComposer.GetElement("recipe")==null,"list only unique outputs for multiple products");
        ClickStack("product-1",0,"immersivemaps:map-parchment");
        OpenTask("storage");
        var productBar=(GuiElementScrollbar)page.SingleComposer.GetElement("product-scroll");
        var readingBar=(GuiElementScrollbar)page.SingleComposer.GetElement("scroll");
        mx=(int)(productBar.Bounds.absX-10*s);
        my=(int)(productBar.Bounds.absY+22*s);
        page.OnMouseWheel(new MouseWheelEventArgs { deltaPrecise=-1 });
        Check(productBar.CurrentYPosition>0 && readingBar.CurrentYPosition==0,"product scrolling is independent");
        productBar.ScrollToBottom();
        mx=my=-1;
        Frame("products-bottom");
        ClickStack("products",page.SingleComposer.GetRichtext("products").Components.Length-3,"stationarybasket-62");
        tree.Continue();
        Frame("continue");
        Check(tree.SelectedTask=="workspace","skip learned tasks on the main path");
        var basketGrid=page.SingleComposer.GetRichtext("recipe").Components
            .OfType<SlideshowGridRecipeTextComponent>().Single();
        Check(basketGrid.GridRecipesAndUnnamedIngredients.Length==35 &&
            page.SingleComposer.GetElement("recipe-next")==null, "all routes to one item share a single native grid");
        var firstBasket=basketGrid.CurrentVisibleRecipe!.Recipe;
        page.OnRenderGUI(1.1f);
        Check(basketGrid.CurrentVisibleRecipe!.Recipe!=firstBasket,"native recipe rotation");
        var pausedRecipe=basketGrid.CurrentVisibleRecipe.Recipe;
        var gridBounds=page.SingleComposer.GetRichtext("recipe").Bounds;
        var gridSlot=basketGrid.BoundsPerLine.Single();
        mx=(int)(gridBounds.absX+gridSlot.X+gridSlot.Width*.8);
        my=(int)(gridBounds.absY+gridSlot.Y+gridSlot.Height*.8);
        page.OnRenderGUI(1.1f);
        Check(basketGrid.CurrentVisibleRecipe.Recipe==pausedRecipe,"hover pauses recipe rotation");
        mx=my=-1;
        Press("suggest");
        page.OnRenderGUI(.016f);
        Check(tree.SelectedTask=="split","jump between chapters");
        Check(page.SingleComposer.GetRichtext("materials").Components.Length==4 &&
            page.SingleComposer.GetElement("preview") is QuestPreview, "splitting uses tools and a model without a grid");
        tree.OpenAt(Array.FindIndex(catalog.Chapters,ch=>ch.Cards.Any(c=>c.Id=="noria")),"noria");
        Frame("noria");
        var tutorial = page.SingleComposer.GetRichtext("body");
        Check(tutorial.Components.OfType<RichTextComponent>().SelectMany(part => part.Lines)
            .All(line => line.Bounds.X + line.Bounds.Width <= tutorial.Bounds.InnerWidth + 4*s),
            "noria text wraps within the panel");
        Press("pause");
        page.OnRenderGUI(.016f);
        var noria=(QuestPreview)page.SingleComposer.GetElement("preview");
        Press("size");
        Frame("enlarged");
        var bigger=(QuestPreview)page.SingleComposer.GetElement("preview");
        Check(bigger.Paused && bigger.Bounds.InnerHeight>noria.Bounds.InnerHeight && bigger.Angle==noria.Angle,
            "expand stopped model in place");
        Press("size");
        page.OnRenderGUI(.016f);
        Check(page.SingleComposer.GetRichtext("body").TotalHeight>0, "restore instructions");
        tree.ShowChapter(0);
        tree.OnRenderGUI(.016f);
        page.TryClose();
        var canvas=tree.SingleComposer.GetElement("canvas").Bounds;
        var view=(TreeViewport)typeof(TechnologyTreeDialog).GetField("view",Fields)!.GetValue(tree)!;
        var (px,py)=view.Point("fire");
        mx=(int)(canvas.renderX+(px-view.X+90)*s);
        my=(int)(canvas.renderY+(py-view.Y+45)*s);
        var old=(view.X,view.Y);
        tree.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        tree.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        Check(page.IsOpened() && !tree.ShouldReceiveMouseEvents(),"branch opens a page");
        mx=my=-1;
        Frame("task");
        Check(double.IsFinite(page.SingleComposer.GetRichtext("body").Bounds.absY), "full tutorial visible");
        Check(page.SingleComposer.GetRichtext("materials").Components.OfType<ItemstackTextComponent>().Count()==5,
            "clickable grass, stick, firewood, firestarter and twig fire");
        void ClickStack(string element, int component, string item, int divisions=1)
        {
            var rich=page.SingleComposer.GetRichtext(element);
            var slot=rich.Components[component].BoundsPerLine.Single();
            int x=(int)(rich.Bounds.absX+slot.X+slot.Width/(2*divisions));
            int y=(int)(rich.Bounds.absY+slot.Y+slot.Height/(2*divisions));
            openedPage=null;
            expectedItem=item;
            page.OnMouseDown(new MouseEvent(x,y,EnumMouseButton.Left,0));
            page.OnMouseUp(new MouseEvent(x,y,EnumMouseButton.Left,0));
            Check(handbook.IsOpened() && page.IsOpened() && !page.ShouldReceiveMouseEvents(),"inspect "+item);
            Check(openedPage=="handbook://item-"+item, "exact handbook page "+openedPage);
            handbook.TryClose();
            left.OnRenderGUI(.016f);
            expectedItem="firestarter";
        }
        ClickStack("materials",0,"drygrass");
        Press("lookup");
        Check(handbook.IsOpened() && page.IsOpened(), "item search leaves the task open");
        handbook.TryClose();
        left.OnRenderGUI(.016f);
        Press("video");
        Check(external!=null && external.StartsWith("https://search.bilibili.com/") &&
            Uri.UnescapeDataString(external).Contains(catalog.Cards["fire"].Title), "video URL");
        Press("toggle-recipe");
        Frame("recipe");
        var grid=page.SingleComposer.GetRichtext("recipe").Components.OfType<SlideshowGridRecipeTextComponent>().Single();
        Check(grid.GridRecipesAndUnnamedIngredients.Length==1 && grid.CurrentVisibleRecipe?.Recipe==gridRecipes[0],
            "native recipe with hidden and disabled recipes excluded");
        ClickStack("recipe",0,"drygrass",3);
        ClickStack("recipe",2,"firestarter");
        Press("toggle-recipe");
        var taskBounds=page.SingleComposer.Bounds;
        var track=page.SingleComposer.GetElement("scroll").Bounds;
        var actions=page.SingleComposer.GetButton("lookup").Bounds;
        Check(track.absY+track.OuterHeight<actions.absY && actions.InnerHeight<=35*s+1 &&
            taskBounds.absX+taskBounds.OuterWidth<=w+1 && taskBounds.absX>a.absX+a.OuterWidth &&
            Math.Abs(taskBounds.OuterWidth-b2.OuterWidth)<1 && Math.Abs(taskBounds.absY-a.absY)<1 &&
            Math.Abs(taskBounds.OuterHeight-a.OuterHeight)<1, "compact aligned task and separate action row");
        ClickLink("body", "handbook://seraph-fire");
        Check(handbook.IsOpened() && page.IsOpened() && !page.ShouldReceiveMouseEvents() &&
            !left.ShouldReceiveMouseEvents() && page.DrawOrder < handbook.DrawOrder, "handbook on top");
        handbook.OnEscapePressed();
        Check(!page.OnEscapePressed() && !tree.OnEscapePressed() && !left.OnEscapePressed()
            && page.IsOpened() && page.ShouldReceiveMouseEvents(), "Escape closes only the handbook");
        left.OnRenderGUI(.016f);
        page.OnRenderGUI(.016f);
        var model = (QuestPreview)page.SingleComposer.GetElement("preview");
        var rect = model.Bounds;
        Check(rect.InnerHeight > 80 && rect.InnerWidth > 150 && model.HasStructure, "model viewport");
        mx = (int)(rect.absX + rect.InnerWidth / 2);
        my = (int)(rect.absY + rect.InnerHeight / 2);
        var yaw = model.Yaw;
        page.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        page.OnMouseMove(new MouseEvent(mx+30,my+20,EnumMouseButton.Left,0));
        page.OnMouseUp(new MouseEvent(mx+30,my+20,EnumMouseButton.Left,0));
        Check(model.Yaw != yaw,"drag structure");
        var prev = page.SingleComposer.GetElement("previous").Bounds;
        mx = (int)(prev.absX+prev.InnerWidth/2);
        my = (int)(prev.absY+prev.InnerHeight/2);
        page.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        page.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        int last = effects;
        page.OnRenderGUI(.09f);
        Check(effects==last && ((QuestPreview)page.SingleComposer.GetElement("preview")).Yaw==model.Yaw,
            "step back to unlit fire preserves angle and stops particles");
        page.OnRenderGUI(.016f);
        var body = page.SingleComposer.GetRichtext("body");
        var scroll = (GuiElementScrollbar)page.SingleComposer.GetElement("scroll");
        var y0 = body.Bounds.absY;
        scroll.OnMouseWheel(api, new MouseWheelEventArgs { deltaPrecise = -1 });
        Check(body.Bounds.absY < y0, "read lower part of the tutorial");
        double saved = body.Bounds.absY;
        ClickLink("body","handbook://seraph-fire");
        handbook.TryClose();
        Check(body.Bounds.absY==saved && page.IsOpened(),"return to scroll position");
        left.OnRenderGUI(.016f);
        Check(page.OnEscapePressed() && !left.OnEscapePressed() && !tree.OnEscapePressed(), "Escape closes only task");
        Check(tree.ShouldReceiveRenderEvents() && old==(view.X,view.Y),"return to same branch");
        sounds.Clear();
        for (int i=0;i<catalog.Chapters.Length;i++) { tree.ShowChapter(i); tree.ShowChapter(i); }
        Check(sounds.SequenceEqual(catalog.Chapters.Skip(1).Select(c=>c.Sound)),"stage sounds");
        tree.TryClose();
        Check(!left.IsOpened() && !page.IsOpened(),"paired close");
        sounds.Clear();
        var receiver=new TreeClientSystem();
        typeof(TreeClientSystem).GetField("api",Fields)!.SetValue(receiver,api);
        typeof(TreeClientSystem).GetField("dialog",Fields)!.SetValue(receiver,tree);
        void Sync(int revision,string done)=>typeof(TreeClientSystem).GetMethod("Receive",Fields)!
            .Invoke(receiver,[new TreeSnapshot{Revision=revision,Done=done}]);
        Sync(1,"knap"); Sync(2,"fire"); Sync(2,"fire"); Sync(2,"fire,knap,storage"); Sync(2,"fire,knap,storage");
        Check(sounds.SequenceEqual(["tutorialstepsuccess"]),"unlock sound");
        void Push(QuestPack data, int version, bool saved = false) =>
            typeof(TreeClientSystem).GetMethod("Receive",Fields)!.Invoke(receiver,
                [ProtoBuf.Serializer.DeepClone(new TreeSnapshot { Book=QuestPack.Compress(data.Serialize()),
                    CanEdit=true, BookVersion=version, Saved=saved, Active="sample_fire,sample_bed,sample_storage,sample_camp" })]);
        var starter=QuestPack.Parse(File.ReadAllBytes("assets/vssttmod/config/starter.json"));
        Push(starter,1);
        tree.TryOpen();
        tree.ShowChapter(0);
        Frame("starter");
        QuestWindow ActiveEditor() => dialogs.OfType<QuestWindow>().Where(d=>d.IsOpened() && d!=left)
            .MaxBy(d=>d.DrawOrder)!;
        void EditorPress(QuestWindow dialog, string key)
        {
            if (dialog == tree) dialog = ActiveEditor();
            var bounds=dialog.SingleComposer.GetElement(key).Bounds;
            mx=(int)(bounds.absX+bounds.InnerWidth/2);
            my=(int)(bounds.absY+bounds.InnerHeight/2);
            Check(dialog.ShouldReceiveMouseEvents(), "editor input " + key);
            dialog.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            if (dialog.IsOpened()) gui.RequestFocus(dialog);
            dialog.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            mx=my=-1;
            RenderDialogs();
        }
        void Choose(string code, string key = "edit-language")
        {
            var dialog = ActiveEditor();
            var menu = dialog.SingleComposer.GetDropDown(key);
            int position = Array.IndexOf(menu.listMenu.Values,code);
            Check(position >= 0, "missing dropdown row " + code);
            EditorPress(tree,key);
            Check(menu.listMenu.IsOpened,"open dropdown " + key);
            if (code=="+" && key=="edit-language") Frame("languages");
            if (code=="kill" && key=="edit-event") Frame("events");
            mx=(int)(menu.Bounds.absX+menu.Bounds.InnerWidth/2);
            my=(int)(menu.Bounds.absY+menu.Bounds.InnerHeight+(position+.5)*30*menu.listMenu.Scale*scale);
            dialog.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            gui.RequestFocus(dialog);
            if (dialog.ShouldReceiveMouseEvents()) dialog.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            mx=my=-1;
            RenderDialogs();
            Check(code=="+" ? ActiveEditor()!=dialog && menu.SelectedValue!="+" : menu.SelectedValue==code,
                "select dropdown row " + code);
            Check(ActiveEditor().ShouldReceiveKeyboardEvents(), "focus after selecting " + code);
        }
        void Tab(int index)
        {
            var dialog=ActiveEditor();
            var tabs=dialog.SingleComposer.GetHorizontalTabs("edit-tabs");
            var widths=(int[])typeof(GuiElementHorizontalTabs).GetField("tabWidths",Fields)!.GetValue(tabs)!;
            mx=(int)(tabs.Bounds.absX+(index+1)*tabs.unscaledTabSpacing*scale+widths.Take(index).Sum()+widths[index]/2);
            my=(int)(tabs.Bounds.absY+tabs.Bounds.InnerHeight/2);
            dialog.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            dialog.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
            mx=my=-1;
            RenderDialogs();
            var changed=dialog.SingleComposer.GetHorizontalTabs("edit-tabs");
            Check(changed.activeElement==index && Math.Abs(changed.Bounds.absY-tabs.Bounds.absY)<2, "switch native editor tab");
        }
        void Search(string queryText, string? expected)
        {
            ActiveEditor().SingleComposer.GetTextInput("pick-search").SetValue(queryText);
            for (int i=0; i<200 && ActiveEditor().SingleComposer.GetDynamicText("pick-count").GetText().EndsWith('…'); i++)
                ActiveEditor().OnRenderGUI(.016f);
            var found = ActiveEditor().SingleComposer.GetDynamicText("pick-code-0").GetText();
            Check(expected == null ? !ActiveEditor().SingleComposer.GetButton("pick-row-0").Visible : found==expected,
                $"search '{queryText}' found '{found}', expected '{expected}'");
        }
        void Pick(string field, string queryText, string expected)
        {
            EditorPress(tree,field+"-pick");
            Search(queryText,expected);
            EditorPress(tree,"pick-row-0");
            EditorPress(tree,"edit-confirm");
            Check(ActiveEditor().SingleComposer.GetTextInput(field).GetText()==expected,"pick into "+field);
        }
        tree.Continue();
        var lessonPage=dialogs.OfType<QuestPageDialog>().Single(d=>d.IsOpened());
        Check(lessonPage.TaskId=="author_start" && lessonPage.SingleComposer.GetRichtext("body").TotalHeight>0,
            "starter opens first tutorial");
        Frame("author");
        EditorPress(lessonPage, "edit");
        Check(tree.Editing && ActiveEditor().SingleComposer.GetTextInput("edit-title").GetText()==starter.Chapters[0].Cards[0].Title,
            "edit button on active tutorial");
        var parentForm=ActiveEditor();
        var original=parentForm.SingleComposer;
        Check(tree.SingleComposer.GetElement("canvas")!=null && !left.ShouldReceiveMouseEvents()
            && !tree.ShouldReceiveMouseEvents(), "editor keeps the tree behind the modal");
        var route=original.GetNumberInput("edit-route");
        int positionBefore=int.Parse(route.GetText());
        mx=(int)(route.Bounds.absX+route.Bounds.OuterWidth-7*scale);
        my=(int)(route.Bounds.absY+route.Bounds.OuterHeight/4);
        parentForm.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        parentForm.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        mx=my=-1;
        Check(route.IntMode && int.Parse(route.GetText())==positionBefore+1,"native guide position stepper");
        EditorPress(tree,"edit-parent-pick");
        Check(ActiveEditor()!=parentForm && !parentForm.ShouldReceiveMouseEvents(),"nested picker blocks form");
        var outside = new MouseEvent(1,1,EnumMouseButton.Left,0);
        ActiveEditor().OnMouseDown(outside);
        Check(outside.Handled, "click outside modal cannot reach the game");
        var wheel = new MouseWheelEventArgs { deltaPrecise = -1 };
        ActiveEditor().OnMouseWheel(wheel);
        Check(wheel.IsHandled,"wheel outside modal cannot reach the game");
        Search("author_branch",null);
        Check(ActiveEditor().OnEscapePressed() && !left.OnEscapePressed() && !tree.OnEscapePressed()
            && !parentForm.OnEscapePressed() && original==ActiveEditor().SingleComposer && parentForm.Focused
            && int.Parse(route.GetText())==positionBefore+1,
            "Escape cancels just the picker");
        Frame("parent-cancel");
        Choose("+");
        Check(ActiveEditor().SingleComposer.Bounds.OuterHeight<200*scale,"compact add language dialog");
        EditorPress(tree,"edit-installed");
        Check(ActiveEditor().OnEscapePressed() && !ActiveEditor().SingleComposer.GetDropDown("edit-installed").listMenu.IsOpened,
            "Escape first closes the dropdown");
        RenderDialogs();
        Choose("ja","edit-installed");
        Check(ActiveEditor().SingleComposer.GetTextInput("edit-language-code").GetText()=="ja","installed locale fills code");
        var add=ActiveEditor();
        mx=(int)(add.SingleComposer.Bounds.absX+add.SingleComposer.Bounds.OuterWidth-16*scale);
        my=(int)(add.SingleComposer.Bounds.absY+13*scale);
        add.OnMouseDown(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        add.OnMouseUp(new MouseEvent(mx,my,EnumMouseButton.Left,0));
        mx=my=-1;
        RenderDialogs();
        Check(!add.IsOpened() && parentForm.Focused && original==parentForm.SingleComposer,
            "native title bar closes just the child");
        Check(!ActiveEditor().SingleComposer.GetDropDown("edit-language").listMenu.Values.Contains("ja"),"cancel adding language");
        Tab(1);
        var article=ActiveEditor().SingleComposer.GetTextArea("edit-body");
        article.SetValue(string.Join("\n",Enumerable.Repeat("Scroll through the tutorial.",30)));
        Check(((GuiElementScrollbar)ActiveEditor().SingleComposer.GetElement("article-scroll")).CurrentYPosition>0,
            "editor scrolls with multiline caret");
        Check(parentForm.OnEscapePressed() && !tree.OnEscapePressed() && tree.Editing && !tree.EditorOpen,
            "Escape returns to the editor without applying a form");
        RenderDialogs();
        EditorPress(tree,"edit-discard");
        Check(!tree.Editing,"cancel an unapplied form");
        tree.ShowChapter(1);
        Frame("camp");
        EditorPress(tree, "edit");
        Check(tree.Editing,"title edit action");
        Frame("editor");
        var rows=left.SingleComposer.GetConfigList("chapters");
        int RowY(int n)=>(int)(rows.innerBounds.absY+rows.items[n].posY+rows.items[n].height/2);
        int dragX=(int)(rows.innerBounds.absX+65*s);
        left.OnMouseDown(new MouseEvent(dragX,RowY(2),EnumMouseButton.Left,0));
        left.OnMouseMove(new MouseEvent(dragX,RowY(1),EnumMouseButton.Left,0));
        left.OnMouseUp(new MouseEvent(dragX,RowY(1),EnumMouseButton.Left,0));
        Frame("chapters");
        Check(tree.Catalog.Chapters[0].Cards[0].Id=="sample_fire","drag a chapter");
        rows=left.SingleComposer.GetConfigList("chapters");
        left.OnMouseDown(new MouseEvent(dragX,RowY(2),EnumMouseButton.Left,0));
        left.OnMouseMove(new MouseEvent(dragX,RowY(3),EnumMouseButton.Left,0));
        left.OnMouseUp(new MouseEvent(dragX,RowY(3),EnumMouseButton.Left,0));
        Frame("reordered");
        Check(tree.Catalog.Chapters[0].Cards[1].Id=="sample_fire", "drag a directory item");
        EditorPress(left, "edit-add-chapter");
        Frame("stage");
        Check(ActiveEditor().SingleComposer.Bounds.OuterHeight<=312*scale,"compact chapter sheet");
        ActiveEditor().SingleComposer.GetTextInput("edit-name").SetValue("New stage");
        Choose("+");
        ActiveEditor().SingleComposer.GetTextInput("edit-language-code").SetValue("../bad");
        EditorPress(tree,"edit-confirm");
        Check(ActiveEditor().SingleComposer.GetElement("edit-language-code") != null,"invalid locale keeps prompt");
        Frame("invalid-language");
        ActiveEditor().SingleComposer.GetTextInput("edit-language-code").SetValue("PT_br");
        ActiveEditor().TryClose();
        Check(!dialogs.OfType<QuestWindow>().Any(d=>d.IsOpened()), "book hotkey hides modal stack");
        tree.TryOpen();
        RenderDialogs();
        Check(ActiveEditor().SingleComposer.GetTextInput("edit-language-code").GetText()=="PT_br" &&
            parentForm.SingleComposer.GetTextInput("edit-name").GetText()=="New stage","resume unfinished form and child");
        Frame("add-language");
        EditorPress(tree,"edit-confirm");
        Check(ActiveEditor().SingleComposer.GetDropDown("edit-language").SelectedValue=="pt-br","normalized language");
        ActiveEditor().SingleComposer.GetTextInput("edit-name").SetValue("Capítulo");
        ActiveEditor().SingleComposer.GetTextInput("edit-theme").SetValue("Uma aventura");
        Pick("edit-sound","torch","block/torch");
        Check(sounds.Contains("block/torch"),"preview sound");
        EditorPress(tree, "edit-apply");
        Check(tree.Catalog.Chapters.Length==3 && tree.SelectedChapter==2,"new stage");
        var rootId=tree.SelectedTask;
        EditorPress(tree, "edit-intro");
        Choose("pt-br");
        ActiveEditor().SingleComposer.GetTextArea("edit-body").SetValue("Bem-vindo");
        Frame("edit-intro");
        Choose("+");
        ActiveEditor().SingleComposer.GetTextInput("edit-language-code").SetValue("pt-BR");
        EditorPress(tree,"edit-confirm");
        Check(ActiveEditor().SingleComposer.GetDropDown("edit-language").listMenu.Values.Count(v => v=="pt-br")==1 &&
            ActiveEditor().SingleComposer.GetTextArea("edit-body").GetText()=="Bem-vindo","reuse existing language and intro");
        EditorPress(tree, "edit-apply");
        EditorPress(tree, "edit-branch");
        ActiveEditor().SingleComposer.GetTextInput("edit-title").SetValue("My branch");
        ActiveEditor().SingleComposer.GetTextInput("edit-id").SetValue("custom_branch");
        Choose("pt-br");
        ActiveEditor().SingleComposer.GetTextInput("edit-title").SetValue("Uma tarefa");
        ActiveEditor().SingleComposer.GetTextInput("edit-goal").SetValue("Objetivo");
        Choose("en");
        Check(ActiveEditor().SingleComposer.GetTextInput("edit-title").GetText()=="","blank translation independent");
        Choose("zh-cn");
        Check(ActiveEditor().SingleComposer.GetTextInput("edit-title").GetText()=="My branch","primary text retained");
        EditorPress(tree,"edit-parent-pick");
        Search("架起篝火", "sample_fire");
        EditorPress(tree,"pick-row-0");
        EditorPress(tree,"edit-cancel");
        Check(ActiveEditor().SingleComposer.GetTextInput("edit-parent").GetText()==rootId,"cancel parent selection");
        Pick("edit-icon","燧石","game:flint");
        Pick("edit-mods","TEST pack","testmod");
        Check(ActiveEditor().SingleComposer.GetDynamicText("edit-icon-name").GetText()==(language=="zh-cn" ? "燧石" : "Flint") &&
            ActiveEditor().SingleComposer.GetDynamicText("edit-mods-name").GetText()=="Test Pack","show picked names on form");
        Frame("branch");
        Tab(1);
        ActiveEditor().SingleComposer.GetTextArea("edit-body").SetValue("Start a fire.\nTake shelter.");
        Choose("pt-br");
        ActiveEditor().SingleComposer.GetTextInput("edit-prepare").SetValue("Galhos");
        ActiveEditor().SingleComposer.GetTextArea("edit-body").SetValue("Fogo");
        ActiveEditor().SingleComposer.GetTextInput("edit-result").SetValue("Calor");
        Choose("zh-cn");
        Frame("lesson");
        Tab(2);
        Choose("kill","edit-event");
        Pick("edit-codes","wolf","game:wolf-eurasian-adult-male");
        Choose("map","edit-event");
        Pick("edit-codes","papyrus","immersivemaps:map-papyrus");
        Choose("all","edit-event");
        EditorPress(tree, "edit-dependencies-pick");
        Search("author",null);
        Search("campfire","sample_fire");
        EditorPress(tree,"pick-row-0");
        Search("床铺","sample_bed");
        EditorPress(tree,"pick-row-0");
        EditorPress(tree,"pick-only");
        Frame("picker-tasks");
        EditorPress(tree,"edit-confirm");
        Check(ActiveEditor().SingleComposer.GetTextInput("edit-dependencies").GetText()=="sample_fire, sample_bed","multiple tasks");
        Choose("structure","edit-event");
        EditorPress(tree,"edit-ground");
        Check(ActiveEditor().SingleComposer.GetSwitch("edit-ground").On,"native ground storage switch");
        EditorPress(tree, "edit-apply");
        Check(!tree.Catalog.Cards.ContainsKey("custom_branch") && tree.EditorBlocked,"invalid rule retains form");
        Check(ActiveEditor().SingleComposer.GetDynamicText("form-error").GetText()==Lang.Get("vssttmod:edit-bad-codes"),
            "invalid target gives actionable feedback");
        ActiveEditor().SingleComposer.GetTextInput("edit-codes").SetValue("game:firepit-*");
        Check(ActiveEditor().SingleComposer.GetDynamicText("form-error").GetText()=="","clear outdated validation error");
        EditorPress(tree, "edit-codes-pick");
        Search("wolf",null);
        Search("game:firepit-cold","game:firepit-cold");
        EditorPress(tree,"pick-row-0");
        EditorPress(tree,"pick-only");
        EditorPress(tree,"pick-row-1");
        EditorPress(tree,"edit-confirm");
        Check(ActiveEditor().SingleComposer.GetTextInput("edit-codes").GetText()=="game:firepit-*","keep manual wildcard");
        ActiveEditor().SingleComposer.GetTextInput("edit-materials").SetValue("x:a, x:b, x:c, x:d, x:e, x:f");
        EditorPress(tree,"edit-materials-pick");
        Search("","game:flint");
        EditorPress(tree,"pick-row-0");
        Check(ActiveEditor().SingleComposer.GetDynamicText("pick-count").GetText()==Lang.Get("vssttmod:pick-limit",6),
            "material limit on seventh click");
        EditorPress(tree,"pick-clear");
        var pickerBar=(GuiElementScrollbar)ActiveEditor().SingleComposer.GetElement("pick-scroll");
        pickerBar.ScrollToBottom();
        Check(pickerBar.CurrentYPosition>0,"scroll registry list");
        Search("game:fire","game:firestarter");
        EditorPress(tree,"pick-row-0");
        EditorPress(tree,"pick-row-1");
        Frame("picker");
        EditorPress(tree,"edit-confirm");
        Pick("edit-recipes","firestarter","game:firestarter");
        Frame("rules");
        EditorPress(tree, "edit-apply");
        Check(tree.Catalog.Cards["custom_branch"].Parent==rootId && tree.Catalog.Cards["custom_branch"].GroundStorage,
            "branch has selected parent and structure option");
        EditorPress(tree, "edit-save");
        var edited=QuestPack.Unpack(upload!.Data);
        Check(upload.BaseVersion==1 && edited.Guide.Lessons.Last().Zh=="Start a fire.\nTake shelter.", "upload complete draft");
        Check(edited.Languages!.SequenceEqual(["pt-br"]) && edited.Guide.Introduction.TextIn("pt-br").Text=="Bem-vindo" &&
            edited.Chapters[2].TextIn("pt-br")==new ChapterText("Capítulo","Uma aventura") &&
            edited.Chapters[2].Cards.Last().TextIn("pt-br")==new TaskText("Uma tarefa","Objetivo") &&
            edited.Guide.Lessons.Last().TextIn("pt-br")==new LessonText("Fogo","Galhos","Calor") &&
            edited.Guide.Lessons.Last().Materials!.SequenceEqual(["game:firestarter","game:firewood"]),
            "published translations, multilingual fields and selected materials");
        Push(edited,2,true);
        Frame("published");
        Check(!tree.Editing && tree.Catalog.Cards["custom_branch"].Title=="My branch","published task survives sync");
        EditorPress(tree,"edit");
        EditorPress(left,"edit-delete-chapter");
        Frame("confirm");
        Check(ActiveEditor().SingleComposer.Bounds.OuterHeight<240*scale &&
            tree.SingleComposer.GetElement("canvas")!=null,"small confirmation over tree");
        Check(ActiveEditor().OnEscapePressed() && tree.Catalog.Chapters.Length==3 && tree.ShouldReceiveMouseEvents(),
            "Escape cancels deletion");
        RenderDialogs();
        EditorPress(left,"edit-delete-chapter");
        EditorPress(tree,"edit-confirm");
        Check(tree.Catalog.Chapters.Length==2,"delete chapter");
        Push(edited,3);
        Frame("conflict");
        Check(tree.Editing && !tree.SingleComposer.GetButton("edit-save").Enabled,"preserve stale draft without overwrite");
        EditorPress(tree,"edit-discard");
        EditorPress(tree,"edit-confirm");
        tree.SetPermission(false);
        Frame("reader");
        Check(!tree.Editing && tree.Catalog.Chapters.Length==3 && tree.SingleComposer.GetElement("edit")==null,
            "discard reloads server book and reader cannot edit");
        tree.TryClose();
        foreach(var texture in textures.Values) texture.Dispose();
        Console.WriteLine($"PASS {language} {scale}x editor, directory drag, draft and sync, {catalog.Cards.Count} icons, {plans} structures, navigation and audio");
    }

    static void Chat(Catalog catalog,string language)
    {
        string prefix="artifacts/preview-"+language;
        var notice=new Progress{Done=["fire","knap","seraph"]}.NoticeSince(new Progress(),catalog)!;
        Action<ImageSurface>? drawLink=null;
        var chat=Capture.Client(layer=>drawLink?.Invoke(layer));
        var resolved=new List<string>();
        chat.LinkProtocols["vssttmod"]=link=>resolved.Add(TechnologyLinks.Resolve(catalog,link.Href)!.Value.Id);
  foreach(var fontName in new[]{"Microsoft YaHei","SimSun","KaiTi","SimHei","DengXian","Noto Sans SC"})
  foreach(var (scale,chatWidth) in new[]{(1f,500),(1.5f,240),(2f,300)}){
    RuntimeEnv.GUIScale=scale;
    var font=CairoFont.WhiteDetailText().WithFont(fontName).WithFontSize(17);
    var parts=VtmlUtil.Richtextify(chat,notice,font);
    var bounds=ElementBounds.Fixed(0,0,chatWidth,1);
    bounds.ParentBounds=ElementBounds.Empty;
    using var rich=new GuiElementRichtext(chat,parts,bounds);
    rich.CalcHeightAndPositions();
    using var preview=new ImageSurface(Format.Argb32,(int)bounds.InnerWidth+24,(int)rich.TotalHeight+24);
    using var text=new Context(preview);
    text.SetSourceRGB(.115,.105,.09);text.Paint();
    text.Translate(12,12);
    double right=0,y=-1;
    foreach(var part in parts.Cast<RichTextComponent>()){
      foreach(var line in part.Lines.Where(l=>l.Text.Length>0)){
        var ink=part.Font.GetTextExtents(line.Text);
        double left=line.Bounds.X+ink.XBearing;
        if(y==line.Bounds.Y && left-right<1)
          throw new Exception($"Chat collision {fontName} {scale}x {line.Text} gap {left-right}");
        right=left+ink.Width;
        y=line.Bounds.Y;
      }
      if(part is LinkTextComponent link){
        drawLink=layer=>{
          text.Save();
          text.SetSourceSurface(layer,(int)link.Lines.Min(l=>l.Bounds.X),(int)link.Lines.Min(l=>l.Bounds.Y));
          text.Paint();text.Restore();
          drawLink=null;
        };
        if(scale==1 && fontName=="Microsoft YaHei")link.Trigger();
      }
      part.ComposeElements(text,preview);
    }
    if(fontName=="Microsoft YaHei")preview.WriteToPng(scale==1?$"{prefix}-chat.png":$"{prefix}-chat-{scale}.png");
  }
  Console.WriteLine($"PASS native {language} chat layout with six fonts at 1x, 1.5x and 2x");
  RuntimeEnv.GUIScale=1;
  if(!resolved.SequenceEqual(new[]{"knap","fire","seraph"}))throw new Exception("VTML protocol dispatch");
    }
}

public class Capture:DispatchProxy
{
    System.Func<string,object?[],object?> handler=null!;
    protected override object? Invoke(MethodInfo? targetMethod,object?[]? args)=>handler(targetMethod!.Name,args??[]);
    public static T Proxy<T>(System.Func<string,object?[],object?> cb) where T:class
    {
        var obj=Create<T,Capture>(); ((Capture)(object)obj).handler=cb;return obj;
    }
    public static ICoreClientAPI Client(Action<ImageSurface> paint,Action<string>? sound=null,TreeProgressSystem? system=null,
        IInputAPI? input=null,IRenderAPI? render=null)
    {
        var gui=Proxy<IGuiAPI>((name,args)=>{
            if(name=="LoadOrUpdateCairoTexture")paint((ImageSurface)args[0]!);
            if(name=="PlaySound")sound?.Invoke((string)args[0]!);
            return null;
        });
        var events=Proxy<IClientEventAPI>((name,args)=>{
            if(name=="EnqueueMainThreadTask")((Action)args[0]!)();
            return null;
        });
        var handlers=new Dictionary<string,Action<LinkTextComponent>>();
        var loader=Proxy<IModLoader>((name,args)=>name=="IsModEnabled"?true:name=="GetModSystem"?system:null);
        return Proxy<ICoreClientAPI>((name,args)=>name switch {"get_Input"=>input,"get_Render"=>render,
            "get_LinkProtocols"=>handlers,"get_Gui"=>gui,"get_Event"=>events,"get_ModLoader"=>loader,_=>null});
    }
}
