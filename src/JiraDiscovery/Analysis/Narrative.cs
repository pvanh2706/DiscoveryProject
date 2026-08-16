using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Analysis;

/// <summary>
/// One move in the handling story: who did what, when, and the words it is based on.
/// </summary>
/// <param name="Order">1-based position in the human conversation.</param>
/// <param name="IntentCode">Machine code (ASK_CUSTOMER, REPORT_CHECK, HANDOFF, …).</param>
/// <param name="IntentLabel">Vietnamese label for the report.</param>
/// <param name="Quote">Already-masked excerpt supporting the classification.</param>
/// <param name="Level">
/// Always <see cref="Evidence.Plausible"/> at best: the classifier reads words, not meaning.
/// A comment saying "đã báo khách" is evidence someone typed that phrase, not proof the case is solved.
/// </param>
public sealed record NarrativeStep(
    int Order,
    DateTimeOffset? When,
    string Actor,
    string IntentCode,
    string IntentLabel,
    string Quote,
    bool ImageOnly,
    IReadOnlyList<string> MentionsHandedTo,
    Evidence Level);

/// <summary>
/// Rebuilds the handling story from human comments.
///
/// The previous version of this tool only reported "the words 'kiểm tra' appear somewhere in this
/// case". That is nearly useless for judging whether knowledge was captured. This version keeps the
/// sequence, the actor and the timestamp, so a reader can see the shape of the work: who asked whom
/// for what, when the case changed hands, and whether anything was ever concluded.
///
/// It remains keyword-driven and therefore fallible — every step it produces is labelled INFERENCE.
/// </summary>
public static class Narrative
{
    public static IReadOnlyList<NarrativeStep> Build(IssueRecord issue)
    {
        var steps = new List<NarrativeStep>();
        var order = 0;

        foreach (var c in issue.HumanComments)
        {
            order++;
            var prose = Txt.StripMarkup(c.Body);
            var imageOnly = prose.Length < 15 && Txt.EmbeddedImages(c.Body).Count > 0;

            var (code, label) = Classify(c.Body, imageOnly);

            steps.Add(new NarrativeStep(
                Order: order,
                When: c.Created,
                Actor: c.Author.DisplayName,
                IntentCode: code,
                IntentLabel: label,
                Quote: imageOnly ? "(chỉ có ảnh, không có chữ)" : Txt.Quote(c.Body, 260),
                ImageOnly: imageOnly,
                MentionsHandedTo: Txt.Mentions(c.Body),
                Level: Evidence.Plausible));
        }

        return steps;
    }

    private static (string Code, string Label) Classify(string body, bool imageOnly)
    {
        if (imageOnly) return ("IMAGE_ONLY", "Chỉ gửi ảnh, không có chữ");

        foreach (var (code, label, terms) in Vocab.CommentIntents)
            if (Txt.ContainsAny(body, terms)) return (code, label);

        return ("UNCLASSIFIED", "Không phân loại được ý định");
    }

    /// <summary>
    /// Steps that describe investigating rather than answering. Used for section "Investigation
    /// reconstructed" — deliberately excludes OUTCOME and TEMPLATE, which are announcements.
    /// </summary>
    public static IReadOnlyList<NarrativeStep> InvestigationSteps(IReadOnlyList<NarrativeStep> all) =>
        all.Where(s => s.IntentCode is "ASK_CUSTOMER" or "REPORT_CHECK" or "VENDOR" or "PHONE" or "HANDOFF")
           .ToList();

    /// <summary>Steps that describe delivering an answer or closing the case.</summary>
    public static IReadOnlyList<NarrativeStep> ResolutionSteps(IReadOnlyList<NarrativeStep> all) =>
        all.Where(s => s.IntentCode is "OUTCOME" or "GUIDANCE")
           .ToList();

    /// <summary>
    /// True when the case ends on an announcement with no preceding explanation step —
    /// the "đã xử lý xong" pattern the product idea was born from.
    /// </summary>
    public static bool EndsWithUnexplainedOutcome(IReadOnlyList<NarrativeStep> all)
    {
        var last = all.LastOrDefault();
        if (last is null || last.IntentCode != "OUTCOME") return false;
        return !all.Any(s => s.IntentCode == "REPORT_CHECK");
    }
}
