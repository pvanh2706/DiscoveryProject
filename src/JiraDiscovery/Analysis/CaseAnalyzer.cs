using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Analysis;

/// <summary>A single stated observation with its evidence level and how it was derived.</summary>
public sealed record Claim(string Text, Evidence Level, string Basis)
{
    public string Tag => Level switch
    {
        Evidence.Verified or Evidence.Supported => "FACT",
        Evidence.Plausible or Evidence.Speculative => "INFERENCE",
        Evidence.Invalidated => "INVALIDATED",
        _ => "UNKNOWN"
    };
}

/// <summary>A named piece of evidence with where it lives and whether a machine can read it.</summary>
public sealed record EvidenceItem(
    string Kind,
    string Where,
    string What,
    bool MachineReadable,
    string Visibility,
    Evidence Level);

public sealed record CaseAnalysis(
    IssueRecord Issue,
    CaseSignals Signals,
    TimelineBuilder.Result Timeline,
    IReadOnlyList<Claim> Problems,
    IReadOnlyList<Claim> Context,
    IReadOnlyList<EvidenceItem> EvidenceItems,
    IReadOnlyList<NarrativeStep> InvestigationSteps,
    IReadOnlyList<Claim> InvestigationNotes,
    IReadOnlyList<NarrativeStep> ResolutionSteps,
    IReadOnlyList<string> ResolutionTypes,
    string ResolutionDetailState,
    IReadOnlyList<Claim> ResolutionNotes,
    IReadOnlyList<string> MissingKnowledge,
    IReadOnlyList<string> UnknownKinds,
    string CaptureVerdict,
    IReadOnlyList<string> CaptureNotes,
    IReadOnlyList<string> SuggestedQuestions,
    IReadOnlyList<ModelBreak> ModelBreaksFound);

/// <summary>
/// Produces the narrative sections of the per-case report.
///
/// Rule enforced throughout: an inference is never promoted to a fact, and a root cause is never
/// invented. Where the data does not say why something happened, the report says UNKNOWN and names
/// what would have to be asked.
/// </summary>
public static class CaseAnalyzer
{
    public static CaseAnalysis Analyze(IssueRecord issue, CaseSignals s)
    {
        var timeline = TimelineBuilder.Build(issue);
        var investigation = Narrative.InvestigationSteps(s.Steps);
        var resolution = Narrative.ResolutionSteps(s.Steps);

        return new CaseAnalysis(
            Issue: issue,
            Signals: s,
            Timeline: timeline,
            Problems: BuildProblems(issue, s),
            Context: BuildContext(issue, s),
            EvidenceItems: BuildEvidence(issue, s),
            InvestigationSteps: investigation,
            InvestigationNotes: BuildInvestigationNotes(issue, s, investigation),
            ResolutionSteps: resolution,
            ResolutionTypes: s.ResolutionTypesInferred.Count > 0 ? s.ResolutionTypesInferred : ["UNKNOWN"],
            ResolutionDetailState: ResolutionState(s, resolution.Count),
            ResolutionNotes: BuildResolutionNotes(issue, s, resolution),
            MissingKnowledge: BuildMissingKnowledge(issue, s),
            UnknownKinds: ClassifyUnknowns(issue, s),
            CaptureVerdict: CaptureVerdict(s),
            CaptureNotes: CaptureNotes(issue, s),
            SuggestedQuestions: SuggestQuestions(issue, s),
            ModelBreaksFound: FindModelBreaks(issue, s));
    }

