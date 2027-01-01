using System.Text.Json;
using System.Reflection;
using VssttMod;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
TestLanguages.Load(root);
var pack = QuestPack.Parse(File.ReadAllBytes(Path.Combine(root, "books/seraph/questbook.json")));
var catalog = pack.Validate();
int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception("FAILED " + name);
    passed++;
    Console.WriteLine("PASS " + name);
}
void Reject(Action action, string name)
{
    try { action(); } catch (InvalidDataException) { Check(true, name); return; }
    Check(false, name);
}
var zh = Lang.AvailableLanguages["zh-cn"].GetAllEntries();
var en = Lang.AvailableLanguages["en"].GetAllEntries();
Check(zh.Keys.ToHashSet().SetEquals(en.Keys) && zh.All(pair =>
    !string.IsNullOrWhiteSpace(pair.Value) && !string.IsNullOrWhiteSpace(en[pair.Key]) &&
    System.Text.CompositeFormat.Parse(pair.Value).MinimumArgumentCount ==
    System.Text.CompositeFormat.Parse(en[pair.Key]).MinimumArgumentCount), "matching language keys and format arguments");
Check(new[] { "hotkey", "title", "stage", "stage-count", "total-count", "overview", "syncing", "outside", "denied",
    "service-error", "claim", "tribe", "unavailable", "learned", "unlearned", "progress", "prerequisites", "requirements",
    "flavor", "related", "mods", "sharing", "branches", "chat", "chat-separator" }.All(key => zh.ContainsKey("vssttmod:" + key)),
    "complete interface translations");
Lang.ChangeLanguage("en");
var english = new Catalog(pack.Chapters.Select(c => c.Localized()).ToArray());
Lang.ChangeLanguage("zh-cn");
foreach (var chapter in catalog.Chapters)
{
    Check(!string.IsNullOrWhiteSpace(chapter.NameEn) && !string.IsNullOrWhiteSpace(chapter.ThemeEn) &&
        chapter.Localized().Name == chapter.Name, "stage translations " + chapter.Name);
}
foreach (var card in catalog.Cards.Values)
{
    var translated = english.Cards[card.Id];
    Check(card.TitleEn == translated.Title && card.GoalEn == translated.Goal &&
        card.TipEn == translated.Tip && card.FlavorEn == translated.Flavor &&
        card.Localized().Title == card.Title, "card translations " + card.Id);
}
Check(english.Chapters.SelectMany(ch => ch.Cards).All(c => ReferenceEquals(c, english.Cards[c.Id])) &&
    TechnologyLinks.For(english.Cards["knap"]).Contains(">Flint Knapping</a>"), "translated card labels agree with chat links");
Check(english.Cards.Values.Select(c => c.Title).Distinct().Count() == english.Cards.Count, "distinct English technology titles");
Check(Territory.Outside.LabelFor("en") == "Wilderness · View only" && Territory.Outside.LabelFor("zh-cn") == "野外 · 仅可浏览科技树" &&
    new Territory("vanilla:a", "A {1}", "vssttmod:claim").LabelFor("en") == "Claim · A {1}" &&
    new Territory("example:a", "A {1}").LabelFor("zh-cn") == "A {1}", "per-player language preserves territory names");
var registry = File.ReadAllLines(Path.Combine(root, "tests/fixtures/registry.txt"))
    .Select(s => s.StartsWith('!') ? (s[1..], "entity") : s.StartsWith('@') ? (s[1..], "item") : (s, "block")).ToArray();
var targets = new Targets(catalog, registry);
Check(catalog.Cards.Count == 478 && catalog.Chapters.Length == 33 && targets.Active.Count == 448, "catalog size");
Check(catalog.Chapters.All(c => !string.IsNullOrWhiteSpace(c.Sound) && c.SoundVolume is > 0 and <= 1)
    && catalog.Chapters.Select(c => c.Sound).Distinct().Count() == catalog.Chapters.Length,
    "each stage has a distinct sound and valid volume");
Check(targets.Active.SetEquals(catalog.Cards.Values.Where(c => c.Event != "read").Select(c => c.Id)),
    "every progress objective resolves in recorded pack samples");
var hearth = new HashSet<string>();
Check(!targets.Observe(hearth, "structure", "game:firepit-construct1") &&
    !targets.Observe(hearth, "structure", "betterbonfires:bonfire-ashfall-cold") &&
    targets.Observe(hearth, "structure", "betterbonfires:bonfire-hearthns-lit") &&
    hearth.SetEquals(["fire", "hearthfire"]) &&
    targets.Observe(hearth, "structure", "betterbonfires:bonfire-messns-embers") && hearth.Contains("messfire"),
    "completed bonfires count across orientations, tinder and ashes do not");
Check(targets.Observe(hearth, "structure", "betterbonfires:stonefirepit-cold") &&
    !hearth.Contains("campkitchen") && targets.Observe(hearth, "ground", "game:bowl-black-fired") &&
    hearth.Contains("campkitchen"), "stone firepit, twin hearth and displayed bowl complete the camp kitchen");
