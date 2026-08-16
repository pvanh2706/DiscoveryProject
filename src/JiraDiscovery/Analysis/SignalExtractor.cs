using JiraDiscovery.Model;
using JiraDiscovery.Util;

namespace JiraDiscovery.Analysis;

/// <summary>
/// Turns one <see cref="IssueRecord"/> into a <see cref="CaseSignals"/>.
/// Pure and deterministic — same input always yields the same signals, so any number in the
/// reports can be re-derived by a reviewer who disagrees with it.
/// </summary>
public static class SignalExtractor
{
    public static CaseSignals Extract(IssueRecord issue)
    {
        var s = new CaseSignals { Key = issue.Key };

        ExtractVolume(issue, s);
        ExtractPeople(issue, s);
        ExtractChangelog(issue, s);
        ExtractContent(issue, s);
        ExtractTriageFields(issue, s);
        ExtractNarrative(issue, s);
        ExtractDerived(issue, s);

        return s;
    }

    /// <summary>
    /// The service-desk triage fields that the second export finally carries.
    /// Read from <c>fields</c> only — changelog is history, not current state.
    /// </summary>
    private static void ExtractTriageFields(IssueRecord issue, CaseSignals s)
    {
        s.OrganizationCount = issue.Organizations.Values.Count;
        s.MultiOrganization = s.OrganizationCount > 1;

        s.BugFlagUncertain = issue.IsSoftwareBug.HasValue &&
            Txt.ContainsAny(issue.IsSoftwareBug.Display, Vocab.UncertainBugFlagValues);

        // "Không phải lỗi phần mềm" is a conclusion; "Không chắc chắn lắm" is not.
        s.BugFlagSaysNotSoftware = issue.IsSoftwareBug.HasValue &&
            Txt.ContainsAny(issue.IsSoftwareBug.Display, ["không phải lỗi"]);

        s.CannotReproduce = issue.CanReproduce.HasValue &&
            Txt.Normalize(issue.CanReproduce.Display).Trim() == "khong";

        s.TriageFieldsMissing = !issue.IsSoftwareBug.HasValue || !issue.CanReproduce.HasValue;

        s.PortalStatusDisagrees = issue.PortalStatusDisagrees;

        // A request type of "hỗ trợ thao tác / giải đáp thắc mắc" on an issue typed Incident (or the
        // reverse) means intake and engineering disagree about what kind of case this is.
        if (issue.CustomerRequestType.HasValue)
        {
            var rt = Txt.Normalize(issue.CustomerRequestType.Display);
            var isHowToRequest = rt.Contains("ho tro thao tac") || rt.Contains("giai dap");
            var isBugRequest = rt.Contains("loi phan mem") || rt.Contains("su co");
            var typedAsBug = issue.IssueType is "Incident" or "Leakage";

            s.RequestTypeContradictsIssueType = (isHowToRequest && typedAsBug) || (isBugRequest && !typedAsBug);
        }
    }

    private static void ExtractNarrative(IssueRecord issue, CaseSignals s)
    {
        s.Steps = Narrative.Build(issue);
        s.UnclassifiedCommentCount = s.Steps.Count(x => x.IntentCode == "UNCLASSIFIED");
        s.EndsWithUnexplainedOutcome = Narrative.EndsWithUnexplainedOutcome(s.Steps);
        s.NoConclusionEverStated = s.Steps.Count > 0 && s.Steps.All(x => x.IntentCode != "REPORT_CHECK");
    }

    // ------------------------------------------------------------------
    private static void ExtractVolume(IssueRecord issue, CaseSignals s)
    {
        s.CommentCount = issue.Comments.Count;
        s.HistoryCount = issue.Histories.Count;
        s.AttachmentCount = issue.Attachments.Count;
        s.ImageAttachmentCount = issue.Attachments.Count(a => a.IsImage);
        s.LinkCount = issue.Links.Count;
        s.CloneLinkCount = issue.Links.Count(l => l.TypeName.Contains("Clone", StringComparison.OrdinalIgnoreCase));
        s.HierarchyLinkCount = issue.Links.Count(l => l.TypeName.Contains("Hierarchy", StringComparison.OrdinalIgnoreCase));

        s.HasDescription = !string.IsNullOrWhiteSpace(issue.Description);
        s.DescriptionLength = issue.Description?.Length ?? 0;
        s.HasResolutionField = issue.Resolution is not null;
        s.HasResolutionDate = issue.ResolutionDate is not null;
        s.TimeToResolution = issue.TimeToResolution;
        s.NoCommentsAtAll = issue.Comments.Count == 0;

        s.AnyCommentHasVisibilityInfo = issue.Comments.Any(c => c.HasVisibilityInfo);

        var embedded = Txt.EmbeddedImages(issue.Description).ToList();
        foreach (var c in issue.Comments) embedded.AddRange(Txt.EmbeddedImages(c.Body));
        s.EmbeddedImageRefCount = embedded.Distinct(StringComparer.OrdinalIgnoreCase).Count();

        s.BoilerplateCommentCount = issue.Comments.Count(c => Txt.ContainsAny(c.Body, Vocab.BoilerplateMarkers));
        s.HumanCommentCount = issue.Comments.Count(c => !c.Author.IsBot);
    }

