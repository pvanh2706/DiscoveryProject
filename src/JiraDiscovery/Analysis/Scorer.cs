using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Analysis;

/// <summary>
/// Ranks cases by "how likely is this one to break Canonical Case Draft 1?" — NOT by ticket quality.
///
/// Design choices worth arguing with:
///  * Weights are hand-set constants, visible in <see cref="Weights"/> and printed into
///    docs/discovery/scoring-method.md, so a reviewer can change one number and re-run.
///  * Structural signals (issue type changed, component changed, reopen, clone links) outrank raw
///    volume, because a case with 9 comments proves less about the model than a case whose
///    classification changed mid-flight.
///  * Every contribution records whether it came from a FACT or a HEURISTIC.
///  * Volume signals are capped so one chatty ticket cannot crowd out structurally interesting ones.
/// </summary>
public static class Scorer
{
    /// <summary>Every weight in one place. Changing a value here changes the ranking and the generated doc.</summary>
    public static class Weights
    {
        // --- Group 1: lifecycle proves Case is not a snapshot ---
        public const double Reopen = 12.0;
        public const double DeEscalationBounce = 4.0;
        public const double Escalation = 2.5;
        public const double RealStatusTransition = 0.4;
        public const double WaitingCustomerEpisode = 2.0;
        public const double LongWaitingCustomerDay = 1.0;

        // --- Group 2: ownership churn proves Case has no single owner ---
        public const double IssueTypeChange = 6.0;
        public const double ComponentChange = 3.0;
        public const double TechnicalOwnerChange = 4.0;
        public const double AssigneeChange = 2.0;
        public const double SiteChange = 1.0;
        public const double OrganizationChange = 1.0;
        public const double VersionChange = 2.0;

        // --- Group 3: knowledge is dispersed outside the text fields ---
        public const double Comment = 1.2;
        public const double Participant = 1.5;
        public const double MentionHandoff = 1.0;
        public const double Attachment = 0.8;
        public const double EmbeddedImage = 0.8;
        public const double CloneLink = 5.0;
        public const double HierarchyLink = 1.0;
        public const double CallEvent = 2.0;

        // --- Group 4: knowledge gaps ---
        public const double ResolvedWithoutRootCause = 6.0;
        public const double OutcomeOnlyClosure = 6.0;
        public const double ResolvedFastThinTrail = 5.0;
        public const double EscalatedUnresolved = 4.0;
        public const double KnowledgeOnlyInImages = 5.0;
        public const double NoComments = 3.0;
        public const double NoDescription = 3.0;
        public const double HumanDescriptionEdit = 0.8;

        // --- Group 5: one ticket, several problems ---
        public const double MultiProblemMarker = 4.0;
        public const double NumberedItemBeyondFirst = 1.5;
        public const double MultiComponent = 2.5;

        // --- Group 6: evidence sensitivity ---
        public const double SecretInText = 4.0;

        // --- Group 7: triage never concluded (only measurable since the second export) ---
        public const double BugFlagUncertain = 5.0;
        public const double CannotReproduce = 4.0;
        public const double TriageFieldsMissing = 3.0;
        public const double RequestTypeContradictsIssueType = 5.0;
        public const double MultiOrganization = 6.0;
        public const double PortalStatusDisagrees = 2.0;
        public const double NoConclusionEverStated = 5.0;
        public const double UnexplainedOutcomeEnding = 5.0;

        // --- Caps: stop raw volume from dominating structure ---
        public const double CapComments = 12.0;
        public const double CapParticipants = 12.0;
        public const double CapAttachments = 8.0;
        public const double CapEmbeddedImages = 8.0;
        public const double CapMentions = 8.0;
        public const double CapStatusTransitions = 8.0;
        public const double CapNumberedItems = 6.0;
    }