var bedding = new HashSet<string>();
Check(targets.Observe(bedding, "structure", "modularbeds:bed-unassembled-head-north") &&
    !targets.Observe(bedding, "structure", "modularbeds:bed-nailed-head-north") &&
    !targets.Observe(bedding, "structure", "modularbeds:bed-bare-head-north") &&
    bedding.SetEquals(["bedframe"]), "loose, nailed and bare frames are not sleeping places");
Check(targets.Observe(bedding, "structure", "modularbeds:bed-haypillowhay-head-north") &&
    bedding.IsSupersetOf(["bed", "bedjoin", "madebed"]) &&
    targets.Observe(bedding, "structure", "modularbeds:doublebed-feathercover-left-head-north") &&
    !bedding.Contains("bunkhouse") &&
    targets.Observe(bedding, "structure", "modularbeds:doublemattress-hay-left-head-north") &&
    bedding.Contains("bunkhouse"), "fitted beds and standalone double mattresses earn distinct credit");
var noBonfires = new Targets(catalog, registry.Where(r => !r.Item1.StartsWith("betterbonfires:")));
Check(noBonfires.Active.Contains("foothold") && !noBonfires.Active.Contains("campkitchen"),
    "the main campsite remains available without bonfires");
var pottery = new HashSet<string>();
Check(!targets.Observe(pottery, "ground", "game:claypot-blue-raw") &&
    !targets.Observe(pottery, "ground", "game:toolmold-blue-raw-axe") &&
    !targets.Observe(pottery, "ground", "vsmechanicallocks:keymold-rawblue-normal-north") &&
    targets.Observe(pottery, "ground", "game:claypot-blue-fired") &&
    targets.Observe(pottery, "ground", "bricklayers:glazedmug-raw-clear-black-checker") &&
    pottery.SetEquals(["claypot", "patternware"]) &&
    targets.Observe(pottery, "ground", "bricklayers:glazedmug-burnt-clear-black-checker") && pottery.Contains("porcelain"),
    "unfired pieces count only for the patterned blank, fired ware counts separately");
var sky = new HashSet<string>();
Check(targets.Observe(sky, "structure", "astraterra:sky-disc-wall-north") &&
    targets.Observe(sky, "structure", "astraterra:telescopetripod") && !sky.Contains("observatory") &&
    targets.Observe(sky, "structure", "astraterra:deepskytelescope") && sky.Contains("observatory"),
    "the observatory needs all three instruments");
var fieldwork = new HashSet<string>();
Check(targets.Observe(fieldwork, "structure", "primitivesurvival:firework-bamboobarrage") && fieldwork.SetEquals(["flare"]),
    "the pack's Primitive Survival fireworks earn display credit");
Check(!targets.Observe(fieldwork, "structure", "loggingmod:buckingframe-normal-north") &&
    targets.Observe(fieldwork, "structure", "loggingmod:buckingstation-normal-north") && fieldwork.IsSupersetOf(["split", "bucking"]),
    "a finished bucking station counts for both timber objectives");
var street = new HashSet<string>();
Check(targets.Observe(street, "structure", "bricklayers:stonetile-normal-andesite") && street.SetEquals(["stonefloor"]) &&
    targets.Observe(street, "structure", "bricklayers:stonetiles-dull-granite") && street.Contains("laytiles") &&
    !street.Contains("polishtiles"), "thin facings, full tiles and polished finishes have distinct goals");
foreach (string code in new[] { "stonepath-free", "stonepathslab-free", "stonepathstairs-up-north-free", "woodenpath-acacia-ns" })
    Check(targets.Observe(street, "structure", "game:" + code), "road surface " + code);
Check(!street.Contains("streets") && targets.Observe(street, "structure", "bricklayers:stonetiles-polished-granite") &&
    street.Contains("streets"), "polishing the full tile completes the street");
var yard = new HashSet<string>();
Check(!targets.Observe(yard, "structure", "vsslssmod:timberframe-crosscut") &&
    catalog.Cards["crosscut"].Recipes?.Contains("vsslssmod:timberframe-crosscut") == true,
    "craft a frame but track its oriented world block");
foreach (string code in new[] { "game:brake-north", "immersivewoodworking:sawmill-frame-north",
    "immersivewoodworking:debarker-frame-north", "immersivewoodworking:chopper-frame-north",
    "vsslssmod:timberline-rollers-west", "vsslssmod:timberline-collector-east", "vsslssmod:timberline-crosscut-north",
    "vsslssmod:timberline-feedrack-north", "vsslssmod:timberline-delimber-north" })
    Check(targets.Observe(yard, "structure", code), "timber yard equipment " + code);
Check(!yard.Contains("timberline") && !yard.Contains("woodyard") &&
    targets.Observe(yard, "structure", "vsslssmod:timberline-diverter-north") && yard.IsSupersetOf(["timberline", "woodyard"]),
    "the final diverter completes both timber milestones without a reading requirement");
