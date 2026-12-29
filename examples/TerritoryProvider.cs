using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExampleTerritoryIntegration;

// Compile this example into your territory mod. No reference to vssttmod.dll is needed.
// Add an enabled provider with Id "exampleland" and CacheKey "exampleland:technology-territory-v1"
// before the vanilla provider in ModConfig/vssttmod.json.
public sealed class TerritoryProvider : ModSystem
{
    private const string CacheKey = "exampleland:technology-territory-v1";
    private ICoreServerAPI? api;
    private System.Func<IServerPlayer, BlockPos, (string Id, string Name, bool Allowed)?>? lookup;

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

    public override void StartServerSide(ICoreServerAPI api)
    {
        this.api = api;
        lookup = Query;
        api.ObjectCache[CacheKey] = lookup;
    }

    private (string Id, string Name, bool Allowed)? Query(IServerPlayer player, BlockPos position)
    {
        // Replace with your own position-aware query, including position.dimension.
        // No territory at this position means return null, so the next provider can try.
        // A matching territory without building permission must return (stableId, name, false).
        // Return a stable identifier that survives renaming and routine border edits.
        // Never return only the player's home tribe while ignoring the action position.
        return null;
    }

    public override void Dispose()
    {
        if (api != null && api.ObjectCache.TryGetValue(CacheKey, out var current) && ReferenceEquals(current, lookup))
            api.ObjectCache.Remove(CacheKey);
        base.Dispose();
    }
}
