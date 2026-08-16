using System.Text;
using JiraDiscovery.Analysis;
using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Report;

/// <summary>Writes docs/discovery/discovery-worst-cases.md — the qualitative deep read of the top-N cases.</summary>
public static class WorstCasesReport
{
    public static string Render(IReadOnlyList<CaseAnalysis> top, DateTimeOffset generatedAt, string datasetName)
    {
        var sb = new StringBuilder();

        sb.AppendLine("# Discovery — Worst Cases (phân tích sâu)");
        sb.AppendLine();
        sb.AppendLine($"> Sinh tự động bởi `JiraDiscovery` lúc {generatedAt:yyyy-MM-dd HH:mm}  ");
        sb.AppendLine($"> Nguồn: `{Txt.Md(datasetName)}` — {top.Count} case điểm cao nhất.");
        sb.AppendLine();
        sb.AppendLine("**\"Worst\" = khả năng phá vỡ Canonical Case Draft 1 cao nhất**, không phải ticket làm ẩu. " +
                      "Nhiều case ở đây được xử lý hoàn toàn bình thường; vấn đề là mô hình của chúng ta không mô tả nổi chúng.");
        sb.AppendLine();
        sb.AppendLine("## Quy ước nhãn");
        sb.AppendLine();
        sb.AppendLine("| Nhãn | Nghĩa |");
        sb.AppendLine("|---|---|");
        sb.AppendLine("| `FACT` | Đọc trực tiếp từ trường có cấu trúc hoặc timestamp. Không diễn giải. |");
        sb.AppendLine("| `INFERENCE` | Suy luận từ khớp từ khoá hoặc thứ tự sự kiện. **Có thể sai.** |");
        sb.AppendLine("| `UNKNOWN` | Dữ liệu không đủ để kết luận. Tool không đoán thay. |");
        sb.AppendLine();
        sb.AppendLine("**Root Cause không bao giờ được tool tự bịa.** Nếu dữ liệu không nêu nguyên nhân, mục Problem ghi `UNKNOWN` " +
                      "và mục Suggested Question nêu đúng câu cần hỏi người xử lý.");
        sb.AppendLine();
        sb.AppendLine("Ba trạng thái của một field được phân biệt nghiêm ngặt:");
        sb.AppendLine();
        sb.AppendLine("| Trạng thái | Nghĩa |");
        sb.AppendLine("|---|---|");
        sb.AppendLine("| `CÓ GIÁ TRỊ` | Field được export và có dữ liệu |");
        sb.AppendLine("| `EXPORT/RỖNG` | Field được export nhưng rỗng — **field tồn tại, không ai điền** |");
        sb.AppendLine("| `KHÔNG EXPORT` | Field vắng mặt — **không kết luận được là có dữ liệu hay không** |");
        sb.AppendLine();
        sb.AppendLine("Mọi giá trị nhạy cảm (token, mật khẩu, email, số điện thoại, URL nội bộ) đã được mask.");
        sb.AppendLine();

        sb.AppendLine("## Mục lục");
        sb.AppendLine();
        sb.AppendLine("| # | Key | Điểm | Type | Status | Tín hiệu cao nhất | Capture |");
        sb.AppendLine("|---:|---|---:|---|---|---|---|");
        for (var i = 0; i < top.Count; i++)
        {
            var a = top[i];
            var h = a.Signals.Contributions.OrderByDescending(c => c.Points).FirstOrDefault();
            sb.AppendLine($"| {i + 1} | {a.Issue.Key} | {a.Signals.Score:0.#} | {Txt.Md(a.Issue.IssueType)} | " +
                          $"{Txt.Md(a.Issue.Status)} | `{Txt.Md(h?.Signal ?? "-")}` | `{a.CaptureVerdict}` |");
        }
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();

        for (var i = 0; i < top.Count; i++) RenderCase(sb, top[i], i + 1);

        return sb.ToString();
    }