var noTimber = new Targets(catalog, registry.Where(r => !r.Item1.StartsWith("vsslssmod:timberline-")));
Check(noTimber.Active.Contains("industryage") && !noTimber.Active.Contains("woodyard"), "legacy mills work without timber automation");
Check(catalog.Cards.Values.All(c => c.Event != "get"), "no inventory conditions");
var maps = new HashSet<string>();
Check(!targets.Observe(maps, "structure", "immersivemapsapi:mountedmap-papyrus") &&
    !targets.Observe(maps, "use", "vsscsmod:groundmaps") &&
    targets.Observe(maps, "map", "immersivemaps:map-parchment") && maps.SetEquals(["waymap"]) &&
    targets.Observe(maps, "sketch", "immersivemaps:map-parchment") && maps.SetEquals(["waymap","council"]),
    "paper maps and sketches replace display blocks");
Check(!new Targets(catalog, registry.Where(r=>r.Item2!="item")).Active.Contains("waymap"),
    "missing maps disable the objective");
var railway = new HashSet<string>();
foreach (var code in new[] { "yangtransport:widerails_straight-ns-metal", "yangtransport:widerails_station-ne-metal",
    "yangtransport:widerails_fork-ne-metal", "yangtransport:widerails_chain-ne-metal" })
    Check(targets.Observe(railway, "structure", code), "rail facility " + code);
Check(!railway.Contains("railhub") && targets.Observe(railway,"structure","yttextendedrails:widerails_xcrossing-ne-metal")
    && railway.Contains("railhub"), "extended crossing completes the railway hub");
var noRails = new Targets(catalog,registry.Where(x=>!x.Item1.StartsWith("yttextendedrails:")));
Check(!noRails.Active.Contains("railhub") && noRails.Active.Contains("station"), "optional junctions disable only dependent cards");
var placed = new HashSet<string>();
Check(targets.Observe(placed,"ground","game:pan-wooden") && placed.Contains("pan")
    && !targets.Observe(placed,"ground","game:chest-north"), "ground storage is opt-in");
Check(!targets.Observe(placed,"structure","game:fruitingbushcutting-beautyberry-free")
    && targets.Observe(placed,"place","game:fruitingbushcutting-beautyberry-free"), "cuttings require player placement");
Check(targets.Observe(placed,"structure","vsslssmod:wellhead") && placed.Contains("well")
    && targets.Observe(placed,"structure","vsslssmod:bathtub") && placed.Contains("bath"), "unqualified facility codes");
var book = new QuestBook(catalog, pack);
Check(book.Introduction.Cards == null && book.Introduction.Zh.Contains("vscn-studio") &&
    book.Introduction.En.Contains("slssmod"), "single bilingual introduction");
Check(book.Lessons.Keys.ToHashSet().SetEquals(catalog.Cards.Values.Where(c => c.Event != "all").Select(c => c.Id)),
    "every single objective has instructions, milestones list their objectives");
Check(book.Lessons.All(pair => pair.Value.Zh.Contains('\n') && pair.Value.En.Contains('\n') &&
    catalog.Chapters[book.Chapters[pair.Key]].Cards.Contains(catalog.Cards[pair.Key])), "steps and chapter navigation");
Check(book.Lessons["knap"].Materials?.Contains("game:knifeblade-flint") == true &&
    book.Lessons["split"].Materials?.Contains("game:axe-flint") == true &&
    book.Lessons["kiln"].Materials?.Contains("game:storagevessel-blue-raw") == true,
    "non-grid tasks show actual tools and intermediate products");
Check(book.Lessons.Values.All(l => l.Materials == null || l.Materials is { Length: >= 1 and <= 6 } &&
    l.Materials.All(code => code.Contains(':') && !code.Contains('*'))),
    "material strips contain at most six concrete codes");
foreach (var (locale, tree) in new[] { ("en", english), ("zh-cn", catalog) })
{
    Lang.ChangeLanguage(locale);
    string intro = book.Page(tree, null, _ => "", true);
    Check(!intro.Contains("vssttmod://") && QuestBook.Sites.All(s => intro.Contains("https://" + s))
        && intro.Contains("search.bilibili.com"), "intro links without task list " + locale);
    Check(book.Next(tree, null, _ => true, _ => false) == "knap" &&
        book.Next(tree, "knap", id => id != "workspace", _ => false) == "split" &&
        book.Next(tree, "split", _ => true, id => id == "fire") == "torch", "main path " + locale);
    Check(book.Lessons.All(pair =>
    {
        var body = book.Page(tree, tree.Cards[pair.Key], _ => "", true);
        return body.Contains(QuestBook.Plain(pair.Value.Prepare)) && body.Contains(QuestBook.Plain(pair.Value.Result)) &&
            pair.Value.Text.Split('\n').All(line => body.Contains(QuestBook.Plain(line)));
    }), "full instructions, materials and result in one article " + locale);

    Check(tree.Cards.Values.All(card =>
    {
        var body = book.Page(tree, card, _ => "ok", true);
        return body.Contains(card.Tip) &&
            (card.Event == "all" ? card.Codes.All(id => body.Contains("vssttmod://" + id + "\""))
                                 : body.Contains(book.Lessons[card.Id].Text.Split('\n')[0])) &&
            !book.Page(tree, card, _ => "ok", false).Contains("handbook://");
    }), "every task has its instructions or milestone links " + locale);
}
var config = JsonSerializer.SerializeToElement(pack.Guide);
var direct = new QuestBook(catalog, pack with { Guide = pack.Guide with {
    Videos = new() { ["fire"] = "BV1234567890", ["intro"] = "../invalid" } } });
