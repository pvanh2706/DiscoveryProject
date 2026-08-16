using System.Text;
using JiraDiscovery.Analysis;
using JiraDiscovery.Util;

namespace JiraDiscovery.Report;

/// <summary>
/// Writes docs/discovery/scoring-method.md. The weight tables are emitted from the live constants in
/// <see cref="Scorer.Weights"/> so the document cannot drift from the code that produced the ranking.
/// </summary>
public static class ScoringMethodReport
{
    public static string Render(IReadOnlyList<CaseAnalysis> all, IReadOnlyList<CaseAnalysis> top, DateTimeOffset generatedAt)
    {
        var sb = new StringBuilder();
        var W = typeof(Scorer.Weights);

        sb.AppendLine("# Scoring Method — heuristic, trọng số, giới hạn, false positive");
        sb.AppendLine();
        sb.AppendLine($"> Sinh tự động lúc {generatedAt:yyyy-MM-dd HH:mm}. Bảng trọng số in thẳng từ hằng số trong " +
                      "`Scorer.Weights`, nên không thể lệch với code đã tạo ra thứ hạng.");
        sb.AppendLine();

        // ================================================================
        sb.AppendLine("## 1. \"Worst\" nghĩa là gì");
        sb.AppendLine();
        sb.AppendLine("**Không** phải \"ticket làm ẩu\", **không** phải \"case khó nhất\".");
        sb.AppendLine();
        sb.AppendLine("`Worst` = **case có khả năng phá vỡ Canonical Case Draft 1 cao nhất**. " +
                      "Một ticket xử lý gọn trong 2 giờ vẫn có thể đứng đầu bảng nếu nó chứng minh mô hình của chúng ta " +
                      "không mô tả nổi nó. Vì vậy trọng số ưu tiên **tín hiệu cấu trúc** hơn **tín hiệu khối lượng**.");
        sb.AppendLine();

        sb.AppendLine("## 2. Nguyên tắc");
        sb.AppendLine();
        sb.AppendLine("1. **Deterministic.** Không LLM, không ngẫu nhiên. Cùng input → cùng thứ hạng.");
        sb.AppendLine("2. **Giải thích được từng điểm.** Mỗi case liệt kê đủ tín hiệu đã cộng điểm kèm bằng chứng.");
        sb.AppendLine("3. **FACT tách khỏi HEURISTIC.** Tín hiệu đếm từ trường có cấu trúc gắn nhãn `FACT`; " +
                      "tín hiệu khớp từ khoá trên văn bản tự do gắn nhãn `HEURISTIC` và **không bao giờ** phát biểu như sự thật.");
        sb.AppendLine("4. **Chặn trần tín hiệu khối lượng**, để ticket dài dòng không đẩy văng case ít chữ nhưng gãy cấu trúc.");
        sb.AppendLine("5. **Lọc bot trước khi đếm.** Hai tài khoản automation tạo ~2/3 changelog.");
        sb.AppendLine("6. **Không bịa root cause.** Nếu dữ liệu không nêu nguyên nhân, kết quả là `UNKNOWN` " +
                      "kèm câu hỏi cần hỏi người, không phải một phỏng đoán trông có vẻ hợp lý.");
        sb.AppendLine();

        // ================================================================
        sb.AppendLine("## 3. Bảng trọng số");
        sb.AppendLine();

        sb.AppendLine("### Nhóm 1 — Vòng đời (Case không phải snapshot)");
        Table(sb,
        [
            ("REOPEN", "mỗi lần rời khỏi trạng thái kết thúc", C(W, "Reopen"), "FACT"),
            ("L3_BOUNCE_BACK", "mỗi lần `Escalated to L3` → `Waiting for support`", C(W, "DeEscalationBounce"), "FACT"),
            ("ESCALATION", "mỗi sự kiện escalate (status hoặc custom field)", C(W, "Escalation"), "FACT"),
            ("STATUS_CHURN", "mỗi lần đổi trạng thái thật (from ≠ to)", C(W, "RealStatusTransition"), "FACT"),
            ("WAITING_CUSTOMER", "mỗi lượt chờ khách (+ mỗi ngày chờ)", C(W, "WaitingCustomerEpisode"), "FACT")
        ]);

        sb.AppendLine("### Nhóm 2 — Ownership churn");
        Table(sb,
        [
            ("ISSUETYPE_CHANGED", "mỗi lần đổi Issue Type", C(W, "IssueTypeChange"), "FACT"),
            ("TECH_OWNER_CHANGED", "mỗi lần đổi Kỹ thuật phụ trách", C(W, "TechnicalOwnerChange"), "FACT"),
            ("COMPONENT_CHANGED", "mỗi lần đổi Component", C(W, "ComponentChange"), "FACT"),
            ("ASSIGNEE_CHANGED", "mỗi lần đổi Assignee", C(W, "AssigneeChange"), "FACT"),
            ("VERSION_CHANGED", "mỗi lần đổi Version", C(W, "VersionChange"), "FACT"),
            ("SITE_CHANGED", "mỗi lần đổi Cơ sở (Site)", C(W, "SiteChange"), "FACT"),
            ("ORG_CHANGED", "mỗi lần đổi Organizations", C(W, "OrganizationChange"), "FACT")
        ]);

        sb.AppendLine("### Nhóm 3 — Tri thức phân tán ngoài trường text");
        Table(sb,
        [
            ("CLONE_LINK", "mỗi link Cloners", C(W, "CloneLink"), "FACT"),
            ("PHONE_CALL_EVIDENCE", "mỗi bản ghi cuộc gọi tổng đài", C(W, "CallEvent"), "FACT"),
            ("PARTICIPANTS", $"mỗi người thật tham gia (trần {C(W, "CapParticipants")})", C(W, "Participant"), "FACT"),
            ("COMMENT_VOLUME", $"mỗi comment (trần {C(W, "CapComments")})", C(W, "Comment"), "FACT"),
            ("MENTION_HANDOFF", $"mỗi `[~user]` (trần {C(W, "CapMentions")})", C(W, "MentionHandoff"), "HEURISTIC"),
            ("HIERARCHY_LINK", "mỗi link phân cấp", C(W, "HierarchyLink"), "FACT"),
            ("ATTACHMENT", $"mỗi attachment (trần {C(W, "CapAttachments")})", C(W, "Attachment"), "FACT"),
            ("EMBEDDED_IMAGES", $"mỗi ảnh nhúng (trần {C(W, "CapEmbeddedImages")})", C(W, "EmbeddedImage"), "FACT")
        ]);

        sb.AppendLine("### Nhóm 4 — Lỗ hổng tri thức");
        Table(sb,
        [
            ("RESOLVED_NO_ROOT_CAUSE", "đã đóng nhưng không có câu nào nêu nguyên nhân", C(W, "ResolvedWithoutRootCause"), "HEURISTIC"),
            ("OUTCOME_ONLY_CLOSURE", "comment chốt chỉ báo kết quả", C(W, "OutcomeOnlyClosure"), "HEURISTIC"),
            ("FAST_RESOLVE_THIN_TRAIL", "đóng < 4h với ≤ 2 comment người", C(W, "ResolvedFastThinTrail"), "FACT"),
            ("KNOWLEDGE_IN_IMAGES", "có ảnh nhưng không comment người nào ≥ 40 ký tự", C(W, "KnowledgeOnlyInImages"), "HEURISTIC"),
            ("ESCALATED_UNRESOLVED", "đang ở L3 và chưa có resolution", C(W, "EscalatedUnresolved"), "FACT"),
            ("NO_COMMENTS", "không có comment nào", C(W, "NoComments"), "FACT"),
            ("NO_DESCRIPTION", "không có description", C(W, "NoDescription"), "FACT"),
            ("DESCRIPTION_REWRITTEN", "mỗi lần **người** sửa description", C(W, "HumanDescriptionEdit"), "FACT")
        ]);

        sb.AppendLine("### Nhóm 5 — Một ticket nhiều vấn đề");
        Table(sb,
        [
            ("MULTI_PROBLEM_LANGUAGE", "mỗi từ khoá chuyển ý (\"ngoài ra\", \"vấn đề thứ\"…)", C(W, "MultiProblemMarker"), "HEURISTIC"),
            ("MULTI_COMPONENT", "mỗi component vượt quá cái đầu tiên", C(W, "MultiComponent"), "FACT"),
            ("ENUMERATED_ITEMS", $"mỗi mục đánh số vượt mục đầu (trần {C(W, "CapNumberedItems")})", C(W, "NumberedItemBeyondFirst"), "HEURISTIC")
        ]);

        sb.AppendLine("### Nhóm 6 — Độ nhạy cảm evidence");
        Table(sb, [("SENSITIVE_DATA", "phát hiện credential/token trong text", C(W, "SecretInText"), "FACT")]);

        sb.AppendLine("### Nhóm 7 — Triage chưa kết luận *(chỉ đo được từ export thứ hai)*");
        Table(sb,
        [
            ("MULTI_ORGANIZATION", "ticket thuộc nhiều hơn 1 organization", C(W, "MultiOrganization"), "FACT"),
            ("REQUEST_TYPE_CONTRADICTS_TYPE", "khách chọn loại yêu cầu ≠ issue type nội bộ", C(W, "RequestTypeContradictsIssueType"), "FACT"),
            ("BUG_FLAG_UNCERTAIN", "\"Đây là lỗi phần mềm?\" = *không chắc chắn lắm*", C(W, "BugFlagUncertain"), "FACT"),
            ("NO_CONCLUSION_STATED", "có comment người nhưng không comment nào báo kết quả kiểm tra", C(W, "NoConclusionEverStated"), "HEURISTIC"),
            ("UNEXPLAINED_OUTCOME_ENDING", "kết thúc bằng câu báo xong, trước đó không có bước nêu kết quả", C(W, "UnexplainedOutcomeEnding"), "HEURISTIC"),
            ("CANNOT_REPRODUCE", "\"Bạn tái lập lại được lỗi?\" = *Không*", C(W, "CannotReproduce"), "FACT"),
            ("TRIAGE_FIELDS_MISSING", "thiếu giá trị ở trường phân loại lỗi/tái lập", C(W, "TriageFieldsMissing"), "FACT"),
            ("PORTAL_STATUS_DISAGREES", "trạng thái portal khách ≠ trạng thái issue", C(W, "PortalStatusDisagrees"), "FACT")
        ]);

        // ================================================================
        sb.AppendLine("## 4. Phân loại ý định comment (dùng cho Investigation/Resolution reconstructed)");
        sb.AppendLine();
        sb.AppendLine("Mỗi comment của người được gán **một** ý định, theo thứ tự ưu tiên dưới đây — " +
                      "khớp đầu tiên thắng. Thứ tự này quan trọng: \"đã báo khách xong\" phải thắng \"hướng dẫn khách\", " +
                      "nếu không mọi câu chốt sẽ bị hiểu nhầm thành hướng dẫn.");
        sb.AppendLine();
        sb.AppendLine("| Ưu tiên | Mã | Ý nghĩa | Dùng vào mục |");
        sb.AppendLine("|---:|---|---|---|");
        var order = 0;
        foreach (var (code, label, _) in Model.Vocab.CommentIntents)
        {
            order++;
            var used = code switch
            {
                "ASK_CUSTOMER" or "REPORT_CHECK" or "VENDOR" or "PHONE" or "HANDOFF" => "Investigation",
                "OUTCOME" or "GUIDANCE" => "Resolution",
                _ => "(loại khỏi cả hai)"
            };
            sb.AppendLine($"| {order} | `{code}` | {Txt.Md(label)} | {used} |");
        }
        sb.AppendLine($"| {order + 1} | `IMAGE_ONLY` | Comment chỉ có ảnh, không có chữ | (loại) |");
        sb.AppendLine($"| {order + 2} | `UNCLASSIFIED` | Không khớp mẫu nào | (loại) |");
        sb.AppendLine();
        sb.AppendLine("**Thứ tự bước là `FACT`** (theo timestamp comment). **Nhãn ý định là `INFERENCE`.** " +
                      "Việc một comment chứa chữ \"đã xử lý\" là bằng chứng có người gõ câu đó — " +
                      "**không** phải bằng chứng vấn đề đã được giải quyết.");
        sb.AppendLine();

        // ================================================================
        sb.AppendLine("## 5. False positive — nơi cách chấm này đánh giá nhầm");
        sb.AppendLine();
        sb.AppendLine("Phần này quan trọng ngang bảng trọng số. Mọi tín hiệu `HEURISTIC` đều có cách sai riêng.");
        sb.AppendLine();
        sb.AppendLine("| Tín hiệu | Sai như thế nào | Hướng nào | Giảm thiểu bằng cách |");
        sb.AppendLine("|---|---|---|---|");
        sb.AppendLine("| `RESOLVED_NO_ROOT_CAUSE` | Nguyên nhân được viết bằng chữ **không** nằm trong từ điển (\"cấu hình sai\", \"khách chưa bật\"), hoặc viết không dấu, hoặc nằm **trong ảnh** | **Dương tính giả** — báo thiếu nguyên nhân trong khi có | Đọc tay; mở rộng từ điển sau khi người bản địa duyệt |");
        sb.AppendLine("| `RESOLVED_NO_ROOT_CAUSE` | Từ \"nguyên nhân\" xuất hiện trong câu hỏi (\"chưa rõ nguyên nhân\") | **Âm tính giả** — tưởng có nguyên nhân | Cần phân tích cú pháp phủ định, hiện chưa làm |");
        sb.AppendLine("| `OUTCOME_ONLY_CLOSURE` | Comment chốt ngắn nhưng **ảnh kèm theo** chứa toàn bộ giải thích | **Dương tính giả** | Chỉ giải được nếu đọc được ảnh |");
        sb.AppendLine("| `NO_CONCLUSION_STATED` | Kết luận được nói **qua điện thoại** hoặc trong ticket kỹ thuật liên kết | **Dương tính giả** | Gộp case theo link trước khi chấm |");
        sb.AppendLine("| `MENTION_HANDOFF` | `[~user]` chỉ là cách xưng hô lịch sự (\"Dear [~ngocnh]\"), **không** phải bàn giao | **Dương tính giả — phổ biến nhất trong dataset này** | Hiện chưa phân biệt lời chào với lời giao việc |");
        sb.AppendLine("| `MULTI_PROBLEM_LANGUAGE` | \"Ngoài ra\" dùng để nói thêm chi tiết của **cùng** một vấn đề | **Dương tính giả** | Chỉ người đọc mới phân biệt được |");
        sb.AppendLine("| `ENUMERATED_ITEMS` | Danh sách đánh số là **biểu mẫu** chứ không phải nhiều vấn đề | Đã chặn bằng cách bỏ qua khi description khớp mẫu template, nhưng mẫu mới sẽ lọt | Cập nhật danh sách template |");
        sb.AppendLine("| `KNOWLEDGE_IN_IMAGES` | Ngưỡng 40 ký tự là **tuỳ ý**; câu ngắn vẫn có thể đủ nghĩa (\"Do chưa bật thuế\") | Cả hai hướng | Ngưỡng cần hiệu chỉnh bằng đọc tay |");
        sb.AppendLine("| `FAST_RESOLVE_THIN_TRAIL` | Case **thật sự đơn giản** (đổi 1 tham số) bị chấm như case mất tri thức | **Dương tính giả** | Cần nhãn \"độ khó\" do người gán |");
        sb.AppendLine("| `ESCALATED_UNRESOLVED` | Case **mới escalate hôm qua** bị chấm ngang case nằm im 3 tuần | **Dương tính giả** | Nên cộng thêm yếu tố thời gian nằm im |");
        sb.AppendLine("| `BUG_FLAG_UNCERTAIN` | Nếu \"Không chắc chắn lắm\" là **giá trị mặc định** của form thì đây không phải tín hiệu gì cả | **Dương tính giả trên diện rộng** | **Chưa kiểm chứng được — xem Open Question #1** |");
        sb.AppendLine("| `CANNOT_REPRODUCE` | \"Không\" có thể nghĩa *chưa thử* chứ không phải *đã thử mà không ra* | Không xác định | Cần hỏi quy trình |");
        sb.AppendLine("| `REQUEST_TYPE_CONTRADICTS_TYPE` | Khách chọn sai request type là chuyện **bình thường**; nội bộ sửa lại là **đúng quy trình**, không phải bất thường | **Dương tính giả** | Cần biết quy trình có coi việc này là bình thường không |");
        sb.AppendLine("| `MULTI_ORGANIZATION` | Có thể chỉ là cách gắn thẻ nhóm khách hàng, không phải sự cố đa khách | **Dương tính giả** | Cần hỏi cách dùng trường Organizations |");
        sb.AppendLine("| `DESCRIPTION_REWRITTEN` | Ở lần chạy đầu tín hiệu này chiếm top vì **bot** `ezMessage System` ghi đè description | Đã sửa: chỉ đếm sửa đổi của người | Nếu Jira có bot khác, phải thêm login vào `ActorRef.IsBot` |");
        sb.AppendLine();
        sb.AppendLine("**Rủi ro hệ thống lớn nhất:** từ điển tiếng Việt do người viết công cụ tự soạn, **chưa ai trong team duyệt**. " +
                      "Nếu team dùng cách diễn đạt khác thói quen giả định ở đây, tỉ lệ dương tính giả sẽ cao đồng loạt " +
                      "chứ không rải rác — và bảng xếp hạng vẫn trông hợp lý.");
        sb.AppendLine();

        // ================================================================
        sb.AppendLine("## 6. Tín hiệu trong brief mà tool CỐ TÌNH không chấm");
        sb.AppendLine();
        sb.AppendLine("| Tín hiệu | Vì sao bỏ |");
        sb.AppendLine("|---|---|");
        sb.AppendLine("| \"description và comments mâu thuẫn\" | Phát hiện mâu thuẫn ngữ nghĩa cần đọc hiểu. Heuristic từ khoá sẽ sai nhiều hơn đúng |");
        sb.AppendLine("| \"cùng một vấn đề ở nhiều khách hàng\" | Chỉ chấm khi có link `Cloners` (FACT) hoặc nhiều organization. Hai ticket cùng lỗi mà **không** link nhau cần so khớp nội dung — ngoài phạm vi |");
        sb.AppendLine("| \"resolution mơ hồ\" | Đã tách thành các tín hiệu đo được (`RESOLVED_NO_ROOT_CAUSE`, `OUTCOME_ONLY_CLOSURE`, `NO_CONCLUSION_STATED`). \"Mơ hồ\" chung chung không đo được |");
        sb.AppendLine("| \"support đưa workaround trước khi technical xử lý\" | Có tính (`WorkaroundBeforeTechnical`) nhưng **không cộng điểm**: thứ tự comment không chứng minh quan hệ nhân quả |");
        sb.AppendLine();

        // ================================================================
        sb.AppendLine("## 7. Giới hạn của phương pháp");
        sb.AppendLine();
        sb.AppendLine("1. **Trọng số là phán đoán, không phải đo đạc.** Chưa hiệu chỉnh với bất kỳ nhãn nào do người gán. " +
                      "Thứ hạng là **gợi ý thứ tự đọc**, không phải kết luận.");
        sb.AppendLine("2. **Cộng tuyến tính.** Nhiều tín hiệu nhỏ có thể vượt một tín hiệu lớn thực sự quan trọng.");
        sb.AppendLine("3. **Không đọc được ảnh.** Với dataset mà phần lớn case có ảnh, đây là giới hạn trần.");
        sb.AppendLine("4. **Không gộp case liên kết.** Ticket tổng đài và ticket xử lý được chấm riêng dù có thể là một vụ việc.");
        sb.AppendLine("5. **Thiên lệch theo mẫu.** Mẫu chỉ trải vài ngày và phần lớn chưa đóng, nên tín hiệu \"chưa xong\" " +
                      "chiếm ưu thế hơn tín hiệu \"đã xong mà mất tri thức\".");
        sb.AppendLine("6. **Không có ground truth.** Không có tập case được người đánh dấu là \"thật sự khó\" để đối chiếu.");
        sb.AppendLine();

        // ================================================================
        sb.AppendLine("## 8. Phân bố điểm thực tế");
        sb.AppendLine();
        var scores = all.Select(a => a.Signals.Score).OrderByDescending(x => x).ToList();
        if (scores.Count > 0)
        {
            sb.AppendLine($"- Số case chấm: **{scores.Count}**");
            sb.AppendLine($"- Cao nhất **{scores[0]:0.#}** · thấp nhất **{scores[^1]:0.#}**");
            sb.AppendLine($"- Trung bình **{scores.Average():0.##}** · trung vị **{Txt.Median(scores.Select(s => (int)Math.Round(s)).ToList()):0.#}**");
            if (top.Count > 0) sb.AppendLine($"- Ngưỡng lọt top {top.Count}: **{top[^1].Signals.Score:0.#}**");
            var gap = top.Count > 0 && scores.Count > top.Count ? top[^1].Signals.Score - scores[top.Count] : 0;
            sb.AppendLine($"- Khoảng cách giữa case thứ {top.Count} và thứ {top.Count + 1}: **{gap:0.#} điểm** — " +
                          (gap < 2 ? "**rất nhỏ**, nghĩa là ranh giới top-20 gần như tuỳ ý; case thứ 21 cũng đáng đọc."
                                   : "đủ rõ để coi ranh giới là có ý nghĩa."));
        }
        sb.AppendLine();

        sb.AppendLine("## 9. Cách phản biện thứ hạng");
        sb.AppendLine();
        sb.AppendLine("1. Mở [discovery-worst-cases.md](discovery-worst-cases.md), xem mục **1. Why selected** — mọi điểm đều có bằng chứng.");
        sb.AppendLine("2. Sửa hằng số trong `src/JiraDiscovery/Analysis/Scorer.cs` → `Weights`.");
        sb.AppendLine("3. Sửa từ điển trong `src/JiraDiscovery/Model/Vocab.cs` nếu cách diễn đạt của team khác giả định.");
        sb.AppendLine("4. Chạy lại tool — tài liệu này và thứ hạng tự cập nhật.");
        sb.AppendLine();

        return sb.ToString();
    }

    private static double C(Type t, string name) =>
        (double)(t.GetField(name)?.GetRawConstantValue() ?? 0.0);

    private static void Table(StringBuilder sb, (string Signal, string Rule, double Weight, string Kind)[] rows)
    {
        sb.AppendLine("| Tín hiệu | Quy tắc | Trọng số | Loại |");
        sb.AppendLine("|---|---|---:|---|");
        foreach (var r in rows.OrderByDescending(r => r.Weight))
            sb.AppendLine($"| `{r.Signal}` | {Txt.Md(r.Rule)} | {r.Weight:0.#} | {r.Kind} |");
        sb.AppendLine();
    }
}
