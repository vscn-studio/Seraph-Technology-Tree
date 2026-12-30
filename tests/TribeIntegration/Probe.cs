using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.MathTools;

public sealed class Probe : ModSystem
{
 private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
 private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
 private readonly List<string> checks = [];
 private void Check(bool ok, string message)
 {
  if (!ok) throw new Exception("FAILED " + message);
  checks.Add(message);
 }
 private static void Set(object obj, string name, object value)
 {
  var t=obj.GetType();
  var p=t.GetProperty(name,Instance);
  if(p!=null)p.SetValue(obj,value);else t.GetField(name,Instance)!.SetValue(obj,value);
 }
 private static object Get(object obj,string name)
 {
  var t=obj.GetType();
  return t.GetProperty(name,Instance)?.GetValue(obj) ?? t.GetField(name,Instance)!.GetValue(obj)!;
 }

 public override double ExecuteOrder() => .99999;
 public override void StartServerSide(ICoreServerAPI api)
 {
  api.Event.ServerRunPhase(EnumServerRunPhase.WorldReady, () =>
  {
   try
   {
    var actual = api.ModLoader.GetModSystem("SeraphCivilizationSimulation.VscnCivilizationModSystem");
    var mod = api.ModLoader.GetModSystem("VssttMod.TreeProgressSystem");
    var t = mod.GetType().Assembly.GetType("VssttMod.Territories")!;
    var queryMethod=t.GetMethod("TribeLookup",Static)!;
    queryMethod.Invoke(null,[actual]);
    Check(true,"real vsscsmod method binding");
    var targets=Get(mod,"targets");
    var active=((IEnumerable)Get(targets,"Active")).Cast<string>().Count();
    var cards=(IDictionary)Get(Get(mod,"Tree"),"Cards");
    var count=cards.Values.Cast<object>().Count(c=>(string)Get(c,"Event")!="read");
    Check(active==count,$"{active} of {count} progress objectives available");
    var matches=targets.GetType().GetMethod("Matches",Instance)!;
    bool Matches(string action,string code)=>(bool)matches.Invoke(targets,[action,code])!;
    var outputs=api.World.GridRecipes.Where(r=>r.Enabled)
        .Select(r=>r.Output?.ResolvedItemStack?.Block?.Code?.ToString()).OfType<string>().Distinct().ToArray();
    var missing=outputs.Where(code=>!Matches("structure",code)&&!Matches("place",code)).ToArray();
    Check(outputs.Length>0 && missing.Length==0,
        $"{outputs.Length} grid recipe block outputs covered. Missing {string.Join(", ",missing)}");
    var asm=mod.GetType().Assembly;
    var indexType=asm.GetType("VssttMod.CommandIndex")!;
    var read=indexType.GetMethods(Static).Single(m=>m.Name=="Read" && m.GetParameters()[1].ParameterType==typeof(Caller));
    var commands=(Array)read.Invoke(null,[api.ChatCommands, new Caller { CallerPrivileges=["chat"] },
        true,api.Server.Config,true,api.Logger])!;
    var paths=commands.Cast<object>().Select(c=>(string)Get(c,"Path")).ToArray();
    File.WriteAllText(Path.Combine(api.GetOrCreateDataPath("vssttmod-tests"), "commands.json"),
        JsonSerializer.Serialize(commands.Cast<object>().Select(c => new {
            Path=Get(c,"Path"), Description=Get(c,"Description"), Syntax=Get(c,"Syntax"),
            Required=Get(c,"Required"), Roles=Get(c,"Roles")
        })));
    Check(paths.Contains("/help") && paths.Contains("/vsscsmod cluster info") && paths.Contains("/land info"),
        $"{paths.Length} server command entries including nested land and civilization commands");

    var recipes=Activator.CreateInstance(asm.GetType("VssttMod.QuestRecipes")!,api.World)!;
    var lookup=recipes.GetType().GetMethod("For")!;
    var products=recipes.GetType().GetMethod("Products")!;
    var sets=cards.Keys.Cast<string>().ToDictionary(k=>k,k=>(GridRecipe[])lookup.Invoke(recipes,[cards[k]])!);
    var totals=sets.ToDictionary(k=>k.Key,k=>k.Value.Length);
    var counts=sets.ToDictionary(k=>k.Key,k=>((ItemStack[])products.Invoke(recipes,[k.Value])!).Length);
    var registry=new {
        blocks=api.World.Blocks.Where(b=>b?.Code!=null&&!b.IsMissing).Select(b=>b.Code.ToString()),
        items=api.World.Items.Where(i=>i?.Code!=null&&!i.IsMissing).Select(i=>i.Code.ToString()),
        entities=api.World.EntityTypes.Where(e=>e?.Code!=null).Select(e=>e.Code.ToString())
    };
    File.WriteAllText(Path.Combine(api.GetOrCreateDataPath("vssttmod-tests"), "registry.json"),
        JsonSerializer.Serialize(registry));
    var translations=JsonSerializer.Deserialize<Dictionary<string,string>>(api.Assets.Get(
        new AssetLocation("vssttmod:config/commands-zh-cn.json")).ToText())!;
    Check(paths.All(k=>translations.TryGetValue(k,out var text)&&text.Any(ch=>ch>='\u4e00'&&ch<='\u9fff')),
        "Server commands have Chinese descriptions");
    Check(counts["waymap"]>=2 && counts["council"]==2 && counts["fire"]==1,
        $"{counts.Count(p=>p.Value>1)} multi-product tasks and {counts.Count(p=>p.Value==1)} single-product grids");
    using var guide=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Vintagestory.API.Config.GamePaths.ModConfig, "vssttmod", "questbook.json")));
    var lessons=guide.RootElement.GetProperty("Guide").GetProperty("Lessons").EnumerateArray().ToArray();
    var codes=lessons
        .Where(l=>l.TryGetProperty("Materials",out _)).SelectMany(l=>l.GetProperty("Materials").EnumerateArray())
        .Select(m=>m.GetString()!).Distinct().ToArray();
    var unknown=codes.Where(code=>{
        var key=new AssetLocation(code);
        var item=(CollectibleObject?)api.World.GetItem(key)??api.World.GetBlock(key);
        return item==null || item.IsMissing || item.Code!=key;
    }).ToArray();
    File.WriteAllText(Path.Combine(api.GetOrCreateDataPath("vssttmod-tests"),"guide.json"),
        JsonSerializer.Serialize(new { totals,counts,unknown,paths }));
    Check(unknown.Length==0,$"{codes.Length} tutorial items resolved. Missing {string.Join(", ",unknown)}");
    var textOnly=lessons.Where(l=>!l.TryGetProperty("Materials",out _))
        .SelectMany(l=>l.GetProperty("Cards").EnumerateArray()).Select(k=>k.GetString()!)
        .Where(k=>totals[k]==0).ToArray();
    Check(textOnly.Length==0,$"All ordinary objectives have ingredients or recipes. Missing {string.Join(", ",textOnly)}");
    Check(new[]{"fire","storage","workspace","torch","noria","well","filter","pump"}.All(k=>totals[k]>0),
        $"{totals.Values.Count(n=>n>0)} cards with visible recipes");
    // Exercise the real loaded tribe implementation on isolated in-memory records.
    var ct=actual.GetType();var civ=RuntimeHelpers.GetUninitializedObject(ct);
    Set(civ,"config",Get(actual,"config"));
    var indexField=ct.GetField("territoryIndex",Instance)!;
    var index=Activator.CreateInstance(indexField.FieldType,true)!;Set(civ,"territoryIndex",index);
    var recordType=ct.Assembly.GetType("SeraphCivilizationSimulation.TribeRecord")!;
    var tribe=Activator.CreateInstance(recordType)!;
    Set(tribe,"Id","integration-tribe");Set(tribe,"Name","before");
    Set(tribe,"Members",new List<string>{"member","second"});
    Set(tribe,"X",100);Set(tribe,"Y",100);Set(tribe,"Z",100);Set(tribe,"Dimension",2);
    var apply=ct.Assembly.GetType("SeraphCivilizationSimulation.FixedTerritoryRules")!.GetMethod("Apply",Static)!;
    apply.Invoke(null,[tribe]);
    var records=Array.CreateInstance(recordType,1);records.SetValue(tribe,0);
    void Reindex()=>index.GetType().GetMethod("Rebuild",Instance)!.Invoke(index,[records]);
    Reindex();
    var query=(Delegate)queryMethod.Invoke(null,[civ])!;
    var engine=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetType("Vintagestory.Server.ServerPlayer")!=null);
    var pt=engine.GetType("Vintagestory.Server.ServerPlayer")!;
    var wt=engine.GetType("Vintagestory.Server.ServerWorldPlayerData")!;
    object Player(string uid)
    {
     var player=RuntimeHelpers.GetUninitializedObject(pt);var worlddata=RuntimeHelpers.GetUninitializedObject(wt);
     Set(worlddata,"PlayerUID",uid);Set(player,"worlddata",worlddata);return player;
    }
    (string Id,string Name,bool Allowed)? Query(string uid,BlockPos pos)
    {
     var result=query.DynamicInvoke(Player(uid),pos);
     return result==null?null:((string,string,bool))result;
    }
    var position=new BlockPos(100,101,100,2);
    var hit=Query("member",position);
    Check(hit is { Id:"integration-tribe", Allowed:true },"member access at actual territory position");
    Check(Query("second",position)?.Id==hit?.Id,"two members share stable territory id");
    Check(Query("outsider",position) is { Allowed:false },"outsider denied");
    Check(Query("member",new BlockPos(120,101,100,2))==null,"outside boundary misses");
    Check(Query("member",new BlockPos(100,101,100,0))==null,"dimension isolation");
    var authType=ct.Assembly.GetType("SeraphCivilizationSimulation.TribeAuthorization")!;
    var grant=Activator.CreateInstance(authType)!;
    Set(grant,"Uid","outsider");Set(grant,"ExpiresAt",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+60000);
    Set(grant,"Construction",true);Set(grant,"Pending",false);
    ((IList)Get(tribe,"Authorizations")).Add(grant);
    Check(Query("outsider",position) is { Allowed:true },"active construction authorization");
    Set(grant,"ExpiresAt",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-1);
    Check(Query("outsider",position) is { Allowed:false },"expired authorization rejected");
    Set(tribe,"Name","after");
    Check(Query("member",position) is { Id:"integration-tribe", Name:"after" },"renaming preserves id");
    Set(tribe,"X",200);apply.Invoke(null,[tribe]);Reindex();
    Check(Query("member",position)==null,"old territory no longer matches after relocation");
    Check(Query("member",new BlockPos(200,101,100,2))?.Id==hit?.Id,"relocation preserves shared identity");
    File.WriteAllText(Path.Combine(api.GetOrCreateDataPath("vssttmod-tests"), "integration.json"),JsonSerializer.Serialize(new {TribeAdapter="passed",Active=active,Checks=checks}));
    api.Logger.Notification("[registryprobe] Technology tree integration passed {0} checks",checks.Count);
   }
   catch(Exception e)
   {
    File.WriteAllText(Path.Combine(api.GetOrCreateDataPath("vssttmod-tests"), "integration-error.txt"),e.ToString());
    api.Logger.Error("[registryprobe] "+e);
   }
  });
 }
}
