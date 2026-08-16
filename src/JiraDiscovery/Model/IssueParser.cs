using System.Text.Json;
using JiraDiscovery.Json;

namespace JiraDiscovery.Model;

/// <summary>
/// Builds <see cref="IssueRecord"/>s from the raw Jira REST v2 search response.
/// Parsing is intentionally defensive: anything missing becomes null/empty rather than an error,
/// because "this field is absent" is itself a discovery finding we want to report, not a crash.
/// </summary>
public static class IssueParser
{
    public static (IReadOnlyList<IssueRecord> Issues, long ReportedTotal, int StartAt, int MaxResults)
        ParseSearchResponse(JsonDocument doc)
    {
        var root = doc.RootElement;
        var reportedTotal = ((JsonElement?)root).Long("total");
        var startAt = (int)((JsonElement?)root).Long("startAt");
        var maxResults = (int)((JsonElement?)root).Long("maxResults");

        var issues = new List<IssueRecord>();
        foreach (var raw in ((JsonElement?)root).Arr("issues"))
        {
            var parsed = TryParseIssue(raw);
            if (parsed is not null) issues.Add(parsed);
        }

        return (issues, reportedTotal, startAt, maxResults);
    }

    private static IssueRecord? TryParseIssue(JsonElement raw)
    {
        JsonElement? issue = raw;
        var key = issue.Str("key");
        if (key is null) return null; // an issue without a key is unusable for analysis

        var fields = issue.Prop("fields");
        var changelog = issue.Prop("changelog");

        var comments = ((JsonElement?)fields).Prop("comment");

        return new IssueRecord(
            Key: key,
            Id: issue.Str("id") ?? "",
            Summary: fields.Str("summary") ?? "(no summary)",
            Description: fields.Str("description"),
            IssueType: fields.Prop("issuetype").Str("name") ?? "(unknown)",
            Status: fields.Prop("status").Str("name") ?? "(unknown)",
            Priority: fields.Prop("priority").Str("name"),
            Resolution: fields.Prop("resolution").Str("name"),
            Created: fields.Date("created"),
            Updated: fields.Date("updated"),
            ResolutionDate: fields.Date("resolutiondate"),
            Reporter: Actor(fields.Prop("reporter")),
            Assignee: Actor(fields.Prop("assignee")),
            Creator: Actor(fields.Prop("creator")),
            TechnicalOwner: fields.Prop(Vocab.CfTechnicalOwner) is { } to ? Actor(to) : null,
            Components: NamedList(fields, "components"),
            Versions: NamedList(fields, "versions"),
            FixVersions: NamedList(fields, "fixVersions"),
            Labels: StringList(fields, "labels"),
            Environment: fields.Str("environment"),
            Organizations: ParseOrganizations(fields),
            CustomerRequestType: ParseRequestType(fields),
            IsSoftwareBug: ParseOptionField(fields, Vocab.CfIsSoftwareBug),
            CanReproduce: ParseOptionField(fields, Vocab.CfCanReproduce),
            VersionInUse: ParseVersionInUse(fields),
            PortalStatus: fields.Prop(Vocab.CfCustomerRequestType).Prop("currentStatus").Str("status"),
            PortalStatusDate: Jx.ParseDate(fields.Prop(Vocab.CfCustomerRequestType)
                .Prop("currentStatus").Prop("statusDate").Str("jira")),
            Comments: ParseComments(comments),
            Attachments: ParseAttachments(fields),
            Links: ParseLinks(fields),
            Histories: ParseHistories(changelog),
            SubtaskCount: fields.Arr("subtasks").Count,
            CommentTotalReported: (int)comments.Long("total"),
            ChangelogTotalReported: (int)changelog.Long("total"),
            PresentFieldNames: fields.PropertyNames().OrderBy(n => n, StringComparer.Ordinal).ToList());
    }

    // ==================================================================
    //  Service-desk custom fields.
    //
    //  Every one of these follows the same three-way rule: a property that is
    //  absent means "we were not told", a property that is present but null means
    //  "the field exists and is empty", and only a real value means "known".
    //  Collapsing the first two would turn an export gap into a false finding
    //  about how the team works.
    // ==================================================================

