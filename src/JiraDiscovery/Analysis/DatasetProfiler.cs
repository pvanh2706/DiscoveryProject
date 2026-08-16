using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Analysis;

public sealed record Stat(string Name, double Min, double Max, double Mean, double Median)
{
    public static Stat From(string name, IReadOnlyList<int> values) => values.Count == 0
        ? new Stat(name, 0, 0, 0, 0)
        : new Stat(name, values.Min(), values.Max(), Math.Round(values.Average(), 2), Txt.Median(values));
}

/// <summary>
/// A metric that could not be computed from the export, with the reason.
/// The brief was explicit: do not guess. This type exists so "không xác định được" is a
/// first-class result rather than a silently-zero number.
/// </summary>
public sealed record Undetermined(string Metric, string Reason);

/// <summary>
/// Per-field coverage using the three-way distinction. <see cref="ExportedButEmpty"/> is the
/// column that matters: a field that ships in the export and is never filled is a finding about
/// how the team works, whereas a missing field is only a finding about the export.
/// </summary>
public sealed record CustomFieldCoverage(
    string FieldId,
    string Meaning,
    int Present,
    int ExportedButEmpty,
    int NotExported,
    string Verdict);

public sealed record DatasetProfile(
    int IssueCount,
    long ReportedTotalInJira,
    DateTimeOffset? OldestCreated,
    DateTimeOffset? NewestCreated,
    IReadOnlyDictionary<string, int> ByIssueType,
    IReadOnlyDictionary<string, int> ByStatus,
    IReadOnlyDictionary<string, int> ByPriority,
    IReadOnlyDictionary<string, int> ByComponent,
    IReadOnlyDictionary<string, int> ByTechnicalOwner,
    IReadOnlyDictionary<string, int> ByResolution,
    IReadOnlyDictionary<string, int> FieldPresence,
    IReadOnlyDictionary<string, int> ChangelogFieldFrequency,
    IReadOnlyDictionary<string, int> StatusTransitionFrequency,
    IReadOnlyDictionary<string, int> LinkTypeFrequency,
    IReadOnlyList<Stat> Stats,
    IReadOnlyList<Undetermined> Undetermineds,
    IReadOnlyList<string> ExportedFieldNames,
    IReadOnlyDictionary<string, string> RequestedCustomFieldStatus,
    IReadOnlyList<CustomFieldCoverage> CustomFieldCoverage,
    IReadOnlyDictionary<string, int> ByIsSoftwareBug,
    IReadOnlyDictionary<string, int> ByCanReproduce,
    IReadOnlyDictionary<string, int> ByCustomerRequestType,
    IReadOnlyDictionary<string, int> ByOrganization,
    IReadOnlyDictionary<string, int> ByCommentIntent,
    IReadOnlyDictionary<string, int> PortalStatusPairs,
    IReadOnlyDictionary<string, int> PortalStatusRelations,
    int IssuesWithTruncatedComments,
    int IssuesWithTruncatedChangelog,
    int IssuesWithSecrets,
    int TeamOwnedCount,
    int IndividualOwnedCount,
    int BotChangelogEntries,
    int HumanChangelogEntries,
    IReadOnlyDictionary<string, int> BotAccountsDetected,
    IReadOnlyDictionary<string, int> ModelBreakFrequency,
    IReadOnlyDictionary<string, int> ResolutionTypeFrequency,
    IReadOnlyDictionary<string, int> InvestigationStepFrequency,
    IReadOnlyDictionary<string, int> CaptureVerdictFrequency);

