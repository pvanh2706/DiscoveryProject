namespace JiraDiscovery.Model;

/// <summary>
/// Why a field has no usable value. The distinction matters more than it looks.
///
/// The first export of this dataset did not carry <c>customfield_12313</c> (Version đang sử dụng)
/// at all, and it would have been wrong to conclude "nobody records the version". The second export
/// does carry it — and it is null on every single issue. Only now can we say the field exists in the
/// schema and nobody fills it. Those are different facts leading to different product decisions,
/// so the tool refuses to collapse them into one.
/// </summary>
public enum FieldAvailability
{
    /// <summary>The property is absent from the export. We know nothing about the real value.</summary>
    NotExported,

    /// <summary>The property was exported and is null/empty. The field exists but carries no data.</summary>
    ExportedButEmpty,

    /// <summary>The property was exported and carries a value.</summary>
    Present
}

/// <summary>A single field's value together with the reason it might be missing.</summary>
public sealed record FieldState(FieldAvailability Availability, string? Display, IReadOnlyList<string> Values)
{
    public static FieldState NotExported() => new(FieldAvailability.NotExported, null, []);
    public static FieldState Empty() => new(FieldAvailability.ExportedButEmpty, null, []);

    public static FieldState Of(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? Empty()
            : new FieldState(FieldAvailability.Present, value, [value]);

    public static FieldState Of(IReadOnlyList<string> values) =>
        values.Count == 0
            ? Empty()
            : new FieldState(FieldAvailability.Present, string.Join(", ", values), values);

    public bool HasValue => Availability == FieldAvailability.Present;
    public bool IsExported => Availability != FieldAvailability.NotExported;

    /// <summary>Report-ready sentence that never lets "not exported" read as "no data".</summary>
    public string Describe() => Availability switch
    {
        FieldAvailability.Present => Display ?? "(?)",
        FieldAvailability.ExportedButEmpty =>
            "ĐƯỢC EXPORT NHƯNG RỖNG — field tồn tại trong Jira, không ai điền giá trị",
        _ => "KHÔNG ĐƯỢC EXPORT — không kết luận được là có dữ liệu hay không"
    };

    /// <summary>Short tag for tables.</summary>
    public string Tag => Availability switch
    {
        FieldAvailability.Present => "CÓ GIÁ TRỊ",
        FieldAvailability.ExportedButEmpty => "EXPORT/RỖNG",
        _ => "KHÔNG EXPORT"
    };
}