Check(direct.Video(catalog.Cards["fire"]) == "https://www.bilibili.com/video/BV1234567890/" &&
    direct.Video(null).StartsWith("https://search.bilibili.com/"), "video links only accept BV identifiers");
var guided = new HashSet<string>();
foreach (var entry in config.GetProperty("MainPath").EnumerateArray())
{
    var task = catalog.Cards[entry.GetString()!];
    Check(task.Event != "all" || task.Codes.All(guided.Contains), "reachable milestone " + task.Id);
    guided.Add(task.Id);
}
var update = new Progress { Revision = 5, Done = ["fire", "knap", "storage"] };
Check(update.NoticeSince(null, catalog) == null, "no notice on first sync");
Check(update.NoticeSince(new Progress { Revision = 4 }, catalog) == null, "no notice on changing territory");
Check(update.NoticeSince(update, catalog) == null, "no notice for unchanged technology");
var message = update.NoticeSince(new Progress { Revision = 5, Done = ["storage"] }, catalog)!;
var tags = VtmlParser.Tokenize(null, message).OfType<VtmlTagToken>().ToArray();
Check(tags.Where(t => t.Name == "font").Select(t => t.Attributes["color"]).Distinct().Count() == 2,
    "chat label and progress have distinct colors");
var links = tags.Where(t => t.Name == "a").ToArray();
Check(links.Select(t => t.ContentText).SequenceEqual(["石器打制", "篝火取暖"]) &&
    links.Select(t => t.Attributes["href"]).SequenceEqual(["vssttmod://knap", "vssttmod://fire"]),
    "only new technologies link separately in tree order");
Check(new string?[] { null, "vssttmod://", "vssttmod://missing", "vssttmod://fire/other", "other://fire" }
    .All(url => TechnologyLinks.Resolve(catalog, url) == null), "ignore foreign and unknown technology links");
var escaped = TechnologyLinks.For(catalog.Cards["fire"] with { Title = "甲<乙>丙" });
Check(VtmlParser.Tokenize(null, escaped).Single() is VtmlTagToken { ContentText: "甲<乙>丙" },
    "technology link titles are plain text");
Check(catalog.Cards.Values.Select(c => c.Title).Distinct().Count() == catalog.Cards.Count,
    "technology titles identify individual cards");
var coverage = JsonSerializer.SerializeToDocument(pack.Coverage);
Check(coverage.RootElement.EnumerateArray().All(m => m.GetProperty("Note").GetString()!.Length > 8 &&
    m.GetProperty("NoteEn").GetString()!.Length > 8) && book.Notes(catalog.Cards["knap"]).Any(), "bilingual pack notes");
Check(coverage.RootElement.GetArrayLength() == 155, "155 integration entries");
Check(coverage.RootElement.EnumerateArray().All(m => m.GetProperty("Cards").EnumerateArray().All(c => catalog.Cards.ContainsKey(c.GetString()!))), "coverage references exist");
var indexedMods = coverage.RootElement.EnumerateArray().ToDictionary(
    m => m.GetProperty("ModId").GetString()!,
    m => m.GetProperty("Cards").EnumerateArray().Select(c=>c.GetString()!).ToHashSet());
Check(indexedMods.All(m => m.Value.Count > 0 && m.Value.SetEquals(
    catalog.Cards.Values.Where(c => c.Mods.Contains(m.Key)).Select(c => c.Id)))
    && catalog.Cards.Values.SelectMany(c => c.Mods).All(indexedMods.ContainsKey), "mod associations agree in both directions");