    // ---------------------------------------------------------------- Problems
    private static IReadOnlyList<Claim> BuildProblems(IssueRecord issue, CaseSignals s)
    {
        var claims = new List<Claim>
        {
            new($"Summary khách/support ghi: \"{Txt.Quote(issue.Summary, 200)}\"",
                Evidence.Supported, "fields.summary")
        };

        if (s.HasDescription)
        {
            claims.Add(new($"Description {s.DescriptionLength} ký tự" +
                           (s.DescriptionIsTemplate ? " — là biểu mẫu điền sẵn, không phải mô tả tự do" : ""),
                Evidence.Supported, "fields.description"));

            var firstSentence = Txt.StripMarkup(issue.Description).Split('.').FirstOrDefault() ?? "";
            if (firstSentence.Length > 20)
                claims.Add(new($"Triệu chứng được ghi trực tiếp: \"{Txt.Quote(firstSentence, 220)}\"",
                    Evidence.Supported, "câu đầu description"));
        }
        else
        {
            claims.Add(new("Không có description — triệu chứng chỉ suy được từ summary và comment.",
                Evidence.Supported, "description = null"));
        }

        // --- What kind of problem is it? Now answerable from the triage fields. ---
        claims.Add(issue.IsSoftwareBug.HasValue
            ? new($"Phân loại lỗi (trường \"Đây là lỗi phần mềm?\"): **{issue.IsSoftwareBug.Display}**",
                Evidence.Supported, $"fields.{Vocab.CfIsSoftwareBug}")
            : new($"\"Đây là lỗi phần mềm?\": {issue.IsSoftwareBug.Describe()}",
                Evidence.Supported, $"fields.{Vocab.CfIsSoftwareBug}"));

        if (s.BugFlagUncertain)
            claims.Add(new("Triage KHÔNG kết luận được đây có phải lỗi phần mềm hay không. " +
                           "Đây không phải \"chưa điền\" — có người đã chủ động chọn phương án \"không chắc chắn\".",
                Evidence.Supported, "giá trị option được chọn"));

        claims.Add(issue.CanReproduce.HasValue
            ? new($"Tái lập được lỗi? **{issue.CanReproduce.Display}**",
                Evidence.Supported, $"fields.{Vocab.CfCanReproduce}")
            : new($"Tái lập được lỗi?: {issue.CanReproduce.Describe()}",
                Evidence.Supported, $"fields.{Vocab.CfCanReproduce}"));

        if (s.CannotReproduce)
            claims.Add(new("Không tái lập được — nghĩa là mọi kết luận nguyên nhân sau này đều KHÔNG kiểm chứng được bằng thực nghiệm.",
                Evidence.Supported, "trường tái lập = Không"));

        // --- One problem or several? ---
        var multi = new List<string>();
        if (s.MultiProblemMarkersFound.Count > 0) multi.Add($"từ khoá chuyển ý ({string.Join(", ", s.MultiProblemMarkersFound)})");
        if (s.NumberedItemsInDescription > 1) multi.Add($"{s.NumberedItemsInDescription} mục đánh số");
        if (issue.Components.Count > 1) multi.Add($"{issue.Components.Count} component");
        if (s.IssueTypeChanges > 0) multi.Add("issue type bị đổi giữa chừng");
        if (s.MultiOrganization) multi.Add($"{s.OrganizationCount} organization");

        claims.Add(multi.Count > 0
            ? new($"Dấu hiệu NHIỀU HƠN 1 problem: {string.Join("; ", multi)}. Chưa đủ căn cứ khẳng định số lượng chính xác.",
                Evidence.Plausible, "heuristic văn bản + cấu trúc")
            : new("Không thấy dấu hiệu tách vấn đề — GIẢ ĐỊNH 1 problem, chỉ dựa trên việc KHÔNG tìm thấy từ khoá (bằng chứng yếu).",
                Evidence.Speculative, "không khớp marker nào"));

        // --- Root cause: never invented. ---
        claims.Add(s.HasRootCauseLanguage
            ? new($"Có ngôn ngữ nêu nguyên nhân ({string.Join(", ", s.RootCauseTermsFound)}). " +
                  "Tool KHÔNG khẳng định đó là root cause thật — cần người đọc xác nhận là nguyên nhân hay chỉ mô tả hiện tượng.",
                Evidence.Plausible, "khớp từ khoá nguyên nhân")
            : new("Root cause: **UNKNOWN**. Không có câu chữ nào nêu nguyên nhân. Tool không suy đoán thay.",
                Evidence.Supported, "quét từ khoá, không khớp"));

        return claims;
    }