    /// <summary>Reads the tri-state for a property without interpreting its contents.</summary>
    private static FieldAvailability Availability(JsonElement? fields, string name)
    {
        if (fields is not { ValueKind: JsonValueKind.Object } o) return FieldAvailability.NotExported;
        if (!o.TryGetProperty(name, out var v)) return FieldAvailability.NotExported;
        return v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            ? FieldAvailability.ExportedButEmpty
            : FieldAvailability.Present;
    }

    /// <summary>
    /// customfield_10710 — Organizations. Jira Service Desk returns an ARRAY; an issue can belong to
    /// more than one organization, which is itself evidence that one ticket can span customers.
    /// </summary>
    private static FieldState ParseOrganizations(JsonElement? fields)
    {
        var availability = Availability(fields, Vocab.CfOrganizations);
        if (availability != FieldAvailability.Present) return Shell(availability);

        var prop = fields.Prop(Vocab.CfOrganizations);

        // Tolerate both the array form and a bare object, in case another export shape appears.
        var names = prop is { ValueKind: JsonValueKind.Array }
            ? fields.Arr(Vocab.CfOrganizations).Select(x => ((JsonElement?)x).Str("name")).ToList()
            : [prop.Str("name")];

        var clean = names.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList();
        return clean.Count == 0 ? FieldState.Empty() : FieldState.Of(clean);
    }

    /// <summary>customfield_10410 — Customer Request Type. The useful part is <c>requestType.name</c>.</summary>
    private static FieldState ParseRequestType(JsonElement? fields)
    {
        var availability = Availability(fields, Vocab.CfCustomerRequestType);
        if (availability != FieldAvailability.Present) return Shell(availability);

        var name = fields.Prop(Vocab.CfCustomerRequestType).Prop("requestType").Str("name");
        return name is null ? FieldState.Empty() : FieldState.Of(name);
    }

    /// <summary>customfield_13811 / customfield_13812 — single-select options carrying <c>value</c>.</summary>
    private static FieldState ParseOptionField(JsonElement? fields, string id)
    {
        var availability = Availability(fields, id);
        if (availability != FieldAvailability.Present) return Shell(availability);

        var prop = fields.Prop(id);

        // Single-select returns an object; multi-select would return an array of options.
        if (prop is { ValueKind: JsonValueKind.Array })
        {
            var vals = fields.Arr(id).Select(x => ((JsonElement?)x).Str("value"))
                .Where(v => v is not null).Select(v => v!).ToList();
            return vals.Count == 0 ? FieldState.Empty() : FieldState.Of(vals);
        }

        // Some option fields serialise as a plain string rather than an option object.
        var value = prop.Str("value") ?? prop.Str();
        return value is null ? FieldState.Empty() : FieldState.Of(value);
    }

    /// <summary>
    /// customfield_12313 — Version đang sử dụng. May be a string, an option object, or an array of
    /// versions depending on how the field was configured, so all three are accepted.
    /// </summary>
    private static FieldState ParseVersionInUse(JsonElement? fields)
    {
        var availability = Availability(fields, Vocab.CfVersionInUse);
        if (availability != FieldAvailability.Present) return Shell(availability);

        var prop = fields.Prop(Vocab.CfVersionInUse);

        if (prop is { ValueKind: JsonValueKind.Array })
        {
            var vals = fields.Arr(Vocab.CfVersionInUse)
                .Select(x => ((JsonElement?)x).Str("name") ?? ((JsonElement?)x).Str("value") ?? ((JsonElement?)x).Str())
                .Where(v => v is not null).Select(v => v!).ToList();
            return vals.Count == 0 ? FieldState.Empty() : FieldState.Of(vals);
        }

        var single = prop.Str("name") ?? prop.Str("value") ?? prop.Str();
        return single is null ? FieldState.Empty() : FieldState.Of(single);
    }

    private static FieldState Shell(FieldAvailability a) =>
        a == FieldAvailability.NotExported ? FieldState.NotExported() : FieldState.Empty();

    private static ActorRef Actor(JsonElement? e)
    {
        if (e is null) return ActorRef.Unknown;
        var display = e.Str("displayName");
        var name = e.Str("name");
        if (display is null && name is null) return ActorRef.Unknown;
        return new ActorRef(
            Key: e.Str("key") ?? "",
            Name: name ?? "",
            DisplayName: display ?? name ?? "(unknown)",
            Email: e.Str("emailAddress"));
    }