foreach (var chapter in catalog.Chapters)
{
    var layout = new TreeLayout(chapter);
    Check(layout.Positions.Count == chapter.Cards.Length, "layout " + chapter.Name);
    Check(layout.Positions.Values.Distinct().Count() == chapter.Cards.Length, "no overlapping cards " + chapter.Name);
    var viewport = new TreeViewport();
    foreach (var card in chapter.Cards)
    {
        var token = (VtmlTagToken)VtmlParser.Tokenize(null, TechnologyLinks.For(card)).Single();
        var target = TechnologyLinks.Resolve(catalog, token.Attributes["href"]);
        Check(target.HasValue && catalog.Chapters[target.Value.Chapter] == chapter && target.Value.Id == card.Id,
            "chat link resolves to chapter and card " + card.Id);
        viewport.SetLayout(layout, 460, 336, target!.Value.Id);
        var (left, top) = viewport.Point(card.Id);
        left -= viewport.X;
        top -= viewport.Y;
        viewport.Press(left + 25, top + 24);
        Check(left >= 0 && top >= 0 && left + TreeViewport.CardW <= viewport.Width &&
            top + TreeViewport.CardH <= viewport.Height && viewport.Release(left + 27, top + 25) == card.Id,
            "visible and clickable after pan " + card.Id);
    }
}

var canvas = new TreeViewport();
var firstLayout = new TreeLayout(catalog.Chapters[0]);
canvas.SetLayout(firstLayout, 460, 336, "knap");
var start = canvas.Point("knap");
double px = start.X + 100 - canvas.X, py = start.Y + 50 - canvas.Y, startY = canvas.Y;
canvas.Press(px, py);
canvas.Drag(px - 32.5, py - 19.5);
Check(canvas.X == 32.5 && canvas.Y == startY + 19.5, "continuous diagonal pan from card");
Check(canvas.Release(px, py) == null && !canvas.Holding, "returning drag cannot click card");
canvas.Press(px, py);
Check(canvas.Release(px - 31, py) == null && canvas.X == 31, "release without intermediate move");
canvas.Press(1, 1);
canvas.Drag(-5000, -5000);
Check(canvas.X == canvas.CanvasWidth - canvas.Width && canvas.Y == canvas.CanvasHeight - canvas.Height, "clamp at far corner");
canvas.Drag(-4999, -4999);
Check(canvas.X == canvas.CanvasWidth - canvas.Width - 1 && canvas.Y == canvas.CanvasHeight - canvas.Height - 1, "immediate reverse at edge");
canvas.Cancel();
Check(canvas.Release(1, 1) == null && !canvas.Holding, "focus loss cancels drag");
canvas.MoveTo(-999, -999);
canvas.Wheel(-.5, false);
Check(canvas.X == 0 && canvas.Y == 36, "vertical wheel");
canvas.Wheel(-.5, true);
Check(canvas.X == 44 && canvas.Y == 36, "horizontal wheel");
canvas.SetLayout(firstLayout, 460, 5000, null);
canvas.Wheel(-1, false);
Check(canvas.X == 132 && canvas.Y == 0, "single-axis wheel");
canvas.SetLayout(firstLayout, 5000, 5000, null);
canvas.MoveTo(1000, 1000);
Check(canvas.X == 0 && canvas.Y == 0, "no overscroll when content fits");

var pos = new BlockPos(5, 10, 15);
int fallbacks = 0;
var routing = new Territories(_ => { });
routing.Add("tribe", (_, p) => p.X == 5 ? ("a", "name", true) : null);
routing.Add("vanilla", (_, _) => { fallbacks++; return ("b", "claim", true); });
Check(routing.Resolve(null!,pos).Key == "tribe:a" && fallbacks == 0, "priority and single attribution");
Check(routing.Resolve(null!,new BlockPos(6,10,15)).Key == "vanilla:b", "miss falls through");
var denied = new Territories(_ => { });
denied.Add("tribe", (_, _) => ("a","private",false));
denied.Add("vanilla", (_, _) => throw new Exception("Must not fall through"));
Check(denied.Resolve(null!,pos) == Territory.Denied, "overlap denied stops fallback");
Check(new Territories(_=>{}).Resolve(null!,pos) == Territory.Outside, "wilderness read only");
int logs = 0;
var errors = new Territories(_ => logs++);
errors.Add("external", (_, _) => throw new Exception("Provider failure"));
errors.Add("vanilla", (_, _) => throw new Exception("Must not fall through"));
Check(errors.Resolve(null!,pos) == Territory.Error, "provider error fails closed");
errors.Resolve(null!,pos);
Check(logs == 1, "provider error logging is bounded");
bool access = true;
var changing = new Territories(_ => {});
changing.Add("external", (_, _) => ("a","name",access));
Check(changing.Resolve(null!,pos).Allowed, "access initially granted");
access = false;
Check(!changing.Resolve(null!,pos).Allowed, "revoked access applies on next lookup");
var blank = new Territories(_ => {});
blank.Add("external", (_,_) => ("","",true));
Check(blank.Resolve(null!,pos) == Territory.Error,"empty provider identity is rejected");
Reject(() => routing.Add("tribe", (_,_)=>null), "duplicate provider rejected");
var namespaced = new Territories(_=>{});
namespaced.Add("external",(_,_)=>("a","name",true));
Check(namespaced.Resolve(null!,pos).Key != routing.Resolve(null!,pos).Key, "provider identity namespaces");