    // ---------------------------------------------------------------- Context
    private static IReadOnlyList<Claim> BuildContext(IssueRecord issue, CaseSignals s)
    {
        var claims = new List<Claim>();

        // Organizations now come from `fields` — current value, not replayed history.
        claims.Add(issue.Organizations.HasValue
            ? new($"Organization ({issue.Organizations.Values.Count}): {Txt.Quote(issue.Organizations.Display, 200)}",
                Evidence.Supported, $"fields.{Vocab.CfOrganizations}")
            : new($"Organization: {issue.Organizations.Describe()}", Evidence.Supported, $"fields.{Vocab.CfOrganizations}"));

        if (s.MultiOrganization)
            claims.Add(new($"Ticket này gắn **{s.OrganizationCount} organization** cùng lúc — một Case trải trên nhiều khách hàng.",
                Evidence.Supported, "mảng organizations > 1 phần tử"));

        claims.Add(issue.CustomerRequestType.HasValue
            ? new($"Customer Request Type (khách chọn khi gửi): \"{Txt.Quote(issue.CustomerRequestType.Display, 160)}\"",
                Evidence.Supported, $"fields.{Vocab.CfCustomerRequestType}")
            : new($"Customer Request Type: {issue.CustomerRequestType.Describe()}",
                Evidence.Supported, $"fields.{Vocab.CfCustomerRequestType}"));

        claims.Add(new($"Issue Type nội bộ gán: {issue.IssueType}" +
                       (s.IssueTypeChanges > 0 ? $" (đã đổi {s.IssueTypeChanges} lần)" : ""),
            Evidence.Supported, "fields.issuetype + changelog"));

        if (s.RequestTypeContradictsIssueType)
            claims.Add(new("Kênh tiếp nhận và kỹ thuật **phân loại khác nhau**: khách gửi theo một loại yêu cầu, " +
                           "nội bộ gán một issue type khác hẳn về bản chất.",
                Evidence.Supported, "so sánh 2 trường phân loại"));

        claims.Add(new($"Component: {(issue.Components.Count > 0 ? string.Join(", ", issue.Components) : "UNKNOWN (rỗng)")}",
            Evidence.Supported, "fields.components"));

        claims.Add(new($"Status: {issue.Status}; priority: {issue.Priority ?? "UNKNOWN"}",
            Evidence.Supported, "fields.status/priority"));

        if (issue.PortalStatus is not null)
            claims.Add(issue.PortalRelation switch
            {
                PortalStatusRelation.Identical =>
                    new Claim($"Trạng thái portal khách = trạng thái issue (\"{issue.PortalStatus}\").",
                        Evidence.Supported, "currentStatus"),
                PortalStatusRelation.KnownAlias =>
                    new Claim($"Khách nhìn thấy \"{issue.PortalStatus}\", nội bộ thấy \"{issue.Status}\" — " +
                              "**cùng một trạng thái, khác cách gọi** (nhãn tiếng Việt hướng khách hàng). " +
                              "Không phải mâu thuẫn, nhưng là hai bộ từ vựng song song.",
                        Evidence.Supported, "bảng alias quan sát được trong dataset"),
                _ =>
                    new Claim($"Trạng thái portal \"{issue.PortalStatus}\" KHÔNG khớp và KHÔNG nằm trong bảng alias " +
                              $"của trạng thái issue \"{issue.Status}\" — cần người xác nhận đây có phải mâu thuẫn thật.",
                        Evidence.Plausible, "không tra được trong bảng alias")
            });

        // Version: the whole point of the re-export.
        claims.Add(new($"Version đang sử dụng (`{Vocab.CfVersionInUse}`): {issue.VersionInUse.Describe()}",
            Evidence.Supported, $"fields.{Vocab.CfVersionInUse}"));

        claims.Add(new($"fields.versions / fixVersions: {(issue.Versions.Count == 0 && issue.FixVersions.Count == 0 ? "cả hai rỗng" : $"{string.Join(",", issue.Versions)} / {string.Join(",", issue.FixVersions)}")}",
            Evidence.Supported, "fields.versions/fixVersions"));

        claims.Add(string.IsNullOrWhiteSpace(issue.Environment)
            ? new("Environment: ĐƯỢC EXPORT NHƯNG RỖNG — không ai điền.", Evidence.Supported, "fields.environment = null")
            : new($"Environment: {Txt.Quote(issue.Environment, 200)}", Evidence.Supported, "fields.environment"));

        var site = issue.AllChanges.LastOrDefault(i => i.Field == Vocab.ChSite && !string.IsNullOrWhiteSpace(i.ToText));
        if (site is not null)
            claims.Add(new($"Cơ sở (Site): {Txt.Quote(site.ToText, 120)}" + (s.SiteChanges > 1 ? $" — đổi {s.SiteChanges} lần" : "") +
                           " _(lấy từ changelog vì không có trong fields)_",
                Evidence.Supported, $"changelog '{Vocab.ChSite}'"));

        if (issue.Created is { } c && issue.Updated is { } u)
            claims.Add(new($"Vòng đời: {Txt.Duration(u - c)} (tạo {c:yyyy-MM-dd HH:mm} → cập nhật cuối {u:yyyy-MM-dd HH:mm})",
                Evidence.Supported, "created/updated"));

        claims.Add(new("Gần thời điểm lỗi có thay đổi gì không (deploy/release/config): **UNKNOWN** — " +
                       "dataset không chứa bất kỳ tham chiếu build, commit hay release nào.",
            Evidence.Supported, "không có nguồn"));

        return claims;
    }

