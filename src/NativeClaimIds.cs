using System.Text.Json;
using Vintagestory.API.Common;

namespace VssttMod;

// Vanilla provides mutable claim objects with no persistent identifier.
// Bind live object identities, then restore by exact owner/geometry after restart.
internal sealed class NativeClaimIds
{
    internal sealed class Entry
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Owner { get; set; } = "";
        public string Geometry { get; set; } = "";
    }

    private readonly Dictionary<LandClaim, Entry> live = new(ReferenceEqualityComparer.Instance);
    private List<Entry>? restoring;
    public NativeClaimIds(byte[]? data = null)
    {
        restoring = data == null ? [] : JsonSerializer.Deserialize<List<Entry>>(data)
            ?? throw new InvalidDataException("Invalid native claim identities");
        if (restoring.Any(e => string.IsNullOrWhiteSpace(e.Id)) ||
            restoring.Select(e => e.Id).Distinct().Count() != restoring.Count)
            throw new InvalidDataException("Duplicate or empty native claim identity");
    }

    internal static string Owner(LandClaim claim) =>
        $"{claim.OwnedByPlayerUid}/{claim.OwnedByPlayerGroupUid}/{claim.OwnedByEntityId}";
    internal static string Geometry(LandClaim claim) => string.Join(";", claim.Areas
        .Select(a => $"{a.MinX},{a.MinY},{a.MinZ},{a.MaxX},{a.MaxY},{a.MaxZ}").Order(StringComparer.Ordinal));

    public void Reconcile(IEnumerable<LandClaim> source)
    {
        var claims = source.ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var removed in live.Keys.Where(c => !claims.Contains(c)).ToArray()) live.Remove(removed);
        foreach (var claim in source) Bind(claim);
        restoring = null;
    }

    private Entry Bind(LandClaim claim)
    {
        var owner = Owner(claim);
        if (live.TryGetValue(claim, out var existing) && existing.Owner == owner)
        {
            existing.Geometry = Geometry(claim);
            return existing;
        }
        var geometry = Geometry(claim);
        var restored = restoring?.FirstOrDefault(e => e.Owner == owner && e.Geometry == geometry);
        if (restored != null) restoring!.Remove(restored);
        var entry = restored ?? new Entry { Owner = owner, Geometry = geometry };
        live[claim] = entry;
        return entry;
    }

    public string Id(LandClaim claim, int dimension) => dimension + "/" + Bind(claim).Id;
    public byte[] Save() => JsonSerializer.SerializeToUtf8Bytes(live.Values.ToArray());
}