var ledger = new Ledger();
var a = new Territory("tribe:a", "old name");
var b = new Territory("tribe:b", "same name");
Check(targets.Observe(ledger.Read(a),"structure","game:firepit-cold"),"facility observation");
Check(ledger.Read(a).Contains("fire"),"progress saved to owning territory");
Check(!ledger.Read(b).Contains("fire"), "different territory isolation");
Check(ReferenceEquals(ledger.Read(a),ledger.Read(new Territory(a.Key,"new name"))), "rename and member sharing");
var again = new Ledger(ledger.Save());
Check(again.Read(a).SetEquals(ledger.Read(a)),"world save round trip");
Check(again.Read(b).Count == 0,"world save preserves isolation");
var outside = again.Read(Territory.Outside);outside.Add("fire");
Check(again.Read(Territory.Outside).Count == 0,"no durable wilderness progress");
Check(!targets.Observe(ledger.Read(a),"get","game:firepit-cold"),"inventory events cannot unlock");
Check(!targets.Observe(ledger.Read(a),"use","game:firepit-cold"),"wrong event cannot unlock");
var done = new HashSet<string>{"fire","storage","bed"};
targets.Evaluate(done);
Check(done.Contains("foothold"),"multi-facility milestone");
Check(!targets.Observe(done,"structure","game:firepit-cold"),"repeated evidence is idempotent");

var vanilla = new LandClaim
{
    OwnedByPlayerUid = "owner",
    Areas = [new Cuboidi(1,2,3,10,12,13)],
    Description = "old"
};
var identities = new NativeClaimIds();
identities.Reconcile([vanilla]);
string original = identities.Id(vanilla, 0);
vanilla.Description = "new";
vanilla.Areas.Add(new Cuboidi(20,2,3,25,12,13));
Check(identities.Id(vanilla,0) == original,"vanilla rename and appended-area expansion");
Check(identities.Id(vanilla,1) != original,"vanilla dimension isolation");
vanilla.OwnedByPlayerUid = "other";
Check(identities.Id(vanilla,0) != original,"vanilla ownership isolation");

var restoredClaim = new LandClaim { OwnedByPlayerUid = "other", Areas = vanilla.Areas.ToList() };
identities.Reconcile([vanilla]);
var restoredIds = new NativeClaimIds(identities.Save());
restoredIds.Reconcile([restoredClaim]);
Check(restoredIds.Id(restoredClaim,0) == identities.Id(vanilla,0), "native identity survives restart");
string beforeResize = restoredIds.Id(restoredClaim,0);
restoredClaim.Areas[0] = new Cuboidi(0,1,2,20,22,23);
restoredIds.Reconcile([restoredClaim]);
Check(restoredIds.Id(restoredClaim,0) == beforeResize, "in-place native resize preserves identity");
restoredIds.Reconcile([]);
var rebuilt = new LandClaim { OwnedByPlayerUid = "other", Areas = restoredClaim.Areas.ToList() };
restoredIds.Reconcile([rebuilt]);
Check(restoredIds.Id(rebuilt,0) != beforeResize,"deleted and recreated native claim is distinct");
var twin = new LandClaim { OwnedByPlayerUid = "other", Areas = rebuilt.Areas.ToList() };
restoredIds.Reconcile([rebuilt,twin]);
Check(restoredIds.Id(twin,0) != restoredIds.Id(rebuilt,0), "same-owner overlapping native claims are isolated");
var permissions = new LandClaim { OwnedByPlayerUid = "owner" };
Check(Territories.CanBuild(permissions, "owner", []), "native owner builds");
Check(!Territories.CanBuild(permissions, "visitor", []), "native visitor denied");
permissions.AllowUseEveryone = true;
permissions.PermittedPlayerUids["visitor"] = EnumBlockAccessFlags.Use;
Check(!Territories.CanBuild(permissions, "visitor", []), "use-only grant cannot record technology");
permissions.PermittedPlayerUids["visitor"] = EnumBlockAccessFlags.BuildOrBreak;
Check(Territories.CanBuild(permissions, "visitor", []), "explicit player building grant");
permissions.OwnedByPlayerGroupUid = 5;
Check(Territories.CanBuild(permissions, "member", [5]), "native group owner builds");
permissions.PermittedPlayerGroupIds[9] = EnumBlockAccessFlags.BuildOrBreak;
Check(Territories.CanBuild(permissions, "allied", [9]), "explicit group building grant");
permissions.PermittedPlayerGroupIds[10] = EnumBlockAccessFlags.Traverse;
Check(!Territories.CanBuild(permissions, "guest", [10]), "traverse-only group grant denied");
string custom = JsonSerializer.Serialize(new[] { new Chapter("test","",[
 new("combined","","combined","","","all",["wild"],[]),
 new("wild","","wild","","","structure",["test:foo*"],[])
])});
Catalog Custom(string json) => new(JsonSerializer.Deserialize<Chapter[]>(json)!);
var small = Custom(custom);
var originalTitle = small.Cards["wild"].Title;
Check(small.Cards["wild"].Localized().Title == originalTitle, "custom cards keep their text without translation keys");
var match = new Targets(small,[("test:foobar-1","block"),("test:food-2","item")]);
var evidence = new HashSet<string>();
Check(match.Active.SetEquals(["wild","combined"]),"wildcard prefixes and order independent milestones");
match.Observe(evidence,"structure","test:foobar-1");
Check(evidence.SetEquals(["wild","combined"]),"order independent milestone completion");
var domainWildcard = new Targets(Custom(custom.Replace("test:foo*", "*:foo*")),[("different:foobar-1","block")]);
Check(domainWildcard.Active.Contains("wild"),"wildcard domains resolve");
var absent = new Targets(small,[]);
Check(absent.Active.Count == 0,"missing optional assets disable dependent milestone");
var circular = custom.Replace("[\"wild\"]","[\"combined\"]");
Reject(()=>Custom(circular),"cyclic milestone rejected");
var bad = custom.Replace("\"test:foo*\"","\"test:foo*\"").Replace("\"structure\"","\"get\"");
Reject(()=>Custom(bad),"inventory catalog rule rejected");
var parentCycle = JsonSerializer.Serialize(new[] {new Chapter("bad","",[
 new("x","y","X","","","structure",["test:a"],[]), new("y","x","Y","","","structure",["test:b"],[])
])});
Reject(()=>Custom(parentCycle),"parent cycle rejected");
Check(Progress.Decode(Progress.Encode(["z","a","z"])).SetEquals(["a","z"]),"network progress encoding");
var starterBytes = File.ReadAllBytes(Path.Combine(root, "assets/vssttmod/config/starter.json"));
var starter = QuestPack.Parse(starterBytes);
var starterTree = starter.Validate();
var starterBook = new QuestBook(starterTree, starter);
var starterTargets = new Targets(starterTree, registry);
Check(starterTargets.Active.SetEquals(["sample_fire", "sample_storage", "sample_bed", "sample_camp"]) &&
    starterBook.Lessons.Count == starterTree.Cards.Count && !starterBook.HasVideo(null),
    "starter reading chapters and live example");