    // ---------------------------------------------------------------- Evidence
    private static IReadOnlyList<EvidenceItem> BuildEvidence(IssueRecord issue, CaseSignals s)
    {
        var items = new List<EvidenceItem>();
        const string vis = "UNDETERMINED (export không có trường visibility)";

        if (s.HasDescription)
            items.Add(new("DESCRIPTION", "fields.description",
                Txt.Quote(issue.Description, 240), true, "khách hàng thấy được (giả định portal)", Evidence.Supported));

        foreach (var step in s.Steps)
            items.Add(new(
                Kind: step.ImageOnly ? "COMMENT_IMAGE_ONLY" : "COMMENT",
                Where: $"comment #{step.Order} — {step.Actor} — {step.When:MM-dd HH:mm}",
                What: step.Quote,
                MachineReadable: !step.ImageOnly,
                Visibility: vis,
                Level: Evidence.Supported));

        foreach (var a in issue.Attachments.Take(10))
            items.Add(new("ATTACHMENT", $"{a.Author.DisplayName} — {a.Created:MM-dd HH:mm}",
                $"{Txt.Md(a.Filename)} ({a.MimeType}, {a.Size / 1024} KB) — nội dung KHÔNG đọc được (không tải, không OCR)",
                false, vis, Evidence.Supported));

        foreach (var l in issue.Links.Take(8))
            items.Add(new("LINKED_ISSUE", $"{l.TypeName} / {l.Direction}",
                $"{l.OtherKey} ({l.OtherStatus}): \"{Txt.Quote(l.OtherSummary, 120)}\"",
                true, "nội bộ", Evidence.Supported));

        if (s.CallEvents > 0)
            items.Add(new("PHONE_CALL", "changelog C247RecordURL",
                $"{s.CallEvents} bản ghi cuộc gọi — nội dung nằm NGOÀI Jira, không đọc được",
                false, "nội bộ", Evidence.Supported));

        // Structured triage fields are evidence too — and unlike comments they are unambiguous.
        if (issue.IsSoftwareBug.HasValue)
            items.Add(new("TRIAGE_FIELD", $"fields.{Vocab.CfIsSoftwareBug}",
                $"Đây là lỗi phần mềm? = \"{issue.IsSoftwareBug.Display}\"", true, "nội bộ", Evidence.Supported));

        if (issue.CanReproduce.HasValue)
            items.Add(new("TRIAGE_FIELD", $"fields.{Vocab.CfCanReproduce}",
                $"Bạn tái lập lại được lỗi? = \"{issue.CanReproduce.Display}\"", true, "nội bộ", Evidence.Supported));

        if (s.ContainsSecret)
            items.Add(new("SENSITIVE", "trong comment",
                $"Phát hiện {string.Join(", ", s.SecretKindsFound)} — đã mask, KHÔNG được tái sử dụng",
                true, "ĐÃ LỘ trong ticket", Evidence.Supported));

        return items;
    }

    // ---------------------------------------------------------------- Investigation
    private static IReadOnlyList<Claim> BuildInvestigationNotes(
        IssueRecord issue, CaseSignals s, IReadOnlyList<NarrativeStep> steps)
    {
        var notes = new List<Claim>();

        if (s.Steps.Count == 0)
        {
            notes.Add(new("**Investigation knowledge missing.** Không có comment nào của người — " +
                          "không khôi phục được bất kỳ bước điều tra nào.", Evidence.Supported, "0 comment người"));
            return notes;
        }

        if (steps.Count == 0)
        {
            notes.Add(new("**Investigation knowledge missing.** Có comment nhưng không comment nào mang tính điều tra " +
                          "(hỏi khách, báo kết quả kiểm tra, làm việc đối tác).", Evidence.Supported, "phân loại ý định comment"));
        }

        if (s.NoConclusionEverStated && s.Steps.Count > 0)
            notes.Add(new("Không có bước nào báo **kết quả** kiểm tra. Case có hoạt động nhưng không có kết luận nào được viết ra.",
                Evidence.Plausible, "không có comment intent = REPORT_CHECK"));

        var handoffs = steps.Where(x => x.IntentCode == "HANDOFF").ToList();
        if (handoffs.Count > 0)
            notes.Add(new($"Case đổi tay {handoffs.Count} lần qua comment " +
                          $"({string.Join(" → ", handoffs.Select(h => h.Actor))}). " +
                          "Việc bàn giao này KHÔNG xuất hiện ở trường assignee.",
                Evidence.Plausible, "@mention + từ khoá chuyển việc"));

        if (s.CannotReproduce)
            notes.Add(new(steps.Count > 0
                    ? "Vì không tái lập được lỗi, các bước kiểm tra ở bảng trên không thể dẫn tới xác minh nguyên nhân — " +
                      "chỉ có thể quan sát trạng thái hiện tại."
                    : "Trường tái lập ghi rõ là KHÔNG tái lập được, nên kể cả nếu có điều tra thì cũng không xác minh được nguyên nhân bằng thực nghiệm.",
                Evidence.Supported, "trường tái lập = Không"));

        if (steps.Count > 0)
            notes.Add(new("Thứ tự bước là FACT (theo timestamp comment); **ý định của từng bước là INFERENCE** " +
                          "(khớp từ khoá). Kết quả của mỗi bước phần lớn KHÔNG được ghi lại.",
                Evidence.Supported, "giới hạn phương pháp"));

        return notes;
    }