    private static void RenderCase(StringBuilder sb, CaseAnalysis a, int rank)
    {
        var i = a.Issue;
        var s = a.Signals;

        sb.AppendLine($"# {i.Key} — {Txt.Md(Redactor.Mask(i.Summary))}");
        sb.AppendLine();
        sb.AppendLine($"`#{rank}` · **điểm {s.Score:0.#}** · type `{Txt.Md(i.IssueType)}` · status `{Txt.Md(i.Status)}` · " +
                      $"resolution `{Txt.Md(i.Resolution ?? "chưa có")}`");
        sb.AppendLine();
        sb.AppendLine("| Triage field | Giá trị | Trạng thái |");
        sb.AppendLine("|---|---|---|");
        sb.AppendLine($"| Organizations | {Txt.Md(i.Organizations.Display ?? "—")} | `{i.Organizations.Tag}` |");
        sb.AppendLine($"| Customer Request Type | {Txt.Md(i.CustomerRequestType.Display ?? "—")} | `{i.CustomerRequestType.Tag}` |");
        sb.AppendLine($"| Đây là lỗi phần mềm? | {Txt.Md(i.IsSoftwareBug.Display ?? "—")} | `{i.IsSoftwareBug.Tag}` |");
        sb.AppendLine($"| Bạn tái lập lại được lỗi? | {Txt.Md(i.CanReproduce.Display ?? "—")} | `{i.CanReproduce.Tag}` |");
        sb.AppendLine($"| Version đang sử dụng | {Txt.Md(i.VersionInUse.Display ?? "—")} | `{i.VersionInUse.Tag}` |");
        sb.AppendLine($"| Kỹ thuật phụ trách | {Txt.Md(i.TechnicalOwner?.DisplayName ?? "—")} | " +
                      $"`{(i.TechnicalOwner is { IsTeamAccount: true } ? "TEAM ACCOUNT" : "cá nhân")}` |");
        sb.AppendLine();

        // ---- 1
        sb.AppendLine("## 1. Why selected");
        sb.AppendLine();
        sb.AppendLine("| Tín hiệu | Bằng chứng | Điểm | Loại |");
        sb.AppendLine("|---|---|---:|---|");
        foreach (var c in s.Contributions.OrderByDescending(c => c.Points))
            sb.AppendLine($"| `{c.Signal}` | {Txt.Md(c.Detail)} | {c.Points:0.#} | {c.Kind} |");
        sb.AppendLine();

        // ---- 2
        sb.AppendLine("## 2. Timeline");
        sb.AppendLine();
        if (a.Timeline.Events.Count == 0) sb.AppendLine("_Không dựng được timeline._");
        else
        {
            sb.AppendLine($"_Đã lọc {a.Timeline.SuppressedNoiseEvents} sự kiện changelog vô nghĩa " +
                          "(bookkeeping automation, thay đổi có from = to, bot ghi đè description)._");
            sb.AppendLine();
            sb.AppendLine("| Thời điểm | Loại | Người | Nội dung |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var e in a.Timeline.Events)
                sb.AppendLine($"| {e.When:MM-dd HH:mm} | `{e.Kind}` | {Txt.Md(e.Actor)} | {Txt.Md(e.Detail)} |");
        }
        sb.AppendLine();

        // ---- 3
        sb.AppendLine("## 3. Problem(s)");
        sb.AppendLine();
        foreach (var c in a.Problems) sb.AppendLine($"- **{c.Tag}** — {Txt.Md(c.Text)}  _(căn cứ: {Txt.Md(c.Basis)})_");
        sb.AppendLine();

        // ---- 4
        sb.AppendLine("## 4. Context");
        sb.AppendLine();
        foreach (var c in a.Context) sb.AppendLine($"- **{c.Tag}** — {Txt.Md(c.Text)}  _(căn cứ: {Txt.Md(c.Basis)})_");
        sb.AppendLine();

        // ---- 5
        sb.AppendLine("## 5. Important Evidence");
        sb.AppendLine();
        sb.AppendLine("| Loại | Ở đâu | Nội dung | Máy đọc được? | Visibility |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var e in a.EvidenceItems)
            sb.AppendLine($"| `{e.Kind}` | {Txt.Md(e.Where)} | {Txt.Md(e.What)} | " +
                          $"{(e.MachineReadable ? "có" : "**KHÔNG**")} | {Txt.Md(e.Visibility)} |");
        sb.AppendLine();

        // ---- 6
        sb.AppendLine("## 6. Investigation reconstructed");
        sb.AppendLine();
        if (a.InvestigationSteps.Count == 0)
        {
            sb.AppendLine("**Investigation knowledge missing.**");
        }
        else
        {
            sb.AppendLine("Thứ tự bước là `FACT` (theo timestamp). Nhãn ý định của từng bước là `INFERENCE`.");
            sb.AppendLine();
            sb.AppendLine("| # | Thời điểm | Người | Bước (INFERRED) | Trích dẫn |");
            sb.AppendLine("|---:|---|---|---|---|");
            foreach (var st in a.InvestigationSteps)
                sb.AppendLine($"| {st.Order} | {st.When:MM-dd HH:mm} | {Txt.Md(st.Actor)} | " +
                              $"`{st.IntentCode}` {Txt.Md(st.IntentLabel)}" +
                              $"{(st.MentionsHandedTo.Count > 0 ? $" → @{string.Join(", @", st.MentionsHandedTo)}" : "")} | " +
                              $"{Txt.Md(st.Quote)} |");
        }
        sb.AppendLine();
        foreach (var c in a.InvestigationNotes) sb.AppendLine($"- **{c.Tag}** — {Txt.Md(c.Text)}");
        sb.AppendLine();

        // ---- 7
        sb.AppendLine("## 7. Resolution reconstructed");
        sb.AppendLine();
        sb.AppendLine($"**Resolution detail: {Txt.Md(a.ResolutionDetailState)}**");
        sb.AppendLine();
        if (a.ResolutionSteps.Count > 0)
        {
            sb.AppendLine("| # | Thời điểm | Người | Hành động (INFERRED) | Trích dẫn |");
            sb.AppendLine("|---:|---|---|---|---|");
            foreach (var st in a.ResolutionSteps)
                sb.AppendLine($"| {st.Order} | {st.When:MM-dd HH:mm} | {Txt.Md(st.Actor)} | " +
                              $"`{st.IntentCode}` {Txt.Md(st.IntentLabel)} | {Txt.Md(st.Quote)} |");
            sb.AppendLine();
        }
        foreach (var c in a.ResolutionNotes) sb.AppendLine($"- **{c.Tag}** — {Txt.Md(c.Text)}");
        sb.AppendLine();

        // ---- 8
        sb.AppendLine("## 8. Missing Knowledge");
        sb.AppendLine();
        foreach (var m in a.MissingKnowledge) sb.AppendLine($"- {Txt.Md(m)}");
        sb.AppendLine();

        // ---- 9
        sb.AppendLine("## 9. Unknown type");
        sb.AppendLine();
        foreach (var u in a.UnknownKinds) sb.AppendLine($"- {Txt.Md(u)}");
        sb.AppendLine();

        // ---- 10
        sb.AppendLine("## 10. Knowledge Capture Opportunity");
        sb.AppendLine();
        sb.AppendLine($"**Kết luận: `{a.CaptureVerdict}`**");
        sb.AppendLine();
        foreach (var n in a.CaptureNotes) sb.AppendLine($"- {Txt.Md(n)}");
        sb.AppendLine();

        // ---- 11
        sb.AppendLine("## 11. Suggested minimal human question");
        sb.AppendLine();
        sb.AppendLine("_Tối đa 3 câu, mỗi câu trả lời 1 dòng là đủ. Mục tiêu là hỏi ít nhất mà thu được nhiều nhất._");
        sb.AppendLine();
        foreach (var q in a.SuggestedQuestions) sb.AppendLine($"1. {Txt.Md(q)}");
        sb.AppendLine();

        // ---- 12
        sb.AppendLine("## 12. Draft 1 Model Breaks");
        sb.AppendLine();
        if (a.ModelBreaksFound.Count == 0) sb.AppendLine("_Không phát hiện mâu thuẫn với Draft 1 ở case này._");
        else
            foreach (var b in a.ModelBreaksFound)
                sb.AppendLine($"- **{b.Code} — {Txt.Md(b.Title)}**: {Txt.Md(b.Explanation)}");
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();
    }
}