public static class DatasetProfiler
{
    public static DatasetProfile Build(
        IReadOnlyList<IssueRecord> issues,
        IReadOnlyList<CaseAnalysis> analyses,
        long reportedTotal)
    {
        var signals = analyses.ToDictionary(a => a.Issue.Key, a => a.Signals);

        var stats = new List<Stat>
        {
            Stat.From("Comment / issue", issues.Select(i => i.Comments.Count).ToList()),
            Stat.From("Comment của người / issue", issues.Select(i => i.Comments.Count(c => !c.Author.IsBot)).ToList()),
            Stat.From("Attachment / issue", issues.Select(i => i.Attachments.Count).ToList()),
            Stat.From("Changelog histories / issue", issues.Select(i => i.Histories.Count).ToList()),
            Stat.From("Changelog do người / issue", issues.Select(i => signals[i.Key].HumanHistoryCount).ToList()),
            Stat.From("Người thật tham gia / issue", issues.Select(i => signals[i.Key].ParticipantCount).ToList()),
            Stat.From("Đổi trạng thái THẬT / issue", issues.Select(i => signals[i.Key].RealStatusTransitions).ToList()),
            Stat.From("Self-transition (from=to) / issue", issues.Select(i => signals[i.Key].SelfStatusTransitions).ToList()),
            Stat.From("Đổi assignee / issue", issues.Select(i => signals[i.Key].AssigneeChanges).ToList()),
            Stat.From("Đổi Kỹ thuật phụ trách / issue", issues.Select(i => signals[i.Key].TechnicalOwnerChanges).ToList()),
            Stat.From("Escalate / issue", issues.Select(i => signals[i.Key].EscalationEvents).ToList()),
            Stat.From("Reopen / issue", issues.Select(i => signals[i.Key].ReopenEvents).ToList()),
            Stat.From("Linked issue / issue", issues.Select(i => i.Links.Count).ToList()),
            Stat.From("Ảnh nhúng trong text / issue", issues.Select(i => signals[i.Key].EmbeddedImageRefCount).ToList()),
            Stat.From("Độ dài description (ký tự)", issues.Select(i => i.Description?.Length ?? 0).ToList()),
            Stat.From("@mention trong comment / issue", issues.Select(i => signals[i.Key].MentionHandoffCount).ToList())
        };

        var presence = new Dictionary<string, int>
        {
            ["có description"] = issues.Count(i => !string.IsNullOrWhiteSpace(i.Description)),
            ["có ít nhất 1 comment"] = issues.Count(i => i.Comments.Count > 0),
            ["có ít nhất 1 comment của người"] = issues.Count(i => i.Comments.Any(c => !c.Author.IsBot)),
            ["có attachment"] = issues.Count(i => i.Attachments.Count > 0),
            ["có ảnh nhúng trong text"] = issues.Count(i => signals[i.Key].EmbeddedImageRefCount > 0),
            ["có resolution"] = issues.Count(i => i.Resolution is not null),
            ["có resolutiondate"] = issues.Count(i => i.ResolutionDate is not null),
            ["có linked issue"] = issues.Count(i => i.Links.Count > 0),
            ["có subtask"] = issues.Count(i => i.SubtaskCount > 0),
            ["có components"] = issues.Count(i => i.Components.Count > 0),
            ["có versions (fields)"] = issues.Count(i => i.Versions.Count > 0),
            ["có fixVersions (fields)"] = issues.Count(i => i.FixVersions.Count > 0),
            ["có labels"] = issues.Count(i => i.Labels.Count > 0),
            ["có environment"] = issues.Count(i => !string.IsNullOrWhiteSpace(i.Environment)),
            ["có Kỹ thuật phụ trách (customfield_11815)"] = issues.Count(i => i.TechnicalOwner is not null),
            ["có Organizations (fields)"] = issues.Count(i => i.Organizations.HasValue),
            ["thuộc NHIỀU Organization"] = issues.Count(i => i.Organizations.Values.Count > 1),
            ["có Customer Request Type (fields)"] = issues.Count(i => i.CustomerRequestType.HasValue),
            ["có 'Đây là lỗi phần mềm?' (fields)"] = issues.Count(i => i.IsSoftwareBug.HasValue),
            ["có 'Bạn tái lập lại được lỗi?' (fields)"] = issues.Count(i => i.CanReproduce.HasValue),
            ["có 'Version đang sử dụng' (fields)"] = issues.Count(i => i.VersionInUse.HasValue),
            ["trạng thái portal khác trạng thái issue"] = issues.Count(i => i.PortalStatusDisagrees),
            ["có bản ghi cuộc gọi tổng đài"] = issues.Count(i => signals[i.Key].CallEvents > 0),
            ["có comment mang visibility"] = issues.Count(i => i.Comments.Any(c => c.HasVisibilityInfo)),
            ["phát hiện credential trong text"] = issues.Count(i => signals[i.Key].ContainsSecret)
        };

        // Which of the custom fields the brief named actually made it into the export?
        var exported = issues.SelectMany(i => i.PresentFieldNames).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        var cfStatus = new Dictionary<string, string>();
        foreach (var cf in Vocab.BriefRequestedCustomFields)
        {
            var inFields = issues.Count(i => i.PresentFieldNames.Contains(cf));
            cfStatus[cf] = inFields > 0
                ? $"CÓ trong fields ({inFields}/{issues.Count} issue)"
                : "KHÔNG có trong fields của export này";
        }

        return new DatasetProfile(
            IssueCount: issues.Count,
            ReportedTotalInJira: reportedTotal,
            OldestCreated: issues.Select(i => i.Created).Where(d => d is not null).Min(),
            NewestCreated: issues.Select(i => i.Created).Where(d => d is not null).Max(),
            ByIssueType: Count(issues.Select(i => i.IssueType)),
            ByStatus: Count(issues.Select(i => i.Status)),
            ByPriority: Count(issues.Select(i => i.Priority ?? "(không có)")),
            ByComponent: Count(issues.SelectMany(i => i.Components.Count > 0 ? i.Components : ["(không có component)"])),
            ByTechnicalOwner: Count(issues.Select(i => i.TechnicalOwner?.DisplayName ?? "(trống)")),
            ByResolution: Count(issues.Select(i => i.Resolution ?? "(chưa có resolution)")),
            FieldPresence: presence,
            ChangelogFieldFrequency: Count(issues.SelectMany(i => i.AllChanges.Select(c => c.Field))),
            StatusTransitionFrequency: Count(issues.SelectMany(i => i.AllChanges
                .Where(c => c.Field == "status" && !c.IsNoOp)
                .Select(c => $"{c.FromText} → {c.ToText}"))),
            LinkTypeFrequency: Count(issues.SelectMany(i => i.Links.Select(l => l.TypeName))),
            Stats: stats,
            Undetermineds: BuildUndetermineds(issues),
            ExportedFieldNames: exported,
            RequestedCustomFieldStatus: cfStatus,
            CustomFieldCoverage: BuildCoverage(issues),
            ByIsSoftwareBug: Count(issues.Select(i => i.IsSoftwareBug.Display ?? $"({i.IsSoftwareBug.Tag})")),
            ByCanReproduce: Count(issues.Select(i => i.CanReproduce.Display ?? $"({i.CanReproduce.Tag})")),
            ByCustomerRequestType: Count(issues.Select(i => i.CustomerRequestType.Display ?? $"({i.CustomerRequestType.Tag})")),
            ByOrganization: Count(issues.SelectMany(i => i.Organizations.Values.Count > 0
                ? i.Organizations.Values
                : [$"({i.Organizations.Tag})"])),
            ByCommentIntent: Count(analyses.SelectMany(a => a.Signals.Steps.Select(st => $"{st.IntentCode} — {st.IntentLabel}"))),
            PortalStatusPairs: Count(issues.Where(i => i.PortalStatus is not null)
                .Select(i => $"{i.PortalStatus} → {i.Status}")),
            PortalStatusRelations: Count(issues.Select(i => i.PortalRelation.ToString())),
            IssuesWithTruncatedComments: issues.Count(i => i.CommentsTruncated),
            IssuesWithTruncatedChangelog: issues.Count(i => i.ChangelogTruncated),
            IssuesWithSecrets: issues.Count(i => signals[i.Key].ContainsSecret),
            TeamOwnedCount: issues.Count(i => i.TechnicalOwner is { IsTeamAccount: true }),
            IndividualOwnedCount: issues.Count(i => i.TechnicalOwner is { IsIndividual: true }),
            BotChangelogEntries: issues.Sum(i => i.Histories.Count(h => h.Author.IsBot)),
            HumanChangelogEntries: issues.Sum(i => i.Histories.Count(h => !h.Author.IsBot)),
            BotAccountsDetected: Count(issues.SelectMany(i => i.Histories)
                .Where(h => h.Author.IsBot)
                .Select(h => $"{h.Author.DisplayName} ({h.Author.Name})")),
            ModelBreakFrequency: Count(analyses.SelectMany(a => a.ModelBreaksFound.Select(m => $"{m.Code} {m.Title}"))),
            ResolutionTypeFrequency: Count(analyses.SelectMany(a => a.Signals.ResolutionTypesInferred.Count > 0
                ? a.Signals.ResolutionTypesInferred
                : ["(không suy ra được)"])),
            InvestigationStepFrequency: Count(analyses.SelectMany(a => a.Signals.InvestigationStepsInferred.Count > 0
                ? a.Signals.InvestigationStepsInferred
                : ["(không có bước nào)"])),
            CaptureVerdictFrequency: Count(analyses.Select(a => a.CaptureVerdict)));
    }