    // ---------------------------------------------------------------- Resolution
    /// <param name="resolutionStepCount">
    /// Number of comments that actually deliver an answer. Without this the state could claim
    /// PARTIAL ("we know roughly what was done") on a case whose comments never said anything was
    /// done at all — the two statements contradicted each other in an earlier version.
    /// </param>
    private static string ResolutionState(CaseSignals s, int resolutionStepCount)
    {
        if (!s.HasResolutionField) return "NOT_RESOLVED — case chưa đóng";
        if (resolutionStepCount == 0)
            return "MISSING — case đã đóng nhưng KHÔNG comment nào nói đã làm gì";
        if (s.EndsWithUnexplainedOutcome) return "MISSING — chỉ có câu báo xong, không có bước nào giải thích";
        if (s.HasOutcomeOnlyClosure) return "MISSING — comment chốt chỉ báo kết quả";
        if (!s.HasRootCauseLanguage) return "PARTIAL — biết đã làm gì ở mức thô, KHÔNG biết vì sao";
        return "PARTIAL — có ngôn ngữ nguyên nhân, cần người xác nhận";
    }

    private static IReadOnlyList<Claim> BuildResolutionNotes(
        IssueRecord issue, CaseSignals s, IReadOnlyList<NarrativeStep> steps)
    {
        var notes = new List<Claim>();

        notes.Add(new($"Loại hành động suy ra: **{string.Join(" + ", s.ResolutionTypesInferred.Count > 0 ? s.ResolutionTypesInferred : ["UNKNOWN"])}**",
            Evidence.Plausible, "khớp từ khoá hành động"));

        if (steps.Count == 0)
            notes.Add(new("Không có comment nào mang tính trả lời/kết thúc. Resolution detail: **MISSING**.",
                Evidence.Supported, "phân loại ý định comment"));

        notes.Add(new($"Actor của resolution: **UNKNOWN**. Jira chỉ lưu giá trị `{issue.Resolution ?? "(trống)"}` — " +
                      "không lưu ai thực hiện, làm gì, lúc nào.",
            Evidence.Supported, "fields.resolution"));

        if (s.TimeToResolution is { } t)
            notes.Add(new($"Từ tạo đến resolutiondate: {Txt.Duration(t)}.", Evidence.Supported, "created/resolutiondate"));

        if (s.ReopenEvents > 0)
            notes.Add(new($"⚠ Resolution từng được ghi rồi **bị rút lại** ({s.ReopenEvents} lần rời trạng thái kết thúc). " +
                          "Snapshot chỉ thấy trạng thái cuối và mất hoàn toàn thông tin \"đã kết luận xong và kết luận đó sai\".",
                Evidence.Supported, "changelog status"));

        if (s.BugFlagSaysNotSoftware)
            notes.Add(new("Triage kết luận **không phải lỗi phần mềm** — với loại case này, tri thức đáng lưu " +
                          "có thể không phải root cause kỹ thuật mà là \"khách hiểu nhầm/thao tác sai ở đâu\".",
                Evidence.Supported, "trường phân loại lỗi"));

        if (!s.HasRootCauseLanguage)
            notes.Add(new("Không ép Case phải có root cause: dữ liệu không có, và tool KHÔNG suy đoán thay.",
                Evidence.Supported, "nguyên tắc phân tích"));

        return notes;
    }

    // ---------------------------------------------------------------- Missing knowledge
    private static IReadOnlyList<string> BuildMissingKnowledge(IssueRecord issue, CaseSignals s)
    {
        var missing = new List<string>();

        if (!s.HasRootCauseLanguage) missing.Add("**root cause** — không có câu nào nêu nguyên nhân");
        if (s.ResolutionTypesInferred.Count == 0) missing.Add("**actions taken** — không suy ra được loại hành động nào");
        if (s.EndsWithUnexplainedOutcome || s.HasOutcomeOnlyClosure) missing.Add("**chi tiết hành động** — chỉ có câu báo xong");
        if (!s.HasResolutionField) missing.Add("**resolution** — case chưa đóng");
        if (s.NoConclusionEverStated) missing.Add("**kết quả kiểm tra** — không bước nào báo tìm thấy gì");

        missing.Add("**verification** — không có bằng chứng ai kiểm chứng lại sau khi xử lý");

        if (s.CannotReproduce) missing.Add("**reproduction steps** — trường tái lập ghi rõ là KHÔNG tái lập được");
        else if (!s.InvestigationStepsInferred.Contains("REPRO_REQUEST")) missing.Add("**reproduction steps** — không thấy yêu cầu tái lập");

        if (!s.HasDescription) missing.Add("**mô tả vấn đề ban đầu**");
        if (s.AttachmentCount > 0 || s.EmbeddedImageRefCount > 0)
            missing.Add($"**nội dung {s.AttachmentCount} attachment / {s.EmbeddedImageRefCount} ảnh nhúng** — không tải, không OCR");

        if (!issue.VersionInUse.HasValue)
            missing.Add($"**affected version** — `{Vocab.CfVersionInUse}` {issue.VersionInUse.Describe()}");

        if (string.IsNullOrWhiteSpace(issue.Environment)) missing.Add("**environment** — field có nhưng rỗng");
        if (s.CallEvents > 0) missing.Add($"**nội dung {s.CallEvents} cuộc gọi** — chỉ có bản ghi, không có bản chữ");
        if (s.CommentCount > 0 && !s.AnyCommentHasVisibilityInfo)
            missing.Add("**visibility của comment** — không biết nội bộ hay khách thấy");
        if (s.HasResolutionField) missing.Add("**actor của resolution** — Jira chỉ ghi giá trị, không ghi người");
        if (s.BugFlagUncertain) missing.Add("**kết luận phân loại** — triage dừng ở \"không chắc chắn\"");
        if (!s.WaitingCustomerLanguage && s.HasResolutionField) missing.Add("**customer confirmation**");

        return missing;
    }