    // ------------------------------------------------------------------
    private static void ExtractPeople(IssueRecord issue, CaseSignals s)
    {
        void Add(ActorRef? a)
        {
            if (a is null || a == ActorRef.Unknown || string.IsNullOrEmpty(a.DisplayName)) return;
            if (a.IsBot) return;
            if (a.IsTeamAccount) { s.TeamAccountsInvolved.Add(a.DisplayName); return; }
            s.IndividualParticipants.Add(a.DisplayName);
        }

        Add(issue.Reporter);
        Add(issue.Assignee);
        Add(issue.Creator);
        Add(issue.TechnicalOwner);
        foreach (var c in issue.Comments) Add(c.Author);
        foreach (var a in issue.Attachments) Add(a.Author);
        foreach (var h in issue.Histories) Add(h.Author);
    }

    // ------------------------------------------------------------------
    private static void ExtractChangelog(IssueRecord issue, CaseSignals s)
    {
        DateTimeOffset? waitingSince = null;
        var waitingTotal = TimeSpan.Zero;

        foreach (var h in issue.Histories)
        {
            var byBot = h.Author.IsBot;

            foreach (var item in h.Items)
            {
                switch (item.Field)
                {
                    case "status":
                        if (item.IsNoOp) { s.SelfStatusTransitions++; break; }
                        s.RealStatusTransitions++;

                        var from = item.FromText ?? "";
                        var to = item.ToText ?? "";

                        if (to.Equals(Vocab.StatusEscalatedL3, StringComparison.OrdinalIgnoreCase))
                            s.EscalationEvents++;

                        if (from.Equals(Vocab.StatusEscalatedL3, StringComparison.OrdinalIgnoreCase) &&
                            to.Equals(Vocab.StatusWaitingSupport, StringComparison.OrdinalIgnoreCase))
                            s.DeEscalationEvents++;

                        if (Vocab.TerminalStatuses.Contains(from) && !Vocab.TerminalStatuses.Contains(to))
                            s.ReopenEvents++;

                        if (Vocab.IsWaitingCustomer(to))
                        {
                            s.WaitingCustomerEpisodes++;
                            waitingSince = h.Created;
                        }
                        else if (Vocab.IsWaitingCustomer(from) && waitingSince is { } since && h.Created is { } now)
                        {
                            waitingTotal += now - since;
                            waitingSince = null;
                        }
                        break;

                    case "assignee":
                        if (!item.IsNoOp) s.AssigneeChanges++;
                        break;

                    case "Component":
                        if (!item.IsNoOp) s.ComponentChanges++;
                        break;

                    case "issuetype":
                        if (!item.IsNoOp) s.IssueTypeChanges++;
                        break;

                    case "priority":
                        if (!item.IsNoOp) s.PriorityChanges++;
                        break;

                    case "description":
                        if (byBot) s.DescriptionEditsByBot++; else s.DescriptionEditsByHuman++;
                        break;

                    case Vocab.ChTechnicalOwner:
                        if (!item.IsNoOp) s.TechnicalOwnerChanges++;
                        break;

                    case Vocab.ChEscalations:
                        // Separate custom field that also records escalation, independent of `status`.
                        if (!string.IsNullOrWhiteSpace(item.ToText)) s.EscalationEvents++;
                        break;

                    case Vocab.ChSite:
                        if (!item.IsNoOp) s.SiteChanges++;
                        break;

                    case Vocab.ChOrganizations:
                        if (!item.IsNoOp) s.OrganizationChanges++;
                        break;

                    case Vocab.ChVersion:
                        if (!item.IsNoOp) s.VersionChanges++;
                        break;

                    case Vocab.ChCallRecordUrl:
                        s.CallEvents++;
                        break;
                }
            }

            if (byBot) s.BotHistoryCount++; else s.HumanHistoryCount++;
        }

        // Still waiting at export time — count the open episode up to `updated`.
        if (waitingSince is { } stillSince && issue.Updated is { } upd && upd > stillSince)
            waitingTotal += upd - stillSince;

        s.WaitingCustomerTotal = waitingTotal;
    }

