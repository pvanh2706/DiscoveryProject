using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace JiraDiscovery.Util;

/// <summary>Text helpers for Jira wiki markup, Vietnamese matching, and safe report quoting.</summary>
public static partial class Txt
{
    // Jira wiki image/attachment embed: !screenshot-1.png|thumbnail! or !image-...png!
    [GeneratedRegex(@"!([^!\|\s]+\.(?:png|jpe?g|gif|bmp|webp))(?:\|[^!]*)?!", RegexOptions.IgnoreCase)]
    private static partial Regex EmbeddedImageRx();

    // Jira user mention: [~username]
    [GeneratedRegex(@"\[~([A-Za-z0-9._\-]+)\]")]
    private static partial Regex MentionRx();

    // A numbered-list line: "1. ", "2) "
    [GeneratedRegex(@"(?m)^\s*(\d{1,2})[\.\)]\s+\S")]
    private static partial Regex NumberedItemRx();

    public static IReadOnlyList<string> EmbeddedImages(string? body) =>
        string.IsNullOrEmpty(body)
            ? []
            : EmbeddedImageRx().Matches(body).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public static IReadOnlyList<string> Mentions(string? body) =>
        string.IsNullOrEmpty(body)
            ? []
            : MentionRx().Matches(body).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public static int NumberedItemCount(string? body) =>
        string.IsNullOrEmpty(body) ? 0 : NumberedItemRx().Matches(body).Count;

    /// <summary>
    /// Lowercases and strips Vietnamese diacritics so keyword matching survives
    /// the inconsistent accent usage typical of fast support typing.
    /// </summary>
    public static string Normalize(string? s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        var lowered = s.ToLower(CultureInfo.GetCultureInfo("vi-VN"));
        var decomposed = lowered.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            // đ/Đ do not decompose; fold them explicitly.
            sb.Append(ch is 'đ' or 'Đ' ? 'd' : ch);
        }
        return sb.ToString();
    }

    /// <summary>Diacritic-insensitive "contains any of these phrases".</summary>
    public static bool ContainsAny(string? haystack, IEnumerable<string> needles)
    {
        var h = Normalize(haystack);
        if (h.Length == 0) return false;
        foreach (var n in needles)
            if (h.Contains(Normalize(n), StringComparison.Ordinal)) return true;
        return false;
    }

    public static IReadOnlyList<string> MatchingTerms(string? haystack, IEnumerable<string> needles)
    {
        var h = Normalize(haystack);
        if (h.Length == 0) return [];
        return needles.Where(n => h.Contains(Normalize(n), StringComparison.Ordinal)).ToList();
    }

    /// <summary>Body text with wiki image embeds removed, used to judge "is there real prose here?".</summary>
    public static string StripMarkup(string? body)
    {
        if (string.IsNullOrEmpty(body)) return string.Empty;
        var s = EmbeddedImageRx().Replace(body, " ");
        s = MentionRx().Replace(s, " ");
        s = s.Replace("*", " ").Replace("_", " ");
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    /// <summary>
    /// Report-safe one-line quote: masked, whitespace-collapsed, truncated, pipe-escaped
    /// so it cannot break a Markdown table.
    /// </summary>
    public static string Quote(string? raw, int max = 220)
    {
        var masked = Redactor.Mask(raw);
        var flat = Regex.Replace(masked, @"\s+", " ").Trim();
        if (flat.Length > max) flat = flat[..max].TrimEnd() + "…";
        return flat.Replace("|", "\\|");
    }

    public static string Md(string? raw) => (raw ?? string.Empty).Replace("|", "\\|");

    public static double Median(IReadOnlyList<int> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }

    public static string Duration(TimeSpan ts)
    {
        if (ts.TotalDays >= 1) return $"{ts.TotalDays:0.#} ngày";
        if (ts.TotalHours >= 1) return $"{ts.TotalHours:0.#} giờ";
        return $"{ts.TotalMinutes:0} phút";
    }
}