    /// <summary>
    /// The Unknown taxonomy the brief asked for. With the triage fields available, several of these
    /// are now FACT-based rather than guessed from status alone.
    /// </summary>
    private static IReadOnlyList<string> ClassifyUnknowns(IssueRecord issue, CaseSignals s)
    {
        var kinds = new List<string>();

        if (Vocab.IsWaitingCustomer(issue.Status) || (s.WaitingCustomerEpisodes > 0 && !s.HasResolutionField))
            kinds.Add("**WAITING_CUSTOMER** — case dừng vì đang chờ khách, không phải vì đã điều tra xong. (FACT: changelog status)");

        if (s.IsEscalatedUnresolved)
            kinds.Add("**WAITING_INTERNAL** — đang ở `Escalated to L3`, chưa có resolution. (FACT: status + resolution)");

        if (s.BugFlagUncertain)
            kinds.Add("**NEEDS_INVESTIGATION** — triage chọn \"không chắc chắn lắm\" cho câu hỏi có phải lỗi phần mềm. " +
                      "Đây là unknown được con người **chủ động thừa nhận**, không phải do bỏ trống. (FACT: giá trị option)");

        if (s.CannotReproduce)
            kinds.Add("**UNAVAILABLE** — không tái lập được lỗi, nên bằng chứng thực nghiệm không tồn tại và " +
                      "sẽ không xuất hiện về sau. (FACT: trường tái lập = Không)");

        if (s.KnowledgeOnlyInImages)
            kinds.Add("**UNAVAILABLE** — tri thức tồn tại nhưng nằm trong ảnh, không đọc được bằng text. (INFERENCE)");

        if (s.CallEvents > 0)
            kinds.Add("**UNAVAILABLE** — một phần trao đổi qua điện thoại, không có bản chữ trong Jira. (FACT: C247RecordURL)");

        if (!s.HasResolutionField && !s.IsEscalatedUnresolved && !Vocab.IsWaitingCustomer(issue.Status))
            kinds.Add("**NEEDS_INVESTIGATION** — case còn mở, không có tín hiệu đang chờ ai. (FACT: status + resolution)");

        if (s.HasResolutionField && !s.HasRootCauseLanguage)
            kinds.Add("**UNDETERMINED** — case đã đóng nên sẽ không ai điều tra thêm; tri thức mất trừ khi hỏi lại người xử lý. (INFERENCE)");

        if (kinds.Count == 0)
            kinds.Add("**UNDETERMINED** — không đủ tín hiệu để phân loại lý do thiếu tri thức.");

        return kinds;
    }

    // ---------------------------------------------------------------- Capture opportunity
    private static string CaptureVerdict(CaseSignals s)
    {
        if (s.Steps.Count == 0 && !s.HasDescription) return "NOT_RECOVERABLE";
        if (s.Steps.Count == 0) return "HUMAN_INPUT_REQUIRED";
        if (s.KnowledgeOnlyInImages && !s.HasRootCauseLanguage) return "HUMAN_INPUT_REQUIRED";
        if (s.NoConclusionEverStated) return "HUMAN_INPUT_REQUIRED";
        if (s.HasRootCauseLanguage && s.ResolutionTypesInferred.Count > 0) return "HUMAN_CONFIRMATION_REQUIRED";
        if (s.ResolutionTypesInferred.Count > 0) return "AI_CAN_DRAFT";
        return "HUMAN_INPUT_REQUIRED";
    }

