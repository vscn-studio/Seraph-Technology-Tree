using System.Text.RegularExpressions;
using Vintagestory.API.Config;

namespace VssttMod;

// The two original languages stay in their existing fields, including in Format 1 books.
internal static class BookLanguage
{
    public const string Primary = "zh-cn", English = "en";
    public static string Normalize(string code) => code.Trim().Replace('_', '-').ToLowerInvariant();
    public static bool Valid(string? code) => code is { Length: <= 32 } &&
        Regex.IsMatch(code, @"\A[a-z]{2,8}(?:-[a-z0-9]{1,8})*\z");

    public static bool Valid<T>(Dictionary<string, T>? translations) =>
        translations == null || translations.All(p =>
            p.Key is not (Primary or English) && Valid(p.Key) && p.Value != null);

    public static Dictionary<string, T> Put<T>(Dictionary<string, T>? translations, string code, T value) =>
        new(translations ?? []) { [code] = value };

    // Resolve individual fields, so a partially translated chapter or lesson remains readable.
    public static string Choose<T>(string original, string? english, Dictionary<string, T>? translations,
        Func<T, string?> field)
    {
        string locale = Normalize(Lang.CurrentLocale);
        if (locale == Primary) return original;
        if (translations != null)
        {
            while (true)
            {
                if (translations.TryGetValue(locale, out var entry) && field(entry) is { } text &&
                    !string.IsNullOrWhiteSpace(text)) return text;
                int suffix = locale.LastIndexOf('-');
                if (suffix < 0) break;
                locale = locale[..suffix];
            }
        }
        return locale == "zh" || locale.StartsWith("zh-", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(english) ? original : english;
    }
}

internal sealed record ChapterText(string Name = "", string Theme = "");
internal sealed record TaskText(string Title = "", string Goal = "", string Tip = "", string? Flavor = null);
internal sealed record LessonText(string Text = "", string Prepare = "", string Result = "");