    private static IReadOnlyList<string> NamedList(JsonElement? fields, string arrayName) =>
        fields.Arr(arrayName)
              .Select(x => ((JsonElement?)x).Str("name"))
              .Where(n => n is not null)
              .Select(n => n!)
              .ToList();

    private static IReadOnlyList<string> StringList(JsonElement? fields, string arrayName) =>
        fields.Arr(arrayName)
              .Select(x => ((JsonElement?)x).Str())
              .Where(n => n is not null)
              .Select(n => n!)
              .ToList();

    private static IReadOnlyList<CommentRecord> ParseComments(JsonElement? commentContainer)
    {
        var list = new List<CommentRecord>();
        foreach (var c in commentContainer.Arr("comments"))
        {
            JsonElement? ce = c;
            list.Add(new CommentRecord(
                Id: ce.Str("id") ?? "",
                Author: Actor(ce.Prop("author")),
                Body: ce.Str("body") ?? "",
                Created: ce.Date("created"),
                Updated: ce.Date("updated"),
                UpdateAuthor: ce.Prop("updateAuthor") is { } ua ? Actor(ua) : null,
                // Jira only emits "visibility" when a comment is role/group restricted.
                // This export carries no visibility node at all — recorded here so the
                // profiler can state that internal-vs-public is UNDETERMINED, not "all public".
                HasVisibilityInfo: ce.HasValue("visibility")));
        }
        return list;
    }

    private static IReadOnlyList<AttachmentRecord> ParseAttachments(JsonElement? fields)
    {
        var list = new List<AttachmentRecord>();
        foreach (var a in fields.Arr("attachment"))
        {
            JsonElement? ae = a;
            list.Add(new AttachmentRecord(
                Id: ae.Str("id") ?? "",
                Filename: ae.Str("filename") ?? "(unnamed)",
                MimeType: ae.Str("mimeType") ?? "",
                Size: ae.Long("size"),
                Author: Actor(ae.Prop("author")),
                Created: ae.Date("created")));
        }
        return list;
    }

    private static IReadOnlyList<LinkRecord> ParseLinks(JsonElement? fields)
    {
        var list = new List<LinkRecord>();
        foreach (var l in fields.Arr("issuelinks"))
        {
            JsonElement? le = l;
            var type = le.Prop("type");
            var typeName = type.Str("name") ?? "(unknown link)";

            if (le.Prop("inwardIssue") is { } inward)
                list.Add(MakeLink(typeName, type.Str("inward") ?? "inward", inward));

            if (le.Prop("outwardIssue") is { } outward)
                list.Add(MakeLink(typeName, type.Str("outward") ?? "outward", outward));
        }
        return list;
    }

    private static LinkRecord MakeLink(string typeName, string direction, JsonElement other)
    {
        JsonElement? oe = other;
        var of = oe.Prop("fields");
        return new LinkRecord(
            TypeName: typeName,
            Direction: direction,
            OtherKey: oe.Str("key") ?? "(unknown)",
            OtherSummary: of.Str("summary") ?? "",
            OtherStatus: of.Prop("status").Str("name") ?? "");
    }

    private static IReadOnlyList<HistoryRecord> ParseHistories(JsonElement? changelog)
    {
        var list = new List<HistoryRecord>();
        foreach (var h in changelog.Arr("histories"))
        {
            JsonElement? he = h;
            var items = new List<ChangeItem>();
            foreach (var it in he.Arr("items"))
            {
                JsonElement? ie = it;
                items.Add(new ChangeItem(
                    Field: ie.Str("field") ?? "(unknown)",
                    FieldType: ie.Str("fieldtype") ?? "",
                    FromText: ie.Str("fromString"),
                    ToText: ie.Str("toString")));
            }

            list.Add(new HistoryRecord(
                Id: he.Str("id") ?? "",
                Author: Actor(he.Prop("author")),
                Created: he.Date("created"),
                Items: items));
        }

        // Jira does not guarantee changelog ordering; timeline reconstruction depends on it.
        return list.OrderBy(x => x.Created ?? DateTimeOffset.MinValue).ToList();
    }
}
