using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VssttMod;

public sealed class TerritoryConfig
{
    public int BlocksPerPlayerPerTick { get; set; } = 128;
    public ProviderConfig[] Providers { get; set; } =
    [
        new() { Id = "vsscsmod" },
        new() { Id = "example", Enabled = false, CacheKey = "example:territories-v1" },
        new() { Id = "vanilla" }
    ];
}

public sealed class ProviderConfig
{
    public string Id { get; set; } = "";
    public string CacheKey { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

internal readonly record struct Territory(string Key, string Label, string? LabelKey = null)
{
    public bool Allowed => !string.IsNullOrEmpty(Key);
    public static readonly Territory Outside = new("", "", "vssttmod:outside");
    public static readonly Territory Denied = new("", "", "vssttmod:denied");
    public static readonly Territory Error = new("", "", "vssttmod:service-error");
    public string LabelFor(string language) => LabelKey == null ? Label : Lang.GetL(language, LabelKey, Label);
}

internal delegate (string Id, string Name, bool Allowed)? Lookup(IServerPlayer player, BlockPos pos);

internal sealed class Territories
{
    private readonly List<(string Id, Lookup Query)> providers = [];
    private readonly HashSet<string> reported = [];
    private readonly Action<string> log;

    internal Territories(Action<string> log) => this.log = log;
    public Territories(ICoreServerAPI api, TerritoryConfig config, NativeClaimIds native) : this(s => api.Logger.Error(s))
    {
        foreach (var item in config.Providers.Where(p => p.Enabled))
        {
            switch (item.Id)
            {
                case "vsscsmod":
                    if (!api.ModLoader.IsModEnabled(item.Id)) continue;
                    try { Add(item.Id, TribeLookup(api.ModLoader.GetModSystem("SeraphCivilizationSimulation.VscnCivilizationModSystem"))); }
                    catch (Exception e)
                    {
                        log("[vssttmod] Cannot bind vsscsmod: " + e);
                        Add(item.Id, (_, _) => throw new InvalidOperationException("Incompatible tribe API"));
                    }
                    break;
                case "vanilla":
                    Add(item.Id, (player, pos) =>
                    {
                        var claims = api.World.Claims.Get(pos);
                        if (claims == null || claims.Length == 0) return null;
                        var claim = claims[0];
                        bool allowed = claims.All(c => CanBuild(c, player));
                        var name = string.IsNullOrWhiteSpace(claim.Description) ? claim.LastKnownOwnerName : claim.Description;
                        return (native.Id(claim, pos.dimension), name, allowed);
                    });
                    break;
                default:
                    Add(item.Id, (player, pos) =>
                    {
                        if (!api.ObjectCache.TryGetValue(item.CacheKey, out var value) ||
                            value is not System.Func<IServerPlayer, BlockPos, (string, string, bool)?> query)
                            throw new InvalidOperationException("Missing territory provider " + item.CacheKey);
                        return query(player, pos);
                    });
                    break;
            }
        }
    }

    internal static bool CanBuild(LandClaim claim, IPlayer player) =>
        CanBuild(claim, player.PlayerUID, player.Groups.Select(g => g.GroupUid).ToArray());

    internal static bool CanBuild(LandClaim claim, string uid, int[] groups)
    {
        // Match native BuildOrBreak grants while excluding privilege-only creative bypass.
        if (claim.OwnedByPlayerUid == uid) return true;
        if (claim.OwnedByPlayerGroupUid != 0 && groups.Any(g => g == claim.OwnedByPlayerGroupUid)) return true;
        if (claim.PermittedPlayerUids.TryGetValue(uid, out var grant) &&
            (grant & EnumBlockAccessFlags.BuildOrBreak) != 0) return true;
        return groups.Any(g => claim.PermittedPlayerGroupIds.TryGetValue(g, out var flags) &&
            (flags & EnumBlockAccessFlags.BuildOrBreak) != 0);
    }

    internal static Lookup TribeLookup(object system)
    {
        var type = system.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var at = type.GetMethod("TerritoryAt", flags, [typeof(BlockPos)]) ?? throw new MissingMethodException("TerritoryAt");
        var build = type.GetMethod("CanBuildFor", flags, [at.ReturnType, typeof(string)]) ?? throw new MissingMethodException("CanBuildFor");
        var id = at.ReturnType.GetProperty("Id") ?? throw new MissingMemberException("Id");
        var name = at.ReturnType.GetProperty("Name") ?? throw new MissingMemberException("Name");
        return (player, pos) =>
        {
            var tribe = at.Invoke(system, [pos]);
            if (tribe == null) return null;
            return ((string)id.GetValue(tribe)!, (string)name.GetValue(tribe)!,
                (bool)build.Invoke(system, [tribe, player.PlayerUID])!);
        };
    }

    internal void Add(string id, Lookup query)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Contains(':') || providers.Any(p => p.Id == id))
            throw new InvalidDataException("Invalid or duplicate territory provider " + id);
        providers.Add((id, query));
    }

    public Territory Resolve(IServerPlayer player, BlockPos pos)
    {
        foreach (var (provider, query) in providers)
        {
            try
            {
                if (query(player, pos) is not { } hit) continue;
                if (!hit.Allowed) return Territory.Denied;
                if (string.IsNullOrWhiteSpace(hit.Id)) throw new InvalidDataException("Empty territory id");
                return new(provider + ":" + hit.Id, hit.Name ?? provider, provider switch
                {
                    "vanilla" => "vssttmod:claim",
                    "vsscsmod" => "vssttmod:tribe",
                    _ => null
                });
            }
            catch (Exception e)
            {
                if (reported.Add(provider)) log($"[vssttmod] {provider} lookup failed: {e}");
                return Territory.Error;
            }
        }
        return Territory.Outside;
    }
}
