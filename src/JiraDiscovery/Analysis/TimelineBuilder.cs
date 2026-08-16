using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Analysis;

public sealed record TimelineEvent(
    DateTimeOffset When,
    string Kind,
    string Actor,
    string Detail,
    bool ByBot);

/// <summary>
/// Reconstructs a readable handling history from created + comments + changelog + attachments.
///
/// The hard part is noise. In this dataset a single issue averages 26 changelog entries, and the
/// automation account "$SystemAuto" produces the majority of them — including 391 status
/// "changes" whose from and to values are identical. Rendering those verbatim buries the six or
/// seven events that actually explain how the case was handled, so they are filtered here and the
/// suppressed count is reported instead of silently dropped.
/// </summary>
public static class TimelineBuilder
{
    public sealed record Result(IReadOnlyList<TimelineEvent> Events, int SuppressedNoiseEvents);

    public static Result Build(IssueRecord issue)
    {
        var events = new List<TimelineEvent>();
        var suppressed = 0;

        if (issue.Created is { } created)
            events.Add(new TimelineEvent(created, "CREATED", Display(issue.Reporter),
                $"Ticket được tạo — type={issue.IssueType}, priority={issue.Priority ?? "?"}", issue.Reporter.IsBot));

        // ---- comments ----
        foreach (var c in issue.Comments)
        {
            if (c.Created is not { } when) continue;
            var images = Txt.EmbeddedImages(c.Body);
            var mentions = Txt.Mentions(c.Body);
            var prose = Txt.StripMarkup(c.Body);

            var tags = new List<string>();
            if (images.Count > 0) tags.Add($"{images.Count} ảnh nhúng");
            if (mentions.Count > 0) tags.Add($"@{string.Join(", @", mentions)}");
            if (Txt.ContainsAny(c.Body, Vocab.BoilerplateMarkers)) tags.Add("MẪU TỰ ĐỘNG");

            var suffix = tags.Count > 0 ? $"  _[{string.Join("; ", tags)}]_" : "";
            var body = prose.Length == 0 ? "(chỉ có ảnh, không có chữ)" : Txt.Quote(c.Body, 260);

            events.Add(new TimelineEvent(when, "COMMENT", Display(c.Author), body + suffix, c.Author.IsBot));
        }

        // ---- attachments ----
        foreach (var a in issue.Attachments)
        {
            if (a.Created is not { } when) continue;
            events.Add(new TimelineEvent(when, "ATTACHMENT", Display(a.Author),
                $"{Txt.Md(a.Filename)} ({a.MimeType}, {a.Size / 1024} KB)", a.Author.IsBot));
        }

        // ---- changelog ----
        foreach (var h in issue.Histories)
        {
            if (h.Created is not { } when) continue;

            foreach (var item in h.Items)
            {
                if (Vocab.NoiseChangelogFields.Contains(item.Field)) { suppressed++; continue; }

                // A "change" whose before and after are identical carries no information, whoever
                // wrote it. The automation accounts produce hundreds of these.
                if (item.IsNoOp) { suppressed++; continue; }

                // Bot re-writing description on every inbound message.
                if (item.Field == "description" && h.Author.IsBot) { suppressed++; continue; }
                if (item.Field is "summary" or "duedate" && h.Author.IsBot) { suppressed++; continue; }

                var ev = MapChange(when, h.Author, item);
                if (ev is null) { suppressed++; continue; }
                events.Add(ev);
            }
        }

        // ---- resolution ----
        if (issue.ResolutionDate is { } rd)
            events.Add(new TimelineEvent(rd, "RESOLVED", "(hệ thống)",
                $"resolution = {issue.Resolution ?? "?"}", false));

        return new Result(
            events.OrderBy(e => e.When).ThenBy(e => e.Kind, StringComparer.Ordinal).ToList(),
            suppressed);
    }

    private static TimelineEvent? MapChange(DateTimeOffset when, ActorRef author, ChangeItem item)
    {
        var actor = Display(author);
        var bot = author.IsBot;

        string? kind = null;
        string detail;

        switch (item.Field)
        {
            case "status":
                kind = "STATUS";
                detail = $"{item.FromText ?? "?"} → **{item.ToText ?? "?"}**";
                break;

            case "assignee":
                kind = "ASSIGNEE";
                detail = $"{item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case "issuetype":
                kind = "ISSUETYPE";
                detail = $"{item.FromText} → **{item.ToText}**  ⚠ phân loại case thay đổi giữa chừng";
                break;

            case "Component":
                kind = "COMPONENT";
                detail = $"{item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case "priority":
                kind = "PRIORITY";
                detail = $"{item.FromText} → {item.ToText}";
                break;

            case "resolution":
                kind = "RESOLUTION";
                detail = $"{item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case "Attachment":
                kind = "ATTACHMENT_CL";
                detail = Txt.Md(item.ToText ?? item.FromText ?? "(?)");
                break;

            case "Link":
                kind = "LINK";
                detail = Txt.Quote(item.ToText ?? item.FromText, 160);
                break;

            case "description":
                kind = "DESCRIPTION_EDIT";
                detail = $"description được sửa (độ dài {item.FromText?.Length ?? 0} → {item.ToText?.Length ?? 0} ký tự)";
                break;

            case Vocab.ChTechnicalOwner:
                kind = "TECH_OWNER";
                detail = $"{item.FromText ?? "(trống)"} → **{item.ToText ?? "(trống)"}**";
                break;

            case Vocab.ChEscalations:
                kind = "ESCALATION";
                detail = $"→ {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChWaitingCustomerReason:
                kind = "WAITING_REASON";
                detail = Txt.Quote(item.ToText, 200);
                break;

            case Vocab.ChIsSoftwareBug:
                kind = "FLAG_IS_BUG";
                detail = $"\"Đây là lỗi phần mềm?\" = {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChCanReproduce:
                kind = "FLAG_REPRO";
                detail = $"\"Bạn tái lập lại được lỗi?\" = {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChCustomerRequestType:
                kind = "REQUEST_TYPE";
                detail = $"{item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChOrganizations:
                kind = "ORGANIZATION";
                detail = $"{item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChSite:
                kind = "SITE";
                detail = $"{item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChVersion:
                kind = "VERSION";
                detail = $"{item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChUrgency:
            case Vocab.ChImpact:
            case Vocab.ChDifficulty:
                kind = "SEVERITY_FIELD";
                detail = $"{item.Field}: {item.FromText ?? "(trống)"} → {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChCallRecordUrl:
                kind = "PHONE_CALL";
                detail = "có bản ghi cuộc gọi tổng đài (URL đã ẩn) — evidence nằm ngoài Jira";
                break;

            case Vocab.ChIntakeChannel:
                kind = "INTAKE";
                detail = $"kênh tiếp nhận: {item.ToText ?? "(trống)"}";
                break;

            case Vocab.ChCancelReason:
                kind = "CANCEL_REASON";
                detail = Txt.Quote(item.ToText, 200);
                break;

            case Vocab.ChClarifyRequest:
            case Vocab.ChHasGuide:
                kind = "TRIAGE_FLAG";
                detail = $"{item.Field}: {item.ToText ?? "(trống)"}";
                break;

            default:
                return null; // unmapped field -> counted as suppressed noise
        }

        return new TimelineEvent(when, kind, actor, detail, bot);
    }

    private static string Display(ActorRef a) =>
        a.IsBot ? $"{a.DisplayName} (bot)" : a.DisplayName;
}
