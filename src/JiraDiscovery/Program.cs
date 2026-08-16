using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using JiraDiscovery.Analysis;
using JiraDiscovery.Model;
using JiraDiscovery.Report;
using JiraDiscovery.Util;

namespace JiraDiscovery;

/// <summary>
/// Discovery Tool — reads a Jira REST v2 search response, profiles it, ranks cases by how badly
/// they contradict Canonical Case Draft 1, and writes Markdown + JSON reports.
///
/// Scope guardrails, deliberately enforced:
///   * no network calls of any kind — nothing leaves this machine;
///   * no attachment download, no OCR;
///   * no LLM;
///   * every quoted string is masked before it is written or printed.
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions JsonOut = new()
    {
        WriteIndented = true,
        // Keep Vietnamese readable in the JSON output instead of \uXXXX escapes.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public static int Main(string[] rawArgs)
    {
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            var opts = Options.Parse(rawArgs);
            if (opts is null) { PrintUsage(); return 1; }

            if (!File.Exists(opts.InputPath))
            {
                Console.Error.WriteLine($"Không tìm thấy file: {opts.InputPath}");
                return 2;
            }

            var generatedAt = DateTimeOffset.Now;
            Console.WriteLine($"Đọc {opts.InputPath} …");

            using var stream = File.OpenRead(opts.InputPath);
            using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
                MaxDepth = 128
            });

            var (issues, reportedTotal, startAt, maxResults) = IssueParser.ParseSearchResponse(doc);
            Console.WriteLine($"  parse xong: {issues.Count} issue (startAt={startAt}, maxResults={maxResults}, total={reportedTotal:N0})");

            if (issues.Count == 0)
            {
                Console.Error.WriteLine("Không có issue nào đọc được. Kiểm tra lại cấu trúc file (cần khoá \"issues\").");
                return 3;
            }

            // ---- analyse ----
            Console.WriteLine("Trích tín hiệu và chấm điểm …");
            var analyses = new List<CaseAnalysis>(issues.Count);
            foreach (var issue in issues)
            {
                var signals = SignalExtractor.Extract(issue);
                Scorer.Score(issue, signals);
                analyses.Add(CaseAnalyzer.Analyze(issue, signals));
            }

            var profile = DatasetProfiler.Build(issues, analyses, reportedTotal);

            var top = analyses
                .OrderByDescending(a => a.Signals.Score)
                .ThenBy(a => a.Issue.Key, StringComparer.Ordinal)
                .Take(opts.TopN)
                .ToList();

            // ---- write ----
            Directory.CreateDirectory(opts.DocsDir);
            Directory.CreateDirectory(opts.OutputDir);

            var datasetName = Path.GetFileName(opts.InputPath);

            WriteText(Path.Combine(opts.DocsDir, "discovery-summary.md"),
                SummaryReport.Render(profile, analyses, top, generatedAt, datasetName));

            WriteText(Path.Combine(opts.DocsDir, "discovery-worst-cases.md"),
                WorstCasesReport.Render(top, generatedAt, datasetName));

            WriteText(Path.Combine(opts.DocsDir, "scoring-method.md"),
                ScoringMethodReport.Render(analyses, top, generatedAt));

            WriteJson(Path.Combine(opts.OutputDir, "dataset-profile.json"), profile);
            WriteJson(Path.Combine(opts.OutputDir, "issue-profile.json"),
                analyses.Select(IssueProfileDto.From).ToList());
            WriteJson(Path.Combine(opts.OutputDir, "worst-cases.json"),
                top.Select(WorstCaseDto.From).ToList());

            PrintConsoleSummary(profile, analyses, top);
            return 0;
        }
        catch (JsonException jx)
        {
            Console.Error.WriteLine($"JSON không hợp lệ: {jx.Message}");
            return 4;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Lỗi: {ex.GetType().Name}: {ex.Message}");
            return 5;
        }
    }

    private static void WriteText(string path, string content)
    {
        // UTF-8 with BOM so the Vietnamese renders correctly when opened in Windows tooling.
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Console.WriteLine($"  → {path}");
    }

    private static void WriteJson<T>(string path, T value)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOut), new UTF8Encoding(false));
        Console.WriteLine($"  → {path}");
    }

    /// <summary>
    /// Console summary. Prints counts and issue keys only — never comment bodies — so running the
    /// tool in a shared terminal or CI log cannot leak customer data.
    /// </summary>
    private static void PrintConsoleSummary(DatasetProfile p, IReadOnlyList<CaseAnalysis> all, IReadOnlyList<CaseAnalysis> top)
    {
        Console.WriteLine();
        Console.WriteLine("──────── TÓM TẮT ────────");
        Console.WriteLine($"Issue                     : {p.IssueCount}");
        if (p.OldestCreated is { } o && p.NewestCreated is { } nw)
            Console.WriteLine($"Khoảng thời gian tạo      : {o:yyyy-MM-dd} → {nw:yyyy-MM-dd}  ({Txt.Duration(nw - o)})");
        Console.WriteLine($"Có resolution             : {p.FieldPresence.GetValueOrDefault("có resolution")}");
        Console.WriteLine($"Đang Escalated to L3      : {p.ByStatus.GetValueOrDefault(Vocab.StatusEscalatedL3)}");
        Console.WriteLine($"Không có root-cause text  : {all.Count(a => !a.Signals.HasRootCauseLanguage)}");
        Console.WriteLine($"Không suy ra được điều tra: {all.Count(a => a.Signals.InvestigationStepsInferred.Count == 0)}");
        Console.WriteLine($"Có attachment             : {p.FieldPresence.GetValueOrDefault("có attachment")}");
        Console.WriteLine($"Owner là team account     : {p.TeamOwnedCount} (cá nhân: {p.IndividualOwnedCount})");
        Console.WriteLine($"Có credential trong text  : {p.IssuesWithSecrets}  (đã mask trong báo cáo)");
        Console.WriteLine();
        Console.WriteLine($"Top {top.Count} case:");
        for (var i = 0; i < top.Count; i++)
        {
            var a = top[i];
            var h = a.Signals.Contributions.OrderByDescending(c => c.Points).FirstOrDefault();
            Console.WriteLine($"  {i + 1,2}. {a.Issue.Key,-12} {a.Signals.Score,6:0.#}  {h?.Signal ?? "-"}");
        }
        Console.WriteLine();
        Console.WriteLine("Lưu ý: báo cáo có thể chứa nội dung khách hàng đã được mask. Không chia sẻ ra ngoài công ty.");
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
        JiraDiscovery — công cụ phân tích Discovery cho Jira export

        Cách dùng:
          dotnet run --project src/JiraDiscovery -- <path-to-jira-json> [tuỳ chọn]

        Tuỳ chọn:
          --top <N>        Số case đưa vào báo cáo sâu (mặc định 20)
          --docs <dir>     Thư mục ghi Markdown (mặc định docs/discovery)
          --out <dir>      Thư mục ghi JSON (mặc định output)

        Ví dụ:
          dotnet run --project src/JiraDiscovery -- data/jira-sample-100.json
          dotnet run --project src/JiraDiscovery -- data/jira-sample-100.json --top 30

        Công cụ này KHÔNG gọi mạng, KHÔNG tải attachment, KHÔNG dùng LLM.
        """);
    }

    private sealed record Options(string InputPath, int TopN, string DocsDir, string OutputDir)
    {
        public static Options? Parse(string[] args)
        {
            if (args.Length == 0) return null;
            if (args[0] is "-h" or "--help" or "/?") return null;

            var input = args[0];
            var top = 20;
            var docs = Path.Combine("docs", "discovery");
            var output = "output";

            for (var i = 1; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "--top" when int.TryParse(args[i + 1], out var n) && n > 0:
                        top = n; i++; break;
                    case "--docs":
                        docs = args[i + 1]; i++; break;
                    case "--out":
                        output = args[i + 1]; i++; break;
                }
            }

            return new Options(input, top, docs, output);
        }
    }
}

// ======================================================================
//  JSON output shapes — flat and stable so they can be diffed between runs.
// ======================================================================

/// <summary>Field value plus why it might be missing — mirrors <see cref="FieldState"/> in JSON.</summary>
public sealed record FieldStateDto(string Availability, string? Value)
{
    public static FieldStateDto From(FieldState f) => new(f.Availability.ToString(), f.Display);
}

public sealed record IssueProfileDto(
    string Key, string Summary, string IssueType, string Status, string? Resolution,
    string? Priority, IReadOnlyList<string> Components, string? TechnicalOwner,
    bool TechnicalOwnerIsTeam,
    FieldStateDto Organizations, FieldStateDto CustomerRequestType,
    FieldStateDto IsSoftwareBug, FieldStateDto CanReproduce, FieldStateDto VersionInUse,
    string? PortalStatus, bool PortalStatusDisagrees,
    bool BugFlagUncertain, bool CannotReproduce, bool MultiOrganization,
    bool RequestTypeContradictsIssueType,
    DateTimeOffset? Created, DateTimeOffset? ResolutionDate,
    double Score, int CommentCount, int HumanCommentCount, int AttachmentCount,
    int EmbeddedImageCount, int HistoryCount, int BotHistoryCount, int ParticipantCount,
    int RealStatusTransitions, int SelfStatusTransitions, int EscalationEvents,
    int DeEscalationEvents, int ReopenEvents, int AssigneeChanges, int TechnicalOwnerChanges,
    int ComponentChanges, int IssueTypeChanges, int LinkCount, int CloneLinkCount,
    int MentionHandoffCount, int WaitingCustomerEpisodes, double WaitingCustomerHours,
    bool HasDescription, bool HasRootCauseLanguage, bool HasOutcomeOnlyClosure,
    bool KnowledgeOnlyInImages, bool ContainsSecret,
    bool NoConclusionEverStated, bool EndsWithUnexplainedOutcome,
    IReadOnlyList<string> CommentIntentSequence,
    IReadOnlyList<string> InvestigationStepsInferred, IReadOnlyList<string> ResolutionTypesInferred,
    IReadOnlyList<string> UnknownKinds, string CaptureVerdict,
    IReadOnlyList<string> SuggestedQuestions, IReadOnlyList<string> ModelBreakCodes)
{
    public static IssueProfileDto From(CaseAnalysis a)
    {
        var i = a.Issue; var s = a.Signals;
        return new IssueProfileDto(
            i.Key, Redactor.Mask(i.Summary), i.IssueType, i.Status, i.Resolution, i.Priority,
            i.Components, i.TechnicalOwner?.DisplayName, i.TechnicalOwner is { IsTeamAccount: true },
            FieldStateDto.From(i.Organizations), FieldStateDto.From(i.CustomerRequestType),
            FieldStateDto.From(i.IsSoftwareBug), FieldStateDto.From(i.CanReproduce),
            FieldStateDto.From(i.VersionInUse),
            i.PortalStatus, s.PortalStatusDisagrees,
            s.BugFlagUncertain, s.CannotReproduce, s.MultiOrganization, s.RequestTypeContradictsIssueType,
            i.Created, i.ResolutionDate, s.Score, s.CommentCount, s.HumanCommentCount,
            s.AttachmentCount, s.EmbeddedImageRefCount, s.HistoryCount, s.BotHistoryCount,
            s.ParticipantCount, s.RealStatusTransitions, s.SelfStatusTransitions, s.EscalationEvents,
            s.DeEscalationEvents, s.ReopenEvents, s.AssigneeChanges, s.TechnicalOwnerChanges,
            s.ComponentChanges, s.IssueTypeChanges, s.LinkCount, s.CloneLinkCount,
            s.MentionHandoffCount, s.WaitingCustomerEpisodes, Math.Round(s.WaitingCustomerTotal.TotalHours, 2),
            s.HasDescription, s.HasRootCauseLanguage, s.HasOutcomeOnlyClosure,
            s.KnowledgeOnlyInImages, s.ContainsSecret,
            s.NoConclusionEverStated, s.EndsWithUnexplainedOutcome,
            s.Steps.Select(x => x.IntentCode).ToList(),
            s.InvestigationStepsInferred, s.ResolutionTypesInferred,
            a.UnknownKinds, a.CaptureVerdict, a.SuggestedQuestions,
            a.ModelBreaksFound.Select(m => m.Code).ToList());
    }
}

public sealed record WorstCaseDto(
    string Key, string Summary, double Score, string Status, string IssueType,
    string? Organizations, string? CustomerRequestType, string? IsSoftwareBug, string? CanReproduce,
    IReadOnlyList<ScoreContribution> Contributions,
    IReadOnlyList<object> InvestigationSteps,
    IReadOnlyList<object> ResolutionSteps,
    string ResolutionDetailState,
    IReadOnlyList<string> MissingKnowledge,
    IReadOnlyList<string> UnknownKinds,
    string CaptureVerdict,
    IReadOnlyList<string> SuggestedQuestions,
    IReadOnlyList<object> ModelBreaks,
    int TimelineEventCount,
    int SuppressedNoiseEvents)
{
    public static WorstCaseDto From(CaseAnalysis a) => new(
        a.Issue.Key, Redactor.Mask(a.Issue.Summary), a.Signals.Score, a.Issue.Status, a.Issue.IssueType,
        a.Issue.Organizations.Display, a.Issue.CustomerRequestType.Display,
        a.Issue.IsSoftwareBug.Display, a.Issue.CanReproduce.Display,
        a.Signals.Contributions.OrderByDescending(c => c.Points).ToList(),
        a.InvestigationSteps.Select(s => (object)new { s.Order, s.When, s.Actor, s.IntentCode, s.Quote }).ToList(),
        a.ResolutionSteps.Select(s => (object)new { s.Order, s.When, s.Actor, s.IntentCode, s.Quote }).ToList(),
        a.ResolutionDetailState,
        a.MissingKnowledge, a.UnknownKinds, a.CaptureVerdict, a.SuggestedQuestions,
        a.ModelBreaksFound.Select(m => (object)new { m.Code, m.Title }).ToList(),
        a.Timeline.Events.Count, a.Timeline.SuppressedNoiseEvents);
}
