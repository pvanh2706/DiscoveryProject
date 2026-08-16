using System.Globalization;
using System.Text.Json;

namespace JiraDiscovery.Json;

/// <summary>
/// Lenient accessors over <see cref="JsonElement"/>.
///
/// Every method tolerates: missing property, JSON null, wrong value kind, empty array.
/// The Jira export is NOT schema-stable — fields present on one issue are absent on the
/// next, and custom fields may or may not be included in the export at all. Nothing here
/// throws on shape mismatch; it returns a null/empty default so the caller can record
/// "not present in data" rather than crash or invent a value.
/// </summary>
public static class Jx
{
    public static JsonElement? Prop(this JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        if (!e.TryGetProperty(name, out var v)) return null;
        return v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : v;
    }

    public static JsonElement? Prop(this JsonElement? e, string name) =>
        e is { } v ? v.Prop(name) : null;

    public static string? Str(this JsonElement? e)
    {
        if (e is not { } v) return null;
        var s = v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }

    public static string? Str(this JsonElement? e, string name) => e.Prop(name).Str();

    public static long Long(this JsonElement? e, string name)
    {
        var v = e.Prop(name);
        if (v is { ValueKind: JsonValueKind.Number } n && n.TryGetInt64(out var l)) return l;
        if (v is { ValueKind: JsonValueKind.String } s &&
            long.TryParse(s.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var l2)) return l2;
        return 0;
    }

    /// <summary>Returns the array at <paramref name="name"/>, or an empty list if absent/null/not-an-array.</summary>
    public static IReadOnlyList<JsonElement> Arr(this JsonElement? e, string name)
    {
        if (e.Prop(name) is not { ValueKind: JsonValueKind.Array } a) return [];
        var list = new List<JsonElement>(a.GetArrayLength());
        foreach (var item in a.EnumerateArray()) list.Add(item);
        return list;
    }

    /// <summary>All property names present on an object (used to discover which fields the export actually carries).</summary>
    public static IEnumerable<string> PropertyNames(this JsonElement? e)
    {
        if (e is not { ValueKind: JsonValueKind.Object } o) yield break;
        foreach (var p in o.EnumerateObject()) yield return p.Name;
    }

    /// <summary>True when the property exists AND is not JSON null.</summary>
    public static bool HasValue(this JsonElement? e, string name) => e.Prop(name) is not null;

    /// <summary>
    /// Parses Jira's timestamp form "2026-08-16T11:43:32.980+0700".
    /// The offset has no colon, which <c>DateTimeOffset.Parse</c> handles inconsistently across
    /// runtimes, so the colon is inserted before parsing. Returns null rather than throwing.
    /// </summary>
    public static DateTimeOffset? Date(this JsonElement? e, string name) => ParseDate(e.Str(name));

    public static DateTimeOffset? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();

        // "+0700" -> "+07:00"
        if (s.Length > 5)
        {
            var tail = s[^5..];
            if ((tail[0] == '+' || tail[0] == '-') && tail.AsSpan(1).ToString().All(char.IsDigit))
                s = string.Concat(s.AsSpan(0, s.Length - 2), ":", s.AsSpan(s.Length - 2));
        }

        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces, out var dto)
            ? dto
            : null;
    }
}