    private static IReadOnlyList<string> CaptureNotes(IssueRecord issue, CaseSignals s)
    {
        var notes = new List<string>();

        notes.Add($"**AI dựng được KHÔNG cần hỏi ai:** timeline {s.RealStatusTransitions} lần đổi trạng thái thật, " +
                  $"{s.EscalationEvents} lần escalate, {s.Steps.Count} lượt trao đổi của người, " +
                  $"{s.MentionHandoffCount} lần bàn giao qua @mention. Đây là phần rẻ nhất và chính xác nhất.");

        if (issue.IsSoftwareBug.HasValue || issue.CanReproduce.HasValue)
            notes.Add($"**AI đọc thẳng được từ field:** phân loại lỗi = \"{issue.IsSoftwareBug.Display ?? "?"}\", " +
                      $"tái lập = \"{issue.CanReproduce.Display ?? "?"}\", organization = \"{issue.Organizations.Display ?? "?"}\". " +
                      "Không cần suy đoán, không cần hỏi.");

        var checks = s.Steps.Where(x => x.IntentCode == "REPORT_CHECK").ToList();
        if (checks.Count > 0)
            notes.Add($"**AI draft được nháp từ {checks.Count} comment báo kết quả kiểm tra**, ví dụ: " +
                      $"\"{checks[0].Quote}\" — nhưng đây là lời kể, chưa phải kết luận đã xác minh.");

        if (s.ResolutionTypesInferred.Count > 0)
            notes.Add($"**AI draft được câu mở đầu ở mức loại hành động:** \"Case xử lý theo hướng " +
                      $"{string.Join(" + ", s.ResolutionTypesInferred)}\" — dựa trên từ khoá, cần người sửa.");

        if (s.EmbeddedImageRefCount > 0 || s.AttachmentCount > 0)
            notes.Add($"**Mắt xích thiếu:** {s.EmbeddedImageRefCount} ảnh nhúng + {s.AttachmentCount} attachment. " +
                      "Không đọc được ảnh thì trần của mọi phương án capture đều thấp ở case này.");

        if (s.EndsWithUnexplainedOutcome || s.HasOutcomeOnlyClosure)
            notes.Add("**Điểm chèn tự nhiên:** case kết thúc bằng câu báo xong — đúng thời điểm nên hỏi 1 câu, " +
                      "thay vì bắt viết tài liệu sau đó.");

        if (s.NoConclusionEverStated)
            notes.Add("**Không có gì để draft về nguyên nhân.** Mọi nội dung nguyên nhân sẽ phải đến từ con người.");

        return notes;
    }

    /// <summary>
    /// The "one question" section. The point is to ask the fewest, most specific questions the data
    /// cannot answer — not to hand the engineer a form.
    /// </summary>
    private static IReadOnlyList<string> SuggestQuestions(IssueRecord issue, CaseSignals s)
    {
        var qs = new List<string>();

        if (s.BugFlagUncertain)
            qs.Add("\"Cuối cùng đây có phải lỗi phần mềm không?\" — trường triage đang dừng ở *không chắc chắn*.");

        if (s.NoConclusionEverStated && s.Steps.Count > 0)
            qs.Add("\"Bạn đã kiểm tra và thấy gì?\" — case có hoạt động nhưng chưa comment nào ghi kết quả.");

        if (!s.HasRootCauseLanguage && s.HasResolutionField)
            qs.Add("\"Nguyên nhân cuối cùng là gì?\" — hỏi đúng lúc bấm Resolve.");

        if (s.ResolutionTypesInferred.Contains("CONFIG_CHANGE"))
            qs.Add("\"Bạn đã đổi cấu hình/mapping nào, ở màn hình nào?\"");
        if (s.ResolutionTypesInferred.Contains("DATA_FIX"))
            qs.Add("\"Bạn đã sửa bảng/bản ghi nào?\"");
        if (s.ResolutionTypesInferred.Contains("CODE_FIX"))
            qs.Add("\"Bản build/commit nào chứa fix này?\"");
        if (s.ResolutionTypesInferred.Contains("EXTERNAL_SYSTEM_ACTION"))
            qs.Add("\"Đối tác đã làm gì để hết lỗi?\"");
        if (s.BugFlagSaysNotSoftware || s.ResolutionTypesInferred.Contains("USER_GUIDANCE"))
            qs.Add("\"Khách làm sai ở bước nào? Chỗ nào trong sản phẩm khiến họ hiểu nhầm?\"");

        if (s.CannotReproduce)
            qs.Add("\"Cần điều kiện gì để tái lập? Nếu không tái lập được thì dựa vào đâu để kết luận?\"");
        if (s.KnowledgeOnlyInImages)
            qs.Add("\"Ảnh bạn gửi thể hiện điều gì? 1 câu là đủ.\"");
        if (s.DeEscalationEvents > 0)
            qs.Add("\"Vì sao case bị trả ngược từ L3 về support?\"");
        if (s.ReopenEvents > 0)
            qs.Add("\"Lần xử lý trước sai ở đâu?\"");
        if (s.MultiOrganization)
            qs.Add("\"Đây là một sự cố ảnh hưởng nhiều khách, hay hai việc khác nhau bị gộp vào một ticket?\"");

        if (qs.Count == 0)
            qs.Add("\"Tóm tắt 1 câu: bạn đã làm gì để case này xong?\"");

        // Keep it minimal — a form nobody fills in is worse than one question that gets answered.
        return qs.Take(3).ToList();
    }

