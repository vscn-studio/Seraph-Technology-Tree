using System.Text.RegularExpressions;

namespace VssttMod;

// Each step describes the actual blocks present at that point. One coordinate
// system in world units also covers half-height fittings and embedded hosts.
internal static class QuestBlueprint
{
    internal enum Axis { None, X, Y, Z }
    internal sealed record Part(string Code, float X = 0, float Y = 0, float Z = 0,
        string? Shape = null, bool Particles = false, string? TexturePrefix = null,
        Axis Spin = Axis.None, float PivotY = .5f, string[]? Elements = null);
    internal sealed record Stage(string Zh, string En, params Part[] Parts)
    {
        public bool Moving => Parts.Any(p => p.Spin != Axis.None);
        public Dictionary<string, string>? Translations { get; init; }
        public string Caption => BookLanguage.Choose(Zh, En, Translations, t => t);
    }
    internal sealed record Plan(params Stage[] Stages)
    {
        public bool Valid() => Stages is { Length: > 0 and <= 64 } && Stages.All(s =>
            s != null && s.Zh != null && s.En != null && BookLanguage.Valid(s.Translations) &&
            s.Parts is { Length: > 0 and <= 128 } &&
            s.Parts.All(p => p != null && Catalog.Code(p.Code) && Enum.IsDefined(p.Spin) &&
                (p.Shape == null || Regex.IsMatch(p.Shape, @"\A[a-z0-9_-]+:shapes/[a-z0-9_/-]+\.json\z")) &&
                p.Elements?.Any(string.IsNullOrEmpty) != true));
    }
}
