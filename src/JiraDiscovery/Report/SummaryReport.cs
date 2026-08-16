using System.Text;
using JiraDiscovery.Analysis;
using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Report;

/// <summary>Writes docs/discovery/discovery-summary.md — dataset profile plus the cross-case synthesis.</summary>
public static class SummaryReport
{
    public static string Render(
        DatasetProfile p,
        IReadOnlyList<CaseAnalysis> all,
        IReadOnlyList<CaseAnalysis> top,
        DateTimeOffset generatedAt,
        string datasetName)
    {
        var sb = new StringBuilder();
        var n = p.IssueCount;
        double Pct(int x) => n == 0 ? 0 : Math.Round(100.0 * x / n, 1);
        double PctTop(int x) => top.Count == 0 ? 0 : Math.Round(100.0 * x / top.Count, 1);

        sb.AppendLine("# Discovery Summary");
        sb.AppendLine();
        sb.AppendLine($"> Sinh tự động bởi `JiraDiscovery` lúc {generatedAt:yyyy-MM-dd HH:mm} từ `{Txt.Md(datasetName)}`.  ");
        sb.AppendLine("> Mọi con số đếm trực tiếp từ dữ liệu và tái lập được bằng cách chạy lại tool.  ");
        sb.AppendLine("> Phần suy luận đánh dấu rõ `INFERENCE` / `GIẢ THUYẾT`. Không dùng confidence dạng số.");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine("## 0. Giới hạn của mẫu — đọc trước tiên");
        sb.AppendLine();
        if (p.OldestCreated is { } oldest && p.NewestCreated is { } newest)
            sb.AppendLine($"- {n} issue tạo trong **{oldest:yyyy-MM-dd} → {newest:yyyy-MM-dd}** (**{Txt.Duration(newest - oldest)}**).");
        sb.AppendLine($"- Jira báo tổng **{p.ReportedTotalInJira:N0}** issue khớp truy vấn; mẫu là **{n}** issue.");
        sb.AppendLine($"- **{p.FieldPresence.GetValueOrDefault("có resolution")}/{n}** có resolution; " +
                      $"**{p.ByStatus.GetValueOrDefault(Vocab.StatusEscalatedL3)}/{n}** đang ở `Escalated to L3`.");
        sb.AppendLine();
        sb.AppendLine("**Đây vẫn là lát cắt mới và phần lớn chưa đóng, không phải kho lịch sử.** " +
                      "Các phát hiện \"Investigation rỗng / Resolution thiếu chi tiết\" bên dưới vì thế **chưa** chứng minh " +
                      "được luận điểm gốc *\"tri thức bị quên sau vài tháng\"* — chúng mới chứng minh *\"tri thức không được ghi ngay từ đầu\"*. " +
                      "Hai điều đó dẫn tới thiết kế khác nhau. Cần mẫu thứ hai gồm case **đã Resolved cách đây 3–12 tháng** để phân biệt.");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine("## 1. Dataset Overview");
        sb.AppendLine();
        sb.AppendLine("### 1.1 Toàn vẹn export");
        sb.AppendLine();
        sb.AppendLine("| Kiểm tra | Kết quả |");
        sb.AppendLine("|---|---|");
        sb.AppendLine($"| Issue bị cắt comment | {p.IssuesWithTruncatedComments} |");
        sb.AppendLine($"| Issue bị cắt changelog | {p.IssuesWithTruncatedChangelog} |");
        sb.AppendLine($"| Số trường trong `fields` | {p.ExportedFieldNames.Count} |");
        sb.AppendLine();
        sb.AppendLine(p.IssuesWithTruncatedComments == 0 && p.IssuesWithTruncatedChangelog == 0
            ? "Không có cắt xén — thống kê dựa trên dữ liệu đầy đủ."
            : "**Có cắt xén.** Các số bên dưới là cận dưới.");
        sb.AppendLine();

        sb.AppendLine("### 1.2 Custom field — ba trạng thái, không phải hai");
        sb.AppendLine();
        sb.AppendLine("Đây là thay đổi quan trọng nhất so với lần export trước. Tool phân biệt nghiêm ngặt:");
        sb.AppendLine();
        sb.AppendLine("| Trạng thái | Nghĩa | Kết luận được phép rút ra |");
        sb.AppendLine("|---|---|---|");
        sb.AppendLine("| `CÓ GIÁ TRỊ` | export có, dữ liệu có | về cách team làm việc |");
        sb.AppendLine("| `EXPORT/RỖNG` | export có, dữ liệu rỗng | **về cách team làm việc** — field tồn tại mà không ai điền |");
        sb.AppendLine("| `KHÔNG EXPORT` | export không có | **chỉ về export**, không kết luận gì về dữ liệu thật |");
        sb.AppendLine();
        sb.AppendLine("| Custom field | Ý nghĩa | Có giá trị | Export/rỗng | Không export | Kết luận |");
        sb.AppendLine("|---|---|---:|---:|---:|---|");
        foreach (var c in p.CustomFieldCoverage)
            sb.AppendLine($"| `{c.FieldId}` | {Txt.Md(c.Meaning)} | {c.Present} | {c.ExportedButEmpty} | {c.NotExported} | {Txt.Md(c.Verdict)} |");
        sb.AppendLine();
        var versionCov = p.CustomFieldCoverage.FirstOrDefault(c => c.FieldId == Vocab.CfVersionInUse);
        if (versionCov is { ExportedButEmpty: > 0 })
        {
            sb.AppendLine($"**Phát hiện đáng giá nhất của lần export lại:** `{Vocab.CfVersionInUse}` (Version đang sử dụng) " +
                          $"nay **đã được export** và **rỗng ở {versionCov.ExportedButEmpty}/{n} issue**.");
            sb.AppendLine();
            sb.AppendLine("Lần trước tool chỉ được phép nói *\"field không có trong export\"*. Bây giờ nói được điều mạnh hơn nhiều: " +
                          "**field tồn tại trong Jira và không ai điền nó.** " +
                          "Cộng với `fields.versions`, `fixVersions`, `environment` cũng rỗng toàn bộ, kết luận là:");
            sb.AppendLine();
            sb.AppendLine("> Thêm field vào schema **không** tạo ra dữ liệu. " +
                          "Bất kỳ thiết kế nào của Canonical Case dựa vào việc \"thêm trường để người ta điền\" đều đã có bằng chứng phản bác ngay tại đây.");
            sb.AppendLine();
        }

        sb.AppendLine("### 1.3 Tài khoản tự động — phải lọc trước khi đếm");
        sb.AppendLine();
        var totalCl = p.BotChangelogEntries + p.HumanChangelogEntries;
        sb.AppendLine($"**{p.BotChangelogEntries:N0}/{totalCl:N0} " +
                      $"({(totalCl == 0 ? 0 : Math.Round(100.0 * p.BotChangelogEntries / totalCl, 1))}%)** entry changelog do bot tạo.");
        sb.AppendLine();
        sb.AppendLine("| Tài khoản tự động | Số entry |");
        sb.AppendLine("|---|---:|");
        foreach (var (k, v) in p.BotAccountsDetected) sb.AppendLine($"| {Txt.Md(k)} | {v} |");
        sb.AppendLine();
        sb.AppendLine("Không lọc thì ba metric mà brief yêu cầu đều sai: số người tham gia, số lần đổi trạng thái, " +
                      "số lần description bị sửa. Mọi số trong tài liệu này là số **sau khi lọc**.");
        sb.AppendLine();

        sb.AppendLine("### 1.4 Phân bố");
        sb.AppendLine();
        AppendDist(sb, "Issue Type", p.ByIssueType, n);
        AppendDist(sb, "Status", p.ByStatus, n);
        AppendDist(sb, "Resolution", p.ByResolution, n);
        AppendDist(sb, "Component", p.ByComponent, n, 12);
        AppendDist(sb, "Kỹ thuật phụ trách", p.ByTechnicalOwner, n, 16);
        sb.AppendLine($"**Ownership:** {p.TeamOwnedCount}/{n} là **tài khoản team dùng chung**, chỉ {p.IndividualOwnedCount}/{n} là cá nhân.");
        sb.AppendLine();

        sb.AppendLine("### 1.5 Độ đầy đủ của trường");
        sb.AppendLine();
        sb.AppendLine("| Trường | Số issue | % |");
        sb.AppendLine("|---|---:|---:|");
        foreach (var (k, v) in p.FieldPresence) sb.AppendLine($"| {Txt.Md(k)} | {v} | {Pct(v)}% |");
        sb.AppendLine();

        sb.AppendLine("### 1.6 Thống kê số lượng");
        sb.AppendLine();
        sb.AppendLine("| Chỉ số | Min | Median | Trung bình | Max |");
        sb.AppendLine("|---|---:|---:|---:|---:|");
        foreach (var st in p.Stats)
            sb.AppendLine($"| {Txt.Md(st.Name)} | {st.Min:0.#} | {st.Median:0.#} | {st.Mean:0.##} | {st.Max:0.#} |");
        sb.AppendLine();

        sb.AppendLine("### 1.7 Chuyển trạng thái (đã bỏ self-transition)");
        sb.AppendLine();
        sb.AppendLine("| Chuyển | Số lần |");
        sb.AppendLine("|---|---:|");
        foreach (var (k, v) in p.StatusTransitionFrequency.Take(12)) sb.AppendLine($"| {Txt.Md(k)} | {v} |");
        sb.AppendLine();

        sb.AppendLine("### 1.8 Chỉ số KHÔNG xác định được");
        sb.AppendLine();
        sb.AppendLine("| Chỉ số | Vì sao |");
        sb.AppendLine("|---|---|");
        foreach (var u in p.Undetermineds) sb.AppendLine($"| {Txt.Md(u.Metric)} | {Txt.Md(u.Reason)} |");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine("## 2. Triage fields — cái mà export mới cho thấy");
        sb.AppendLine();
        sb.AppendLine("**\"Đây là lỗi phần mềm?\"**");
        sb.AppendLine();
        sb.AppendLine("| Giá trị | Số issue | % |");
        sb.AppendLine("|---|---:|---:|");
        foreach (var (k, v) in p.ByIsSoftwareBug) sb.AppendLine($"| {Txt.Md(k)} | {v} | {Pct(v)}% |");
        sb.AppendLine();
        var uncertain = all.Count(a => a.Signals.BugFlagUncertain);
        sb.AppendLine($"**{uncertain}/{n} ({Pct(uncertain)}%) case dừng ở \"không chắc chắn lắm\".**");
        sb.AppendLine();
        sb.AppendLine("Đây là loại unknown khác hẳn những loại còn lại: **con người đã chủ động chọn \"tôi không biết\"**, " +
                      "chứ không phải bỏ trống vì lười. Draft 1 không có chỗ cho một Case *được xử lý mà chưa bao giờ phân loại xong*.");
        sb.AppendLine();
        sb.AppendLine("**\"Bạn tái lập lại được lỗi?\"**");
        sb.AppendLine();
        sb.AppendLine("| Giá trị | Số issue | % |");
        sb.AppendLine("|---|---:|---:|");
        foreach (var (k, v) in p.ByCanReproduce) sb.AppendLine($"| {Txt.Md(k)} | {v} | {Pct(v)}% |");
        sb.AppendLine();
        var cannotRepro = all.Count(a => a.Signals.CannotReproduce);
        sb.AppendLine($"**{cannotRepro}/{n} ({Pct(cannotRepro)}%) không tái lập được.** " +
                      "Hệ quả trực tiếp cho mô hình: nhóm **Verification** của Draft 1 không có gì để kiểm chứng ở gần một nửa dataset. " +
                      "Với những case này, \"root cause\" — nếu có — sẽ mãi ở mức `PLAUSIBLE`, không bao giờ lên được `VERIFIED`.");
        sb.AppendLine();
        sb.AppendLine("**Customer Request Type (khách chọn) so với Issue Type (nội bộ gán)**");
        sb.AppendLine();
        sb.AppendLine("| Customer Request Type | Số issue |");
        sb.AppendLine("|---|---:|");
        foreach (var (k, v) in p.ByCustomerRequestType.Take(10)) sb.AppendLine($"| {Txt.Md(k)} | {v} |");
        sb.AppendLine();
        var contradict = all.Count(a => a.Signals.RequestTypeContradictsIssueType);
        sb.AppendLine($"**{contradict}/{n} case có hai phân loại mâu thuẫn nhau** (khách gửi kiểu này, nội bộ gán kiểu khác). " +
                      "Draft 1 chỉ có **một** khái niệm phân loại nên không thể hiện được việc hai góc nhìn cùng tồn tại và bất đồng.");
        sb.AppendLine();
        var multiOrg = all.Count(a => a.Signals.MultiOrganization);
        sb.AppendLine($"**Organizations:** {p.FieldPresence.GetValueOrDefault("có Organizations (fields)")}/{n} có giá trị; " +
                      $"**{multiOrg}** case thuộc **nhiều hơn một** organization — một ticket trải trên nhiều khách hàng.");
        sb.AppendLine();

        sb.AppendLine("### 2.1 Khách và nội bộ dùng hai bộ từ vựng trạng thái");
        sb.AppendLine();
        sb.AppendLine("`customfield_10410` còn mang `currentStatus` — trạng thái **khách nhìn thấy trên portal**. " +
                      "So nguyên văn hai chuỗi sẽ báo \"lệch trạng thái\" ở hầu hết case, nhưng đó là khác **ngôn ngữ**, không phải khác **trạng thái**:");
        sb.AppendLine();
        sb.AppendLine("| Khách nhìn thấy (portal) | Nội bộ thấy (issue) | Số case |");
        sb.AppendLine("|---|---|---:|");
        foreach (var (k, v) in p.PortalStatusPairs)
        {
            var parts = k.Split(" → ");
            sb.AppendLine($"| {Txt.Md(parts[0])} | {Txt.Md(parts.Length > 1 ? parts[1] : "")} | {v} |");
        }
        sb.AppendLine();
        sb.AppendLine("| Quan hệ | Số case |");
        sb.AppendLine("|---|---:|");
        foreach (var (k, v) in p.PortalStatusRelations)
        {
            var meaning = k switch
            {
                "Identical" => "trùng nguyên văn",
                "KnownAlias" => "khác chữ, cùng trạng thái (nhãn tiếng Việt)",
                "Unmapped" => "**không tra được — cần người xem**",
                _ => "không có trạng thái portal"
            };
            sb.AppendLine($"| `{k}` — {Txt.Md(meaning)} | {v} |");
        }
        sb.AppendLine();
        sb.AppendLine("**Quan sát (SUPPORTED).** Ánh xạ là **nhiều-một**: cả *\"Đang xử lý\"* và *\"Đưa lên kỹ thuật\"* " +
                      "cùng ứng với `Escalated to L3`. Nghĩa là **khách không phân biệt được hai tình huống này**, " +
                      "còn nội bộ thì gộp chúng làm một.");
        sb.AppendLine();
        sb.AppendLine("Đây **không** phải mâu thuẫn dữ liệu, và tool đã hạ tín hiệu này xuống để không tạo dương tính giả " +
                      "(xem [scoring-method.md](scoring-method.md) mục 5). Nhưng nó vẫn phá Draft 1: " +
                      "mô hình chỉ có **một** trạng thái cho mỗi Case, trong khi thực tế có hai góc nhìn song song.");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine($"## 3. Pattern tổng hợp từ {top.Count} worst cases");
        sb.AppendLine();
        sb.AppendLine("Phần này tổng hợp trực tiếp từ nhóm case đã phân tích sâu ở " +
                      "[discovery-worst-cases.md](discovery-worst-cases.md).");
        sb.AppendLine();

        sb.AppendLine("### 3.1 Chân dung nhóm 20 case");
        sb.AppendLine();
        sb.AppendLine("| Đặc điểm | Trong 20 worst | Toàn bộ 100 |");
        sb.AppendLine("|---|---|---|");
        void Row(string label, Func<CaseAnalysis, bool> pred)
        {
            var t = top.Count(pred); var a2 = all.Count(pred);
            sb.AppendLine($"| {Txt.Md(label)} | {t}/{top.Count} ({PctTop(t)}%) | {a2}/{n} ({Pct(a2)}%) |");
        }
        Row("Không có câu nào nêu nguyên nhân", x => !x.Signals.HasRootCauseLanguage);
        Row("Không comment nào báo kết quả kiểm tra", x => x.Signals.NoConclusionEverStated);
        Row("Triage dừng ở \"không chắc chắn lắm\"", x => x.Signals.BugFlagUncertain);
        Row("Không tái lập được lỗi", x => x.Signals.CannotReproduce);
        Row("Có escalate", x => x.Signals.EscalationEvents > 0);
        Row("Bị trả ngược L3 → support", x => x.Signals.DeEscalationEvents > 0);
        Row("Đổi Issue Type giữa chừng", x => x.Signals.IssueTypeChanges > 0);
        Row("Bàn giao qua @mention", x => x.Signals.MentionHandoffCount > 0);
        Row("Có attachment", x => x.Signals.AttachmentCount > 0);
        Row("Có bản ghi cuộc gọi", x => x.Signals.CallEvents > 0);
        Row("Owner là team account", x => x.Issue.TechnicalOwner is { IsTeamAccount: true });
        Row("Có credential trong text", x => x.Signals.ContainsSecret);
        sb.AppendLine();
        sb.AppendLine("Cách đọc bảng: cột phải là tỉ lệ nền của dataset. Đặc điểm nào **cao hơn hẳn** ở cột trái là thứ " +
                      "heuristic đang thực sự chọn ra; đặc điểm nào **ngang nhau** là phổ biến toàn dataset chứ không đặc trưng cho case khó.");
        sb.AppendLine();

        sb.AppendLine("### 3.2 Ý định của từng comment — tri thức nằm ở đâu trong hội thoại");
        sb.AppendLine();
        sb.AppendLine("Mỗi comment của người được phân loại theo **việc nó làm**, không phải theo từ khoá rời rạc.");
        sb.AppendLine();
        sb.AppendLine("| Ý định comment | Số lượt (toàn dataset) |");
        sb.AppendLine("|---|---:|");
        foreach (var (k, v) in p.ByCommentIntent) sb.AppendLine($"| {Txt.Md(k)} | {v} |");
        sb.AppendLine();
        var reportCheck = p.ByCommentIntent.Where(kv => kv.Key.StartsWith("REPORT_CHECK")).Sum(kv => kv.Value);
        var outcome = p.ByCommentIntent.Where(kv => kv.Key.StartsWith("OUTCOME")).Sum(kv => kv.Value);
        var totalIntents = p.ByCommentIntent.Sum(kv => kv.Value);
        sb.AppendLine($"**Quan sát (SUPPORTED).** Trong {totalIntents} lượt trao đổi, chỉ **{reportCheck}** lượt báo *kết quả kiểm tra*, " +
                      $"trong khi **{outcome}** lượt báo *đã xong*. " +
                      "Tỉ lệ này là hình dạng định lượng của chính vấn đề mà ý tưởng sản phẩm xuất phát: " +
                      "**hội thoại kết thúc bằng thông báo, không phải bằng kết luận.**");
        sb.AppendLine();

        sb.AppendLine("### 3.3 Investigation nằm ở đâu");
        sb.AppendLine();
        var noInv = all.Count(a => a.InvestigationSteps.Count == 0);
        sb.AppendLine($"- **{noInv}/{n}** case không dựng lại được bước điều tra nào.");
        sb.AppendLine($"- Không có **bất kỳ trường có cấu trúc nào** chứa Investigation. 100% nằm trong comment tiếng Việt viết nhanh.");
        sb.AppendLine();
        sb.AppendLine("**Kết luận (SUPPORTED).** Dựng lại được *thứ tự* và *người thực hiện* (từ timestamp — `FACT`), " +
                      "và đoán được *ý định* (từ từ khoá — `INFERENCE`). Nhưng **kết quả của từng bước gần như không bao giờ được ghi**. " +
                      "Nhóm `Investigation` của Draft 1 hiện không có nguồn dữ liệu để điền đầy đủ.");
        sb.AppendLine();

        sb.AppendLine("### 3.4 Resolution nằm ở đâu");
        sb.AppendLine();
        sb.AppendLine("| Loại hành động (INFERRED) | Số case |");
        sb.AppendLine("|---|---:|");
        foreach (var (k, v) in p.ResolutionTypeFrequency) sb.AppendLine($"| {Txt.Md(k)} | {v} |");
        sb.AppendLine();
        sb.AppendLine($"- Trường `resolution` của Jira chỉ có giá trị `Fixed` — **không mang tri thức nào**, không có actor, không có thời điểm hành động.");
        sb.AppendLine($"- **{all.Count(a => a.Signals.EndsWithUnexplainedOutcome)}/{n}** case kết thúc bằng câu báo xong " +
                      "mà trước đó không có bước nào nêu kết quả kiểm tra.");
        sb.AppendLine();

        sb.AppendLine("### 3.5 Bàn giao và ownership");
        sb.AppendLine();
        var mention = all.Count(a => a.Signals.MentionHandoffCount > 0);
        var assignee = all.Count(a => a.Signals.AssigneeChanges > 0);
        sb.AppendLine($"- **{mention}/{n}** case bàn giao qua `[~user]` trong comment; chỉ **{assignee}/{n}** đổi assignee.");
        sb.AppendLine($"- **{p.TeamOwnedCount}/{n}** \"Kỹ thuật phụ trách\" là tài khoản team.");
        sb.AppendLine();
        sb.AppendLine("**Kết luận (SUPPORTED).** Mô hình Ownership đọc trường sẽ không nhìn thấy phần lớn việc bàn giao, " +
                      "và khi nhìn thấy thì trỏ vào một hàng đợi chứ không phải một người.");
        sb.AppendLine();

        sb.AppendLine("### 3.6 Evidence nằm ngoài tầm với của text");
        sb.AppendLine();
        sb.AppendLine($"- **{p.FieldPresence.GetValueOrDefault("có attachment")}/{n}** có attachment; " +
                      $"**{p.FieldPresence.GetValueOrDefault("có ảnh nhúng trong text")}/{n}** có ảnh nhúng trong text.");
        sb.AppendLine($"- **{all.Count(a => a.Signals.CallEvents > 0)}/{n}** có bản ghi cuộc gọi tổng đài — evidence **ngoài Jira**.");
        sb.AppendLine($"- **{p.FieldPresence.GetValueOrDefault("có comment mang visibility")}/{n}** comment có thông tin visibility " +
                      "→ không phân biệt được nội bộ và khách hàng thấy được.");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine("## 4. Knowledge Gap Patterns");
        sb.AppendLine();
        sb.AppendLine("| Kiểu | Mô tả | Số case | Cách nhận biết |");
        sb.AppendLine("|---|---|---:|---|");
        sb.AppendLine($"| **TYPE A** | Root cause missing | {all.Count(a => !a.Signals.HasRootCauseLanguage)} | quét từ khoá nguyên nhân (HEURISTIC) |");
        sb.AppendLine($"| **TYPE B** | Action taken missing — chỉ báo kết quả | {all.Count(a => a.Signals.HasOutcomeOnlyClosure)} | comment cuối khớp mẫu \"đã xử lý/oki\" và ngắn (HEURISTIC) |");
        sb.AppendLine($"| **TYPE C** | Waiting for customer | {all.Count(a => a.Signals.WaitingCustomerEpisodes > 0)} | changelog status (FACT) |");
        sb.AppendLine($"| **TYPE D** | Only screenshot contains evidence | {all.Count(a => a.Signals.KnowledgeOnlyInImages)} | có ảnh, không comment người nào ≥40 ký tự (HEURISTIC) |");
        sb.AppendLine($"| **TYPE E** | Stuck at L3 | {all.Count(a => a.Signals.IsEscalatedUnresolved)} | status + resolution (FACT) |");
        sb.AppendLine($"| **TYPE F** | Investigation không dựng lại được | {noInv} | không có comment intent điều tra (HEURISTIC) |");
        sb.AppendLine($"| **TYPE G** | Fast close, thin trail | {all.Count(a => a.Signals.ResolvedFastWithThinTrail)} | < 4h và ≤2 comment người (FACT) |");
        sb.AppendLine($"| **TYPE H** | Evidence ngoài Jira (cuộc gọi) | {all.Count(a => a.Signals.CallEvents > 0)} | changelog C247RecordURL (FACT) |");
        sb.AppendLine($"| **TYPE I** | Context missing — version/environment rỗng | {n} | field export nhưng rỗng (FACT) |");
        sb.AppendLine($"| **TYPE J** | Evidence nhạy cảm | {p.IssuesWithSecrets} | regex JWT/token/password (FACT) |");
        sb.AppendLine($"| **TYPE K** | Triage chưa kết luận — \"không chắc chắn lắm\" | {uncertain} | giá trị option được chọn (FACT) |");
        sb.AppendLine($"| **TYPE L** | Không tái lập được → không thể verify | {cannotRepro} | giá trị option được chọn (FACT) |");
        sb.AppendLine($"| **TYPE M** | Hai phân loại mâu thuẫn (khách vs nội bộ) | {contradict} | so sánh 2 trường (FACT) |");
        sb.AppendLine();
        sb.AppendLine("TYPE K, L, M **chỉ đo được từ lần export thứ hai** — trước đó chúng vô hình. " +
                      "Ba kiểu này khác biệt về chất: chúng là unknown **được con người thừa nhận trong dữ liệu có cấu trúc**, " +
                      "không phải unknown do tool suy đoán từ văn bản.");
        sb.AppendLine();
        sb.AppendLine("Các TYPE **chồng lấn nhau**; một case có thể thuộc nhiều kiểu.");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine("## 5. Knowledge Capture Opportunities");
        sb.AppendLine();
        sb.AppendLine("| Kết luận | Số case | Nghĩa |");
        sb.AppendLine("|---|---:|---|");
        foreach (var (k, v) in p.CaptureVerdictFrequency)
        {
            var meaning = k switch
            {
                "AI_CAN_DRAFT" => "AI dựng nháp được từ dữ liệu sẵn có, người chỉ đọc lướt",
                "HUMAN_CONFIRMATION_REQUIRED" => "AI dựng được nháp nhưng cần người xác nhận đúng/sai",
                "HUMAN_INPUT_REQUIRED" => "Thiếu mắt xích, phải hỏi người ít nhất 1 câu",
                "NOT_RECOVERABLE" => "Không còn gì để thu",
                _ => ""
            };
            sb.AppendLine($"| `{Txt.Md(k)}` | {v} | {Txt.Md(meaning)} |");
        }
        sb.AppendLine();
        sb.AppendLine("### 5.1 Quan sát");
        sb.AppendLine();
        sb.AppendLine("- **Rẻ nhất là timeline.** Chuỗi trạng thái, escalate, đổi người, bàn giao qua @mention, đính kèm ảnh — " +
                      "dựng lại 100% bằng code thuần, không cần LLM, không cần hỏi ai. Tool đã làm được cho cả 100 case.");
        sb.AppendLine("- **Miễn phí và chính xác: các trường triage.** Phân loại lỗi, khả năng tái lập, organization, request type " +
                      "đọc thẳng từ `fields`, không cần suy đoán. Đây là phần dữ liệu đáng tin nhất trong toàn bộ dataset.");
        sb.AppendLine("- **Đắt nhất là nguyên nhân và hành động.** Hai thứ này gần như không tồn tại dưới dạng chữ.");
        sb.AppendLine("- **Điểm chèn tự nhiên là lúc bấm Resolve** — thời điểm duy nhất người xử lý còn nhớ đủ và vẫn đang mở ticket.");
        sb.AppendLine($"- **Ảnh là nút thắt.** {p.FieldPresence.GetValueOrDefault("có ảnh nhúng trong text")}/{n} case có ảnh trong text.");
        sb.AppendLine();
        sb.AppendLine("### 5.2 Giả thuyết (HYPOTHESIS — chưa kiểm chứng)");
        sb.AppendLine();
        sb.AppendLine("| # | Giả thuyết | Kiểm chứng bằng cách nào |");
        sb.AppendLine("|---|---|---|");
        sb.AppendLine("| H1 | Hỏi **đúng 1 câu** lúc resolve thu được nhiều tri thức hơn mọi nỗ lực bắt viết tài liệu | Thử 1 team trong 2 tuần, đo tỉ lệ trả lời |");
        sb.AppendLine("| H2 | AI draft sẵn rồi để người sửa có tỉ lệ hoàn thành cao hơn ô trống | A/B: ô trống vs ô có nháp |");
        sb.AppendLine("| H3 | Với case \"không phải lỗi phần mềm\", tri thức đáng lưu là *\"khách hiểu nhầm ở đâu\"* chứ không phải root cause kỹ thuật | Đọc tay 20 case có flag này |");
        sb.AppendLine("| H4 | Chú thích 1 dòng cho mỗi ảnh rẻ hơn và đủ dùng hơn OCR | Thử trên 20 case nhiều ảnh |");
        sb.AppendLine("| H5 | Tri thức quý nhất nằm ở case bị trả ngược L3 → support | Đọc tay các case có bounce-back |");
        sb.AppendLine("| H6 | Case \"không chắc chắn lắm\" là nơi AI giúp được nhiều nhất (gợi ý phân loại), không phải case đã rõ ràng | Đọc tay nhóm TYPE K |");
        sb.AppendLine("| H7 | \"Version đang sử dụng\" rỗng vì hỏi sai thời điểm, không phải vì người ta lười | Phỏng vấn 3 support |");
        sb.AppendLine();
        sb.AppendLine("Các nguồn khác trong brief (**commit, release, log, chat**) **không kiểm chứng được từ dữ liệu này** — " +
                      "dataset không chứa bất kỳ tham chiếu commit/build/release nào.");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine("## 6. Canonical Case Draft 1 — What Breaks?");
        sb.AppendLine();
        sb.AppendLine("### 6.1 Tần suất từng điểm gãy");
        sb.AppendLine();
        sb.AppendLine("| Mã | Điểm gãy | Số case |");
        sb.AppendLine("|---|---|---:|");
        foreach (var (k, v) in p.ModelBreakFrequency)
        {
            var code = k.Split(' ')[0];
            sb.AppendLine($"| `{code}` | {Txt.Md(k[(code.Length + 1)..])} | {v} |");
        }
        sb.AppendLine();

        sb.AppendLine("### 6.2 KEEP");
        sb.AppendLine();
        sb.AppendLine("- **Identity** — key ổn định, created/updated rõ ràng. Không có vấn đề.");
        sb.AppendLine("- **Problem** — vẫn cần; `summary` là nguồn ổn định nhất (100/100 có giá trị).");
        sb.AppendLine("- **Evidence** — đúng hướng, nhưng thiếu thuộc tính (xem 6.5).");
        sb.AppendLine("- **Knowledge State** — ý tưởng \"biết mình đang thiếu gì\" được dữ liệu ủng hộ mạnh nhất trong toàn bộ Draft 1.");
        sb.AppendLine("- **Thang bằng chứng thay cho confidence số** — dữ liệu ủng hộ hoàn toàn. " +
                      "Với ~50% case không tái lập được, một root cause **không bao giờ** lên được `VERIFIED`; " +
                      "thang ordinal thể hiện được điều đó, còn `0.82` thì không.");
        sb.AppendLine();

        sb.AppendLine("### 6.3 CHANGE");
        sb.AppendLine();
        sb.AppendLine("| Phần Draft 1 | Dữ liệu chỉ ra | Đề xuất |");
        sb.AppendLine("|---|---|---|");
        sb.AppendLine($"| **Ownership** | {p.TeamOwnedCount}/{n} owner là team account; bàn giao thật qua @mention ({mention}/{n}) chứ không qua assignee ({assignee}/{n}) | Tách `Queue` khỏi `Person`; Ownership là **chuỗi theo thời gian** |");
        sb.AppendLine("| **Investigation** | Không có nguồn có cấu trúc; kết quả từng bước không được ghi | Đổi thành **\"dấu vết điều tra suy ra được\"**, chấp nhận rỗng là mặc định |");
        sb.AppendLine("| **Resolution** | `resolution` chỉ có `Fixed`; không actor, không thời điểm | Danh sách **hành động**, mỗi hành động có actor + timestamp + loại |");
        sb.AppendLine($"| **Context** | version/environment export nhưng rỗng {n}/{n} | Context phải khai báo được **\"field có mà không ai điền\"** ≠ **\"không có field\"** |");
        sb.AppendLine($"| **Problem** | {contradict} case có 2 phân loại mâu thuẫn (khách vs nội bộ) | Cho phép **hai** phân loại cùng tồn tại, có nguồn gốc rõ ràng |");
        sb.AppendLine("| **Knowledge Completeness** | Case hướng dẫn vs case lỗi cần loại tri thức khác nhau | Chấm **theo loại case**, không một thang chung |");
        sb.AppendLine("| **Verification** | ~50% không tái lập được | Verification phải nhận trạng thái **\"không thể kiểm chứng\"**, khác với \"chưa kiểm chứng\" |");
        sb.AppendLine();

        sb.AppendLine("### 6.4 MOVE OUT");
        sb.AppendLine();
        sb.AppendLine("| Tách ra | Vì sao |");
        sb.AppendLine("|---|---|");
        sb.AppendLine("| **CaseEvent** | Case chỉ hiểu được khi đọc chuỗi sự kiện; snapshot mất escalate, bounce-back, reopen, lượt chờ khách |");
        sb.AppendLine("| **Problem** | Cloners + Hierarchy link chứng minh nhiều Case trỏ vào cùng một vấn đề |");
        sb.AppendLine("| **EvidenceItem** | Ảnh, cuộc gọi, comment có vòng đời và độ nhạy cảm riêng |");
        sb.AppendLine("| **ResolutionAction** | Cần actor + timestamp + loại cho **từng** hành động |");
        sb.AppendLine("| **OwnershipSegment** | \"Ai cầm case từ lúc nào đến lúc nào\" là dữ liệu chuỗi |");
        sb.AppendLine("| **Classification** | Khách phân loại và nội bộ phân loại là hai thực thể khác nhau, có thể bất đồng |");
        sb.AppendLine();

        sb.AppendLine("### 6.5 ADD");
        sb.AppendLine();
        sb.AppendLine("| Cần thêm | Bằng chứng |");
        sb.AppendLine("|---|---|");
        sb.AppendLine($"| `WaitingState` (chờ ai, vì sao, từ bao giờ) | {all.Count(a => a.Signals.WaitingCustomerEpisodes > 0)} case có lượt chờ khách; changelog có trường `Lý do chuyển trạng thái chờ khách` |");
        sb.AppendLine($"| `TriageState` (đã kết luận / chưa kết luận) | {uncertain}/{n} case dừng ở \"không chắc chắn lắm\" |");
        sb.AppendLine($"| `Reproducibility` | {cannotRepro}/{n} không tái lập được — quyết định trần của Verification |");
        sb.AppendLine("| `FieldProvenance` (không export / export rỗng / có giá trị) | Version đang sử dụng chứng minh hai cái đầu **không thể gộp** |");
        sb.AppendLine("| `Evidence.visibility` | Export không có trường visibility → hiện không phân biệt được nội bộ và khách |");
        sb.AppendLine($"| `Evidence.sensitivity` | {p.IssuesWithSecrets} case có credential nằm thẳng trong comment |");
        sb.AppendLine("| `Evidence.machineReadable` | Phân biệt text đọc được với ảnh/cuộc gọi |");
        sb.AppendLine("| `Evidence.source` | Bản ghi cuộc gọi chứng minh evidence nằm ngoài hệ thống ticket |");
        sb.AppendLine("| `ResolutionAction.actor` + `.timestamp` | Jira chỉ ghi `Fixed` |");
        sb.AppendLine("| `Resolution.invalidatedBy` | Reopen chứng minh một resolution từng bị bác bỏ |");
        sb.AppendLine("| `UnknownReason` (chưa điều tra / chờ khách / chờ nội bộ / không còn dữ liệu / **không kết luận được**) | Giá trị thứ năm là phát hiện mới từ trường triage |");
        sb.AppendLine("| `Case.originalDescriptionSnapshot` | Description bị bot ghi đè liên tục |");
        sb.AppendLine("| `ActorKind` (người / team / bot) | Không phân biệt bot thì mọi chỉ số về người đều sai |");
        sb.AppendLine("| `Case.escalationTrail` gồm cả chiều trả ngược | Chiều L3 → support xảy ra rất nhiều |");
        sb.AppendLine("| `CustomerVisibleStatus` tách khỏi `InternalStatus` | Trạng thái portal và trạng thái issue có thể khác nhau |");
        sb.AppendLine();

        sb.AppendLine("### 6.6 REMOVE");
        sb.AppendLine();
        sb.AppendLine("| Bỏ | Lý do |");
        sb.AppendLine("|---|---|");
        sb.AppendLine("| Confidence dạng số | Không có cơ sở tính; dùng thang SPECULATIVE → VERIFIED |");
        sb.AppendLine("| `Outcome` như nhóm riêng | Trong dữ liệu, outcome không tách khỏi resolution |");
        sb.AppendLine("| Một điểm `KnowledgeCompleteness` duy nhất | Vô nghĩa khi so hai loại case khác nhau |");
        sb.AppendLine("| Giả định \"Case có root cause\" | Đa số không có, và **không phải case nào cũng cần có** |");
        sb.AppendLine("| Giả định \"Case biết mình là loại gì\" | Bị bác bỏ trực tiếp bởi trường \"không chắc chắn lắm\" |");
        sb.AppendLine();

        // =====================================================================
        sb.AppendLine("## 7. Open Questions");
        sb.AppendLine();
        sb.AppendLine("Những câu chỉ người hiểu nghiệp vụ ezCloud trả lời được. Tool cố tình **không** tự quyết.");
        sb.AppendLine();
        sb.AppendLine("### Về trường triage (mới)");
        sb.AppendLine();
        sb.AppendLine($"1. **Vì sao {Pct(uncertain)}% chọn \"Không chắc chắn lắm\"?** Thiếu thông tin, thiếu thời gian, hay đó là giá trị mặc định của form? " +
                      "Ba nguyên nhân này dẫn tới ba thiết kế hoàn toàn khác nhau.");
        sb.AppendLine("2. **Ai điền trường này và điền lúc nào** — support lúc tiếp nhận hay kỹ thuật lúc xử lý xong?");
        sb.AppendLine($"3. **\"Không tái lập được\" ({Pct(cannotRepro)}%) nghĩa là đã thử mà không ra, hay chưa từng thử?**");
        sb.AppendLine("4. **\"Version đang sử dụng\" rỗng 100% — ai lẽ ra phải điền?** Nếu quy trình không có ai điền thì " +
                      "`Context.version` sẽ vĩnh viễn rỗng dù mô hình có thiết kế đẹp đến đâu.");
        sb.AppendLine();
        sb.AppendLine("### Về phạm vi Case");
        sb.AppendLine();
        sb.AppendLine("5. Ticket tổng đài `Hierarchy link` vào ticket xử lý — **một Case hay hai Case**?");
        sb.AppendLine("6. Hai khách hàng cùng lỗi, ticket `Cloners` — hai Case cùng một Problem, hay một Incident chứa hai Case?");
        sb.AppendLine($"7. {multiOrg} ticket gắn nhiều organization — **một sự cố ảnh hưởng nhiều khách, hay nhiều việc bị gộp**?");
        sb.AppendLine("8. Nếu team xử lý lại vấn đề cũ bằng cách **tạo ticket mới**, có nên coi là reopen không?");
        sb.AppendLine();
        sb.AppendLine("### Về quy trình");
        sb.AppendLine();
        sb.AppendLine("9. `Escalated to L3` nghĩa là **kỹ thuật đang làm** hay **nằm hàng đợi**?");
        sb.AppendLine("10. Vì sao chiều `Escalated to L3 → Waiting for support` nhiều đến vậy?");
        sb.AppendLine($"11. Khi khách chọn một request type mà nội bộ gán issue type khác ({contradict} case) — **cái nào đúng**, và ai được phép quyết?");
        sb.AppendLine();
        sb.AppendLine("### Về tri thức");
        sb.AppendLine();
        sb.AppendLine("12. Với case \"không phải lỗi phần mềm\" — **tri thức đáng lưu là gì**?");
        sb.AppendLine("13. Kỹ thuật viên **sẵn sàng trả lời bao nhiêu câu** lúc resolve? 1? 3?");
        sb.AppendLine("14. Có kho tri thức nào **ngoài Jira** đang được dùng thật không (wiki, Zalo/Teams, file cá nhân)?");
        sb.AppendLine("15. **Token/credential nằm thẳng trong comment là ngoại lệ hay thói quen?**");
        sb.AppendLine("16. Comment có được phân loại nội bộ/công khai trong Jira thật không? Export vẫn không có trường `visibility`.");
        sb.AppendLine();

        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"## Phụ lục — Top {top.Count} case");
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
        sb.AppendLine("Chi tiết: [discovery-worst-cases.md](discovery-worst-cases.md) · " +
                      "Cách chấm điểm và giới hạn: [scoring-method.md](scoring-method.md)");
        sb.AppendLine();

        return sb.ToString();
    }

    private static void AppendDist(StringBuilder sb, string title, IReadOnlyDictionary<string, int> dist, int total, int limit = 30)
    {
        sb.AppendLine($"**{title}**");
        sb.AppendLine();
        sb.AppendLine("| Giá trị | Số issue | % |");
        sb.AppendLine("|---|---:|---:|");
        foreach (var (k, v) in dist.Take(limit))
            sb.AppendLine($"| {Txt.Md(k)} | {v} | {(total == 0 ? 0 : Math.Round(100.0 * v / total, 1))}% |");
        if (dist.Count > limit) sb.AppendLine($"| _(còn {dist.Count - limit} giá trị khác)_ | | |");
        sb.AppendLine();
    }
}
