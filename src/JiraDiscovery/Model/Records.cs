namespace JiraDiscovery.Model;

/// <summary>
/// A Jira user reference. Jira returns the same user shape for reporter, assignee, creator,
/// comment author, changelog author, attachment author and the "Kỹ thuật phụ trách" custom field.
/// </summary>
public sealed record ActorRef(string Key, string Name, string DisplayName, string? Email)
{
    public static readonly ActorRef Unknown = new("", "", "(unknown)", null);

    /// <summary>
    /// Known automation logins in this Jira. Two of them exist and together they author roughly
    /// two thirds of all changelog entries:
    ///   * "partner"   → displayName "$SystemAuto"      — status re-stamping, call-centre records
    ///   * "ezmessage" → displayName "ezMessage System"  — rewrites `description` on nearly every message
    /// Counting either as a participant inflates every "how many people touched this case" metric,
    /// and counting ezmessage's description rewrites as human edits makes an ordinary ticket look
    /// like one whose problem statement was fought over.
    /// </summary>
    private static readonly HashSet<string> BotLogins = new(StringComparer.OrdinalIgnoreCase)
    {
        "partner", "ezmessage", "automation", "jira-system"
    };

    public bool IsBot =>
        DisplayName.StartsWith('$') ||
        BotLogins.Contains(Name) ||
        DisplayName.EndsWith(" System", StringComparison.OrdinalIgnoreCase) ||
        (Email?.Contains("system", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// Shared team/queue accounts (displayName "Team ezCrs", "Team ezFolio", ...).
    /// These are NOT individuals — treating them as an owner hides who actually did the work.
    /// </summary>
    public bool IsTeamAccount =>
        DisplayName.StartsWith("Team ", StringComparison.OrdinalIgnoreCase);

    public bool IsIndividual => !IsBot && !IsTeamAccount && !string.IsNullOrEmpty(Name);
}

public sealed record CommentRecord(
    string Id,
    ActorRef Author,
    string Body,
    DateTimeOffset? Created,
    DateTimeOffset? Updated,
    ActorRef? UpdateAuthor,
    bool HasVisibilityInfo);

public sealed record AttachmentRecord(
    string Id,
    string Filename,
    string MimeType,
    long Size,
    ActorRef Author,
    DateTimeOffset? Created)
{
    public bool IsImage => MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
}

public sealed record ChangeItem(
    string Field,
    string FieldType,
    string? FromText,
    string? ToText)
{
    public bool IsNoOp => string.Equals(FromText, ToText, StringComparison.Ordinal);
}

public sealed record HistoryRecord(
    string Id,
    ActorRef Author,
    DateTimeOffset? Created,
    IReadOnlyList<ChangeItem> Items);

public sealed record LinkRecord(
    string TypeName,
    string Direction,
    string OtherKey,
    string OtherSummary,
    string OtherStatus);

/// <summary>
/// The internal analysis model. Deliberately NOT a Canonical Case: it carries only what the
/// export actually contains, plus explicit "was this field present at all?" flags so the profiler
/// can distinguish "empty" from "not exported".
/// </summary>
public sealed record IssueRecord(
    string Key,
    string Id,
    string Summary,
    string? Description,
    string IssueType,
    string Status,
    string? Priority,
    string? Resolution,
    DateTimeOffset? Created,
    DateTimeOffset? Updated,
    DateTimeOffset? ResolutionDate,
    ActorRef Reporter,
    ActorRef Assignee,
    ActorRef Creator,
    ActorRef? TechnicalOwner,
    IReadOnlyList<string> Components,
    IReadOnlyList<string> Versions,
    IReadOnlyList<string> FixVersions,
    IReadOnlyList<string> Labels,
    string? Environment,
    // ---- Service-desk custom fields, read from `fields` (current value wins over changelog) ----
    FieldState Organizations,
    FieldState CustomerRequestType,
    FieldState IsSoftwareBug,
    FieldState CanReproduce,
    FieldState VersionInUse,
    /// <summary>Portal-reported status carried inside customfield_10410, independent of fields.status.</summary>
    string? PortalStatus,
    DateTimeOffset? PortalStatusDate,
    IReadOnlyList<CommentRecord> Comments,
    IReadOnlyList<AttachmentRecord> Attachments,
    IReadOnlyList<LinkRecord> Links,
    IReadOnlyList<HistoryRecord> Histories,
    int SubtaskCount,
    int CommentTotalReported,
    int ChangelogTotalReported,
    IReadOnlyList<string> PresentFieldNames)
{
    /// <summary>True when Jira reported more comments than the export carried (silent truncation).</summary>
    public bool CommentsTruncated => CommentTotalReported > Comments.Count;

    public bool ChangelogTruncated => ChangelogTotalReported > Histories.Count;

    public TimeSpan? TimeToResolution =>
        Created is { } c && ResolutionDate is { } r ? r - c : null;

    public IEnumerable<ChangeItem> AllChanges => Histories.SelectMany(h => h.Items);

    /// <summary>Human comments in chronological order — the only place the handling story is told.</summary>
    public IEnumerable<CommentRecord> HumanComments =>
        Comments.Where(c => !c.Author.IsBot).OrderBy(c => c.Created ?? DateTimeOffset.MinValue);

    /// <summary>
    /// How the customer-facing portal status relates to the internal one.
    /// Only <see cref="PortalStatusRelation.Unmapped"/> is evidence of a real divergence — the rest
    /// is the same state written in a different language.
    /// </summary>
    public PortalStatusRelation PortalRelation
    {
        get
        {
            if (PortalStatus is null) return PortalStatusRelation.NoPortalStatus;
            if (PortalStatus.Equals(Status, StringComparison.OrdinalIgnoreCase)) return PortalStatusRelation.Identical;
            return Vocab.PortalStatusAliases.TryGetValue(PortalStatus, out var mapped) &&
                   mapped.Equals(Status, StringComparison.OrdinalIgnoreCase)
                ? PortalStatusRelation.KnownAlias
                : PortalStatusRelation.Unmapped;
        }
    }

    /// <summary>Reserved for a genuine mismatch — not merely a Vietnamese label.</summary>
    public bool PortalStatusDisagrees => PortalRelation == PortalStatusRelation.Unmapped;
}

public enum PortalStatusRelation
{
    NoPortalStatus,
    /// <summary>Same string on both sides.</summary>
    Identical,
    /// <summary>Different string, but a known customer-facing translation of the same state.</summary>
    KnownAlias,
    /// <summary>Neither identical nor a known alias — needs a human to judge.</summary>
    Unmapped
}