var camp = new HashSet<string>();
foreach (var code in new[] { "game:firepit-cold", "game:chest-north", "game:bed-wood-head-north" })
    starterTargets.Observe(camp, "structure", code);
Check(camp.SetEquals(starterTargets.Active), "camp example works with vanilla targets");
var moved = starter.MoveChapter(1, 0).MoveCard(0, 0, 1);
Check(moved.Chapters[0].Cards[1].Id == "sample_fire" && starter.Chapters[1].Cards[0].Id == "sample_fire",
    "reordering leaves server snapshot intact");
var deleted = moved.Delete(0, "sample_camp").Delete(0, "sample_fire");
Check(deleted.Validate().Cards["sample_bed"].Parent == "" && deleted.Guide.MainPath!.Length == 7 &&
    deleted.Guide.Lessons.Length == 7, "delete repairs parent and guide references");
Reject(() => moved.Delete(0, "sample_bed"), "do not silently weaken another milestone");
Reject(() => starter.Delete(0, null).Delete(0, null), "last chapter retained");
var detached = starter.Delete(0, null);
Check(detached.Validate().Cards.Count == 4 && detached.Guide.MainPath!.Length == 4, "delete chapter");
var shared = book.Lessons.First(kv => kv.Value.Cards!.Length > 1);
var changed = pack.SetCard(book.Chapters[shared.Key], catalog.Cards[shared.Key],
    shared.Value with { Zh = "独立教程" }, 1);
var edited = new QuestBook(changed.Validate(), changed);
Check(edited.Lessons[shared.Key].Zh == "独立教程" && changed.Guide.MainPath![0] == shared.Key &&
    shared.Value.Cards!.Where(id => id != shared.Key).All(id => edited.Lessons[id].Zh == shared.Value.Zh),
    "editing one tutorial preserves other cards sharing its lesson");
var bytes = QuestPack.Compress(changed.Serialize());
var copied = QuestPack.Unpack(bytes);
Check(copied.Validate().Cards.Count == catalog.Cards.Count && copied.Coverage!.Length == pack.Coverage!.Length &&
    copied.Guide.Lessons.Last().Zh == "独立教程" && copied.Chapters[0].Cards[1].Plan!.Stages.Length == 3 &&
    copied.Serialize().SequenceEqual(changed.Serialize()), "compressed bilingual book round trip");
Check(BookLanguage.Normalize(" PT_br ") == "pt-br" && BookLanguage.Valid("es-419") &&
    BookLanguage.Valid("zh-hant-tw") && !BookLanguage.Valid("xx--bad") && !BookLanguage.Valid("a/b"),
    "language code normalization and validation");
var fireTask = starterTree.Cards["sample_fire"];
var ptTask = fireTask.WithText("pt", new("Fogueira", "Acenda uma fogueira"))
    .WithText("pt-br", new("Montar uma fogueira"));