    public static void Score(IssueRecord issue, CaseSignals s)
    {
        var c = s.Contributions;

        // ---------------- Group 1: lifecycle ----------------
        AddCapped(c, "REOPEN", $"{s.ReopenEvents} lần chuyển ra khỏi trạng thái kết thúc",
            s.ReopenEvents * Weights.Reopen, "FACT", s.ReopenEvents > 0);

        AddCapped(c, "L3_BOUNCE_BACK", $"{s.DeEscalationEvents} lần Escalated to L3 → Waiting for support",
            s.DeEscalationEvents * Weights.DeEscalationBounce, "FACT", s.DeEscalationEvents > 0);

        AddCapped(c, "ESCALATION", $"{s.EscalationEvents} sự kiện escalate",
            s.EscalationEvents * Weights.Escalation, "FACT", s.EscalationEvents > 0);

        AddCapped(c, "STATUS_CHURN", $"{s.RealStatusTransitions} lần đổi trạng thái thật (bỏ {s.SelfStatusTransitions} self-transition của bot)",
            Math.Min(s.RealStatusTransitions * Weights.RealStatusTransition, Weights.CapStatusTransitions),
            "FACT", s.RealStatusTransitions > 0);

        AddCapped(c, "WAITING_CUSTOMER", $"{s.WaitingCustomerEpisodes} lượt chờ khách, tổng {Txt.Duration(s.WaitingCustomerTotal)}",
            s.WaitingCustomerEpisodes * Weights.WaitingCustomerEpisode
                + s.WaitingCustomerTotal.TotalDays * Weights.LongWaitingCustomerDay,
            "FACT", s.WaitingCustomerEpisodes > 0);

        // ---------------- Group 2: ownership churn ----------------
        AddCapped(c, "ISSUETYPE_CHANGED", $"{s.IssueTypeChanges} lần đổi Issue Type",
            s.IssueTypeChanges * Weights.IssueTypeChange, "FACT", s.IssueTypeChanges > 0);

        AddCapped(c, "COMPONENT_CHANGED", $"{s.ComponentChanges} lần đổi Component",
            s.ComponentChanges * Weights.ComponentChange, "FACT", s.ComponentChanges > 0);

        AddCapped(c, "TECH_OWNER_CHANGED", $"{s.TechnicalOwnerChanges} lần đổi Kỹ thuật phụ trách",
            s.TechnicalOwnerChanges * Weights.TechnicalOwnerChange, "FACT", s.TechnicalOwnerChanges > 0);

        AddCapped(c, "ASSIGNEE_CHANGED", $"{s.AssigneeChanges} lần đổi Assignee",
            s.AssigneeChanges * Weights.AssigneeChange, "FACT", s.AssigneeChanges > 0);

        AddCapped(c, "SITE_CHANGED", $"{s.SiteChanges} lần đổi Cơ sở (Site)",
            s.SiteChanges * Weights.SiteChange, "FACT", s.SiteChanges > 0);

        AddCapped(c, "ORG_CHANGED", $"{s.OrganizationChanges} lần đổi Organizations",
            s.OrganizationChanges * Weights.OrganizationChange, "FACT", s.OrganizationChanges > 0);

        AddCapped(c, "VERSION_CHANGED", $"{s.VersionChanges} lần đổi Version",
            s.VersionChanges * Weights.VersionChange, "FACT", s.VersionChanges > 0);

        // ---------------- Group 3: dispersed knowledge ----------------
        AddCapped(c, "COMMENT_VOLUME", $"{s.CommentCount} comment ({s.BoilerplateCommentCount} là mẫu tự động)",
            Math.Min(s.CommentCount * Weights.Comment, Weights.CapComments), "FACT", s.CommentCount > 0);

        AddCapped(c, "PARTICIPANTS", $"{s.ParticipantCount} người thật tham gia" +
                (s.TeamAccountsInvolved.Count > 0 ? $" + {s.TeamAccountsInvolved.Count} team account" : ""),
            Math.Min(s.ParticipantCount * Weights.Participant, Weights.CapParticipants), "FACT", s.ParticipantCount > 0);

        AddCapped(c, "MENTION_HANDOFF", $"{s.MentionHandoffCount} lần @mention trong comment (bàn giao bằng text)",
            Math.Min(s.MentionHandoffCount * Weights.MentionHandoff, Weights.CapMentions),
            "HEURISTIC", s.MentionHandoffCount > 0);

        AddCapped(c, "ATTACHMENTS", $"{s.AttachmentCount} attachment ({s.ImageAttachmentCount} ảnh)",
            Math.Min(s.AttachmentCount * Weights.Attachment, Weights.CapAttachments), "FACT", s.AttachmentCount > 0);

        AddCapped(c, "EMBEDDED_IMAGES", $"{s.EmbeddedImageRefCount} ảnh nhúng trong description/comment",
            Math.Min(s.EmbeddedImageRefCount * Weights.EmbeddedImage, Weights.CapEmbeddedImages),
            "FACT", s.EmbeddedImageRefCount > 0);

        AddCapped(c, "CLONE_LINK", $"{s.CloneLinkCount} link Cloners (dấu hiệu cùng vấn đề lặp ở nơi khác)",
            s.CloneLinkCount * Weights.CloneLink, "FACT", s.CloneLinkCount > 0);

        AddCapped(c, "HIERARCHY_LINK", $"{s.HierarchyLinkCount} link phân cấp tới issue khác",
            s.HierarchyLinkCount * Weights.HierarchyLink, "FACT", s.HierarchyLinkCount > 0);

        AddCapped(c, "PHONE_CALL_EVIDENCE", $"{s.CallEvents} bản ghi cuộc gọi tổng đài (evidence nằm ngoài Jira)",
            s.CallEvents * Weights.CallEvent, "FACT", s.CallEvents > 0);

        // ---------------- Group 4: knowledge gaps ----------------
        AddCapped(c, "RESOLVED_NO_ROOT_CAUSE", "Đã có resolution nhưng không có câu chữ nêu nguyên nhân",
            Weights.ResolvedWithoutRootCause, "HEURISTIC", s.ResolvedWithoutRootCause);

        AddCapped(c, "OUTCOME_ONLY_CLOSURE", $"Comment chốt chỉ báo kết quả: \"{s.OutcomeOnlyQuote}\"",
            Weights.OutcomeOnlyClosure, "HEURISTIC", s.HasOutcomeOnlyClosure);

        AddCapped(c, "FAST_RESOLVE_THIN_TRAIL",
            s.TimeToResolution is { } t ? $"Đóng sau {Txt.Duration(t)} với chỉ {s.HumanCommentCount} comment người thật" : "",
            Weights.ResolvedFastThinTrail, "FACT", s.ResolvedFastWithThinTrail);

        AddCapped(c, "ESCALATED_UNRESOLVED", "Đang Escalated to L3 và chưa có resolution",
            Weights.EscalatedUnresolved, "FACT", s.IsEscalatedUnresolved);

        AddCapped(c, "KNOWLEDGE_IN_IMAGES", $"Có {s.EmbeddedImageRefCount} ảnh nhưng không comment nào có đoạn chữ ≥40 ký tự",
            Weights.KnowledgeOnlyInImages, "HEURISTIC", s.KnowledgeOnlyInImages);

        AddCapped(c, "NO_COMMENTS", "Không có comment nào", Weights.NoComments, "FACT", s.NoCommentsAtAll);

        AddCapped(c, "NO_DESCRIPTION", "Không có description", Weights.NoDescription, "FACT", !s.HasDescription);

        AddCapped(c, "DESCRIPTION_REWRITTEN",
            $"Description bị sửa {s.DescriptionEditsByHuman} lần bởi người (bot sửa thêm {s.DescriptionEditsByBot} lần)",
            s.DescriptionEditsByHuman * Weights.HumanDescriptionEdit, "FACT", s.DescriptionEditsByHuman > 0);

        // ---------------- Group 5: multi-problem ----------------
        AddCapped(c, "MULTI_PROBLEM_LANGUAGE",
            s.MultiProblemMarkersFound.Count > 0 ? $"Từ khoá: {string.Join(", ", s.MultiProblemMarkersFound)}" : "",
            s.MultiProblemMarkersFound.Count * Weights.MultiProblemMarker,
            "HEURISTIC", s.MultiProblemMarkersFound.Count > 0);

        AddCapped(c, "ENUMERATED_ITEMS", $"{s.NumberedItemsInDescription} mục đánh số trong description (không phải template)",
            Math.Min((s.NumberedItemsInDescription - 1) * Weights.NumberedItemBeyondFirst, Weights.CapNumberedItems),
            "HEURISTIC", s.NumberedItemsInDescription > 1);

        AddCapped(c, "MULTI_COMPONENT", $"{issue.Components.Count} component trên cùng 1 ticket: {string.Join(", ", issue.Components)}",
            (issue.Components.Count - 1) * Weights.MultiComponent, "FACT", issue.Components.Count > 1);

        // ---------------- Group 6: sensitivity ----------------
        AddCapped(c, "SENSITIVE_DATA", $"Phát hiện {string.Join(", ", s.SecretKindsFound)} trong text (đã mask trong báo cáo)",
            Weights.SecretInText, "FACT", s.ContainsSecret);

        // ---------------- Group 7: triage chưa kết luận ----------------
        AddCapped(c, "MULTI_ORGANIZATION",
            $"{s.OrganizationCount} Organizations trên cùng 1 ticket: {Txt.Md(issue.Organizations.Display ?? "")}",
            Weights.MultiOrganization, "FACT", s.MultiOrganization);

        AddCapped(c, "REQUEST_TYPE_CONTRADICTS_TYPE",
            $"Customer Request Type = \"{Txt.Md(issue.CustomerRequestType.Display ?? "")}\" nhưng Issue Type = {issue.IssueType}",
            Weights.RequestTypeContradictsIssueType, "FACT", s.RequestTypeContradictsIssueType);

        AddCapped(c, "BUG_FLAG_UNCERTAIN",
            $"\"Đây là lỗi phần mềm?\" = \"{Txt.Md(issue.IsSoftwareBug.Display ?? "")}\" — triage chưa kết luận được",
            Weights.BugFlagUncertain, "FACT", s.BugFlagUncertain);

        AddCapped(c, "CANNOT_REPRODUCE",
            "\"Bạn tái lập lại được lỗi?\" = Không — không tái lập được thì không thể xác minh nguyên nhân",
            Weights.CannotReproduce, "FACT", s.CannotReproduce);

        AddCapped(c, "TRIAGE_FIELDS_MISSING",
            "Thiếu giá trị ở trường phân loại lỗi/tái lập", Weights.TriageFieldsMissing, "FACT", s.TriageFieldsMissing);

        // Only an unmapped pair counts. A Vietnamese customer-facing label for the same state
        // ("Giải quyết xong" vs "Resolved") is a vocabulary difference, not a divergence, and
        // scoring it would have fired on most of the dataset for no reason.
        AddCapped(c, "PORTAL_STATUS_UNMAPPED",
            $"Trạng thái portal (\"{Txt.Md(issue.PortalStatus ?? "")}\") không khớp và không tra được trong bảng alias của \"{Txt.Md(issue.Status)}\"",
            Weights.PortalStatusDisagrees, "HEURISTIC", s.PortalStatusDisagrees);

        AddCapped(c, "NO_CONCLUSION_STATED",
            $"{s.Steps.Count} comment của người nhưng không comment nào báo kết quả kiểm tra",
            Weights.NoConclusionEverStated, "HEURISTIC", s.NoConclusionEverStated);

        AddCapped(c, "UNEXPLAINED_OUTCOME_ENDING",
            "Case kết thúc bằng câu báo xong mà trước đó không có bước nào nêu kết quả kiểm tra",
            Weights.UnexplainedOutcomeEnding, "HEURISTIC", s.EndsWithUnexplainedOutcome);

        s.Score = Math.Round(c.Sum(x => x.Points), 2);
    }

    private static void AddCapped(List<ScoreContribution> list, string signal, string detail,
        double points, string kind, bool condition)
    {
        if (!condition || points <= 0) return;
        list.Add(new ScoreContribution(signal, detail, Math.Round(points, 2), kind));
    }
}