    // ---------------------------------------------------------------- Model breaks
    private static IReadOnlyList<ModelBreak> FindModelBreaks(IssueRecord issue, CaseSignals s)
    {
        var breaks = new List<ModelBreak>();

        if (s.RealStatusTransitions >= 3 || s.EscalationEvents > 0) breaks.Add(ModelBreaks.SnapshotLosesLifecycle);
        if (s.WaitingCustomerEpisodes > 0 || Vocab.IsWaitingCustomer(issue.Status) || s.IsEscalatedUnresolved)
            breaks.Add(ModelBreaks.NoWaitingState);
        if (issue.TechnicalOwner is { IsTeamAccount: true }) breaks.Add(ModelBreaks.OwnerIsTeamNotPerson);
        if (s.TechnicalOwnerChanges > 0 || s.AssigneeChanges > 0) breaks.Add(ModelBreaks.OwnershipChurn);
        if (s.IssueTypeChanges > 0 || s.ComponentChanges > 0 || s.VersionChanges > 0)
            breaks.Add(ModelBreaks.ClassificationMutable);
        if (s.MultiProblemMarkersFound.Count > 0 || s.NumberedItemsInDescription > 1)
            breaks.Add(ModelBreaks.MultiProblemPerCase);
        if (s.KnowledgeOnlyInImages || s.EmbeddedImageRefCount >= 3) breaks.Add(ModelBreaks.EvidenceInImages);
        if (s.CallEvents > 0) breaks.Add(ModelBreaks.EvidenceOutsideJira);
        if (s.CommentCount > 0 && !s.AnyCommentHasVisibilityInfo) breaks.Add(ModelBreaks.EvidenceNoVisibility);
        if (s.ContainsSecret) breaks.Add(ModelBreaks.EvidenceSensitivity);
        if (s.Steps.Count == 0 || Narrative.InvestigationSteps(s.Steps).Count == 0)
            breaks.Add(ModelBreaks.InvestigationEmpty);
        if (s.HasOutcomeOnlyClosure || s.EndsWithUnexplainedOutcome || (s.HasResolutionField && !s.HasRootCauseLanguage))
            breaks.Add(ModelBreaks.ResolutionDetailMissing);
        if (s.HasResolutionField) breaks.Add(ModelBreaks.ResolutionNoActor);
        if (s.ReopenEvents > 0) breaks.Add(ModelBreaks.ReopenInvalidates);
        if (s.MentionHandoffCount > 0 && s.AssigneeChanges == 0) breaks.Add(ModelBreaks.HandoffInText);
        if (s.CloneLinkCount > 0 || s.HierarchyLinkCount > 0) breaks.Add(ModelBreaks.CrossCaseRecurrence);
        if (!issue.VersionInUse.HasValue && issue.Versions.Count == 0) breaks.Add(ModelBreaks.ContextVersionMissing);
        if (issue.IssueType is "Service Request" or "Leakage") breaks.Add(ModelBreaks.CompletenessNotUniform);
        if (issue.Components.Count > 1 || s.SiteChanges > 1) breaks.Add(ModelBreaks.CaseSpansScopes);
        if (s.DescriptionEditsByHuman > 0 || s.DescriptionEditsByBot > 0) breaks.Add(ModelBreaks.DescriptionMutable);
        if (s.NoCommentsAtAll || !s.HasDescription) breaks.Add(ModelBreaks.NoCommentEvidence);

        // ---- breaks only measurable since the second export ----
        if (s.BugFlagUncertain) breaks.Add(ModelBreaks.TriageNeverConcluded);
        if (s.CannotReproduce) breaks.Add(ModelBreaks.CannotReproduceBreaksVerification);
        if (s.RequestTypeContradictsIssueType) breaks.Add(ModelBreaks.IntakeAndEngineeringDisagree);
        if (s.MultiOrganization) breaks.Add(ModelBreaks.CaseSpansOrganizations);
        if (issue.VersionInUse.Availability == FieldAvailability.ExportedButEmpty)
            breaks.Add(ModelBreaks.FieldExistsButNeverFilled);
        if (issue.PortalRelation is PortalStatusRelation.KnownAlias or PortalStatusRelation.Unmapped)
            breaks.Add(ModelBreaks.PortalStatusDiverges);

        return breaks.Distinct().ToList();
    }
}