var ptLesson = starterBook.Lessons[fireTask.Id].WithText("pt", new("Como fazer", "Grama", "Fogo"));
var ptStage = starter.Chapters[1].WithText("pt", new("Primeira noite"));
var translatedPack = starter.SetChapter(1, ptStage).SetCard(1, ptTask, ptLesson, 6);
translatedPack = translatedPack with { Guide = translatedPack.Guide with
    { Introduction = starterBook.Introduction.WithText("pt-br", new("Bem-vindo")) }, Languages = ["ja"] };
var received = QuestPack.Unpack(QuestPack.Compress(translatedPack.Serialize()));
received.Validate();
Check(received.LanguageCodes().ToHashSet().SetEquals(["zh-cn","en","pt","pt-br","ja"]) &&
    fireTask.Translations == null && starterBook.Introduction.Translations == null, "book-wide languages without mutating source");
Lang.ChangeLanguage("pt-BR");
var localized = new Catalog(received.Chapters.Select(ch => ch.Localized()).ToArray());
var translatedBook = new QuestBook(localized, received);
Check(localized.Chapters[1].Name == "Primeira noite" && localized.Chapters[1].Theme == ptStage.ThemeEn &&
    localized.Cards[fireTask.Id] is { Title: "Montar uma fogueira", Goal: "Acenda uma fogueira" } translatedFire &&
    translatedFire.Tip == fireTask.TipEn && translatedBook.Introduction.Text == "Bem-vindo" &&
    translatedBook.Lessons[fireTask.Id] is { Text: "Como fazer", Prepare: "Grama", Result: "Fogo" },
    "exact, base language and English fallback per field after publication");
Lang.ChangeLanguage("zh-tw");
Check(ptTask.Localized().Title == fireTask.Title &&
    ptTask.WithText("zh-tw", new("營火")).Localized().Title == "營火", "regional Chinese with default fallback");
Lang.ChangeLanguage("zh-cn");
var partial = shared.Value.WithText("ja", new("別の説明"));
var splitBook = pack.SetCard(book.Chapters[shared.Key], catalog.Cards[shared.Key], partial, 1);
Check(splitBook.Guide.Lessons.Single(l => l.Cards!.Contains(shared.Key)).TextIn("ja").Text == "別の説明" &&
    shared.Value.Translations == null && splitBook.Guide.Lessons.Last().Cards!.Length == 1, "translation isolates shared lesson");
Reject(() => (starter with { Languages = ["bad/code"] }).Validate(), "malformed language code");
Reject(() => (starter with { Languages = ["fr","fr"] }).Validate(), "duplicate language code");
Reject(() => starter.SetChapter(1, ptStage with { Translations = new() { ["en"] = new("Conflict") } }).Validate(),
    "reject overrides of built-in fields");
Reject(() => (starter with { Guide = starter.Guide with { Introduction = starterBook.Introduction with
    { Translations = new() { ["ja"] = null! } } } }).Validate(), "reject null translated entry");
Reject(() => QuestPack.Unpack(QuestPack.Compress(new byte[QuestPack.MaxJson+1])), "limit inflated package size");
Reject(() => (starter with { Format = 2 }).Validate(), "unknown book version");
Reject(() => (starter with { Guide = starter.Guide with { MainPath = ["missing"] } }).Validate(), "unknown route target");
Reject(() => (starter with { Guide = starter.Guide with { Lessons = [new("x", "", ["missing"])] } }).Validate(),
    "unknown tutorial target");
Reject(() => starter.SetCard(1, starterTree.Cards["sample_bed"] with { Parent = "sample_bed" },
    new("a", ""), 0).Validate(), "invalid branch rejected before publishing");
var temp = Directory.CreateTempSubdirectory("questbook-tests");
var file = Path.Combine(temp.FullName, "questbook.json");
try
{
    var store = new QuestPackFile(file);
    Check(store.Load(starterBytes).Chapters.Length == 2, "create default book on first server start");
    store.Save(pack.Serialize());
    Check(File.ReadAllBytes(file + ".bak").SequenceEqual(starterBytes) &&
        new QuestPackFile(file).Load(starterBytes).Validate().Cards.Count == catalog.Cards.Count,
        "backup and reload server book instead of replacing with starter");
    store.Save(changed.Serialize());
    Check(File.ReadAllBytes(file + ".bak").SequenceEqual(pack.Serialize()), "subsequent publish rotates backup");
    File.WriteAllBytes(file, starterBytes);
    try { store.Save(changed.Serialize()); Check(false, "external edit conflict"); }
    catch (IOException) { Check(File.ReadAllBytes(file).SequenceEqual(starterBytes), "external edit conflict"); }
    File.WriteAllText(file, "{}");
    Reject(() => new QuestPackFile(file).Load(starterBytes), "reject invalid file");
    Check(File.ReadAllText(file) == "{}", "preserve invalid book for repair");
}
finally { temp.Delete(true); }
Console.WriteLine($"{passed} assertions passed.");