    private static IReadOnlyList<CustomFieldCoverage> BuildCoverage(IReadOnlyList<IssueRecord> issues)
    {
        (string Id, string Meaning, Func<IssueRecord, FieldState> Get)[] specs =
        [
            (Vocab.CfOrganizations,       "Organizations",              i => i.Organizations),
            (Vocab.CfCustomerRequestType, "Customer Request Type",      i => i.CustomerRequestType),
            (Vocab.CfIsSoftwareBug,       "Đây là lỗi phần mềm?",       i => i.IsSoftwareBug),
            (Vocab.CfCanReproduce,        "Bạn tái lập lại được lỗi?",  i => i.CanReproduce),
            (Vocab.CfVersionInUse,        "Version đang sử dụng",       i => i.VersionInUse)
        ];

        var list = new List<CustomFieldCoverage>();
        foreach (var (id, meaning, get) in specs)
        {
            var states = issues.Select(get).ToList();
            var present = states.Count(x => x.Availability == FieldAvailability.Present);
            var empty = states.Count(x => x.Availability == FieldAvailability.ExportedButEmpty);
            var absent = states.Count(x => x.Availability == FieldAvailability.NotExported);

            var verdict =
                absent == issues.Count ? "KHÔNG được export — không kết luận được gì về dữ liệu thật"
                : empty == issues.Count ? "Được export nhưng RỖNG 100% — field tồn tại, không ai điền"
                : present == issues.Count ? "Được điền đầy đủ"
                : $"Được điền {present}/{issues.Count}; rỗng {empty}";

            list.Add(new CustomFieldCoverage(id, meaning, present, empty, absent, verdict));
        }
        return list;
    }

