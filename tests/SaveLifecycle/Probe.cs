using System.Reflection;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
public class Probe : ModSystem
{
 public override double ExecuteOrder()=>.99999;
 public override void StartServerSide(ICoreServerAPI api)
 {
  const string key="lifecycleprobe:marker";
  api.Event.ServerRunPhase(EnumServerRunPhase.RunGame,()=>{
   var system=api.ModLoader.GetModSystem("VssttMod.TreeProgressSystem");
   var flags=BindingFlags.Instance|BindingFlags.NonPublic;
   var tree=system.GetType().GetProperty("Tree",flags)!.GetValue(system)!;
   var cards=(System.Collections.IDictionary)tree.GetType().GetProperty("Cards")!.GetValue(tree)!;
   using var book=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Vintagestory.API.Config.GamePaths.ModConfig,"vssttmod","questbook.json")));
   var count=book.RootElement.GetProperty("Chapters").EnumerateArray().Sum(c=>c.GetProperty("Cards").GetArrayLength());
   if(count!=cards.Count) throw new Exception("Server catalog differs from questbook.json");
   var ledger=system.GetType().GetField("ledger",flags)!.GetValue(system)!;
   var areaType=system.GetType().Assembly.GetType("VssttMod.Territory")!;
   var area=Activator.CreateInstance(areaType,"vanilla:lifecycle-test","test",null)!;
   var read=ledger.GetType().GetMethod("Read")!;
   var done=(HashSet<string>)read.Invoke(ledger,[area])!;
   var existing=done.Contains("fire");
   if(api.WorldManager.SaveGame.GetData(key) is { Length: >0 } marker && marker[0]==2 && !existing)throw new Exception("Technology ledger was not restored");
   done.Add("fire");
   api.WorldManager.SaveGame.StoreData(key,[2]);
   File.WriteAllText(Path.Combine(api.GetOrCreateDataPath("vssttmod-tests"), "native-lifecycle.json"),JsonSerializer.Serialize(new{Cards=count,Restored=existing,RoundTrip=existing?"passed":"first-run"}));
   api.Event.RegisterCallback(_=>api.Server.ShutDown(),4000);
  });
 }
}
