using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

// Let the game's own translation service read the mod assets without a running client.
public class TestLanguages : DispatchProxy
{
    private System.Func<string, object?> read = null!;
    protected override object? Invoke(MethodInfo? method, object?[]? args) => read(method!.Name);

    private static T Proxy<T>(System.Func<string, object?> read) where T : class
    {
        var proxy = Create<T, TestLanguages>();
        ((TestLanguages)(object)proxy).read = read;
        return proxy;
    }

    public static void Load(string root, string? game = null)
    {
        var files = Directory.GetFiles(Path.Combine(root, "assets/vssttmod/lang"), "*.json");
        string[] locales = game == null ? ["zh-cn", "en"] : ["zh-cn", "en", "ja"];
        var assets = files.Select(path => (path, domain: "vssttmod"))
            .Concat(game == null ? [] : locales.Select(code =>
                (path: Path.Combine(game, "assets/game/lang", code+".json"), domain: "game")))
            .Select(asset => Proxy<IAsset>(method => method switch
        {
            "get_Name" => Path.GetFileName(asset.path),
            "get_Location" => new AssetLocation(asset.domain, "lang/" + Path.GetFileName(asset.path)),
            "ToText" => File.ReadAllText(asset.path),
            _ => null
        })).ToList();
        var origin = Proxy<IAssetOrigin>(method => method == "GetAssets" ? assets : null);
        var manager = Proxy<IAssetManager>(method => method == "get_Origins" ? new List<IAssetOrigin> { origin } : null);
        // The game logs format errors when the asset picker looks up names with placeholders.
        var logger = Proxy<ILogger>(_ => null);
        foreach (string code in locales) Lang.LoadLanguage(logger, manager, code);
        Lang.ChangeLanguage("zh-cn");
    }
}