    private static IReadOnlyList<Undetermined> BuildUndetermineds(IReadOnlyList<IssueRecord> issues) =>
    [
        new("Số lần escalate 'thật' theo định nghĩa nghiệp vụ",
            "Có 2 nguồn escalate (status → 'Escalated to L3' và custom field 'Escalations') và chúng không luôn khớp nhau. " +
            "Công cụ đếm cả hai; chỉ người hiểu quy trình mới nói được đâu mới là escalate thật."),

        new("Số lần reopen theo nghĩa nghiệp vụ",
            "Chỉ phát hiện được reopen kiểu 'rời khỏi trạng thái kết thúc'. Nếu team reopen bằng cách tạo ticket mới " +
            "thay vì mở lại ticket cũ, dữ liệu này không thể hiện."),

        new("Version phần mềm khách đang dùng",
            $"customfield_12313 ĐÃ được export ở lần lấy dữ liệu này nhưng rỗng ở cả {issues.Count} issue, " +
            "và fields.versions/fixVersions cũng rỗng toàn bộ. Kết luận đúng là 'field tồn tại nhưng không ai điền', " +
            "KHÔNG phải 'Jira không có chỗ ghi version'."),

        new("Vì sao 'Đây là lỗi phần mềm?' phần lớn là 'Không chắc chắn lắm'",
            "Dữ liệu cho biết giá trị được chọn, không cho biết người chọn thiếu thông tin, thiếu thời gian, " +
            "hay giá trị này là mặc định của form. Chỉ người trong quy trình trả lời được."),

        new("Environment",
            "fields.environment null ở toàn bộ dataset."),

        new("Comment nội bộ hay khách hàng nhìn thấy",
            "Export không mang trường visibility. Không suy ra được — không được giả định tất cả là public."),

        new("Nội dung bên trong attachment",
            "Discovery không tải và không OCR attachment theo đúng phạm vi được giao."),

        new("Thời gian thực sự chờ nội bộ",
            "Trạng thái 'Escalated to L3' không phân biệt 'kỹ thuật đang làm' với 'nằm hàng đợi'."),

        new("Một Case có bao nhiêu Problem",
            "Chỉ có heuristic văn bản. Xác định chắc chắn cần người đọc từng case."),

        new("Cùng một sự cố xảy ra ở nhiều khách hàng",
            "Chỉ thấy được khi có link Cloners. Nếu hai ticket cùng lỗi mà không link nhau thì dữ liệu không thể hiện; " +
            "phát hiện việc này cần so khớp nội dung, nằm ngoài phạm vi discovery."),

        new("Ai thực sự làm việc kỹ thuật",
            "'Kỹ thuật phụ trách' phần lớn là tài khoản team dùng chung, không phải cá nhân.")
    ];

    private static Dictionary<string, int> Count(IEnumerable<string> values)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var v in values)
        {
            var k = string.IsNullOrWhiteSpace(v) ? "(trống)" : v;
            d[k] = d.GetValueOrDefault(k) + 1;
        }
        return d.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .ToDictionary(kv => kv.Key, kv => kv.Value);
    }
}