    // ------------------------------------------------------------------
    private static void ExtractContent(IssueRecord issue, CaseSignals s)
    {
        var allText = string.Join("\n", new[] { issue.Description ?? "" }
            .Concat(issue.Comments.Select(c => c.Body)));

        // --- Root cause language (HEURISTIC) ---
        s.RootCauseTermsFound = Txt.MatchingTerms(allText, Vocab.RootCauseMarkers);
        s.HasRootCauseLanguage = s.RootCauseTermsFound.Count > 0;

        // --- Investigation steps (HEURISTIC) ---
        s.InvestigationStepsInferred = Vocab.InvestigationPatterns
            .Where(p => Txt.ContainsAny(allText, p.Terms))
            .Select(p => p.Label)
            .ToList();

        // --- Resolution types (HEURISTIC) ---
        s.ResolutionTypesInferred = Vocab.ResolutionPatterns
            .Where(p => Txt.ContainsAny(allText, p.Terms))
            .Select(p => p.Label)
            .ToList();

        // --- Handoff via @mention (HEURISTIC: mentions are how work is passed here) ---
        s.MentionHandoffCount = issue.Comments.Sum(c => Txt.Mentions(c.Body).Count);

        // --- Multi-problem markers (HEURISTIC) ---
        s.DescriptionIsTemplate = Txt.ContainsAny(issue.Description, Vocab.BoilerplateMarkers);
        s.NumberedItemsInDescription = s.DescriptionIsTemplate ? 0 : Txt.NumberedItemCount(issue.Description);
        s.MultiProblemMarkersFound = Txt.MatchingTerms(allText, Vocab.MultiProblemMarkers);

        // --- Waiting-for-customer language (HEURISTIC) ---
        s.WaitingCustomerLanguage = Txt.ContainsAny(allText, Vocab.WaitingCustomerMarkers);

        // --- Closing comment that announces an outcome without explaining it (HEURISTIC) ---
        var lastHuman = issue.Comments.LastOrDefault(c => !c.Author.IsBot);
        if (lastHuman is not null)
        {
            var stripped = Txt.StripMarkup(lastHuman.Body);
            var isOutcomeWord = Txt.ContainsAny(lastHuman.Body, Vocab.OutcomeOnlyMarkers);
            var isThin = stripped.Length < 160;
            var hasCause = Txt.ContainsAny(lastHuman.Body, Vocab.RootCauseMarkers);

            if (isOutcomeWord && isThin && !hasCause)
            {
                s.HasOutcomeOnlyClosure = true;
                s.OutcomeOnlyQuote = Txt.Quote(lastHuman.Body, 180);
            }
        }

        // --- Support workaround before technical involvement (HEURISTIC) ---
        // True when a guidance/workaround phrase appears in an early comment while the case
        // later escalates to L3 — i.e. the customer got an answer before the cause was known.
        var earlyGuidance = issue.Comments
            .Take(2)
            .Any(c => Txt.ContainsAny(c.Body, Vocab.ResolutionPatterns.First(p => p.Label == "USER_GUIDANCE").Terms)
                   || Txt.ContainsAny(c.Body, Vocab.ResolutionPatterns.First(p => p.Label == "WORKAROUND").Terms));
        s.WorkaroundBeforeTechnical = earlyGuidance && s.EscalationEvents > 0;

        // --- Secrets (FACT: regex hit on raw text; value never echoed) ---
        s.SecretKindsFound = Redactor.SecretKinds(allText);
    }

    // ------------------------------------------------------------------
    private static void ExtractDerived(IssueRecord issue, CaseSignals s)
    {
        s.IsEscalatedUnresolved =
            issue.Status.Equals(Vocab.StatusEscalatedL3, StringComparison.OrdinalIgnoreCase) &&
            issue.Resolution is null;

        s.ResolvedWithoutRootCause = s.HasResolutionField && !s.HasRootCauseLanguage;

        s.ResolvedFastWithThinTrail =
            s.HasResolutionField &&
            s.TimeToResolution is { TotalHours: < 4 } &&
            s.HumanCommentCount <= 2;

        // Every human comment is image-only or near-empty prose, yet screenshots exist.
        var proseComments = issue.Comments.Count(c =>
            !c.Author.IsBot && Txt.StripMarkup(c.Body).Length >= 40);
        s.KnowledgeOnlyInImages = s.EmbeddedImageRefCount > 0 && proseComments == 0;
    }
}
