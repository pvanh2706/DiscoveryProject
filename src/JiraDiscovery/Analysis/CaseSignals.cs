namespace JiraDiscovery.Analysis;

/// <summary>
/// Evidence strength for any statement this tool makes about a case.
/// Deliberately ordinal labels rather than a numeric confidence — a number like 0.82 implies a
/// calibration this tool does not have, and invites the reader to trust it more than the evidence warrants.
/// </summary>
public enum Evidence
{
    /// <summary>Contradicted by the data.</summary>
    Invalidated,
    /// <summary>A guess consistent with the data but with no direct support.</summary>
    Speculative,
    /// <summary>Indirect support (keyword match, ordering, correlation).</summary>
    Plausible,
    /// <summary>Directly supported by a structured field or an explicit statement.</summary>
    Supported,
    /// <summary>Supported and cross-confirmed by an independent second source.</summary>
    Verified
}

/// <summary>
/// The per-case signal set.
///
/// FACT fields are counted straight from structured data (changelog items, comment records,
/// attachment records). HEURISTIC fields come from keyword matching over free text and are
/// named so in the reports. Nothing here is an LLM judgement — the whole extractor is deterministic
/// and re-runnable, so a reviewer can disagree with a weight and recompute.
/// </summary>
public sealed class CaseSignals
{
    public required string Key { get; init; }

    // ---------- FACT: volume ----------
    public int CommentCount { get; set; }
    public int HumanCommentCount { get; set; }
    public int BoilerplateCommentCount { get; set; }
    public int HistoryCount { get; set; }
    public int HumanHistoryCount { get; set; }
    public int BotHistoryCount { get; set; }
    public int AttachmentCount { get; set; }
    public int ImageAttachmentCount { get; set; }
    public int EmbeddedImageRefCount { get; set; }
    public int LinkCount { get; set; }
    public int CloneLinkCount { get; set; }
    public int HierarchyLinkCount { get; set; }

    // ---------- FACT: people ----------
    public HashSet<string> IndividualParticipants { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> TeamAccountsInvolved { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int ParticipantCount => IndividualParticipants.Count;

    // ---------- FACT: lifecycle churn ----------
    public int RealStatusTransitions { get; set; }
    public int SelfStatusTransitions { get; set; }
    public int EscalationEvents { get; set; }
    public int DeEscalationEvents { get; set; }   // Escalated to L3 -> back to support = bounce-back
    public int ReopenEvents { get; set; }
    public int AssigneeChanges { get; set; }
    public int TechnicalOwnerChanges { get; set; }
    public int ComponentChanges { get; set; }
    public int IssueTypeChanges { get; set; }
    public int PriorityChanges { get; set; }
    public int SiteChanges { get; set; }
    public int OrganizationChanges { get; set; }
    public int VersionChanges { get; set; }
    public int DescriptionEditsByHuman { get; set; }
    public int DescriptionEditsByBot { get; set; }
    public int WaitingCustomerEpisodes { get; set; }
    public TimeSpan WaitingCustomerTotal { get; set; }
    public int CallEvents { get; set; }

    // ---------- FACT: knowledge presence ----------
    public bool HasDescription { get; set; }
    public int DescriptionLength { get; set; }
    public bool HasResolutionField { get; set; }
    public bool HasResolutionDate { get; set; }
    public TimeSpan? TimeToResolution { get; set; }
    public bool AnyCommentHasVisibilityInfo { get; set; }

    // ---------- HEURISTIC: content ----------
    public bool HasRootCauseLanguage { get; set; }
    public IReadOnlyList<string> RootCauseTermsFound { get; set; } = [];
    public bool HasOutcomeOnlyClosure { get; set; }
    public string? OutcomeOnlyQuote { get; set; }
    public IReadOnlyList<string> InvestigationStepsInferred { get; set; } = [];
    public IReadOnlyList<string> ResolutionTypesInferred { get; set; } = [];
    public int MentionHandoffCount { get; set; }
    public IReadOnlyList<string> MultiProblemMarkersFound { get; set; } = [];
    public int NumberedItemsInDescription { get; set; }
    public bool DescriptionIsTemplate { get; set; }
    public bool WaitingCustomerLanguage { get; set; }
    public bool WorkaroundBeforeTechnical { get; set; }

    // ---------- FACT: service-desk triage fields (from `fields`, second export) ----------
    public int OrganizationCount { get; set; }
    public bool MultiOrganization { get; set; }
    public bool BugFlagUncertain { get; set; }
    public bool BugFlagSaysNotSoftware { get; set; }
    public bool CannotReproduce { get; set; }
    public bool TriageFieldsMissing { get; set; }
    public bool PortalStatusDisagrees { get; set; }
    public bool RequestTypeContradictsIssueType { get; set; }

    // ---------- HEURISTIC: reconstructed narrative ----------
    public IReadOnlyList<NarrativeStep> Steps { get; set; } = [];
    public int UnclassifiedCommentCount { get; set; }
    public bool EndsWithUnexplainedOutcome { get; set; }
    public bool NoConclusionEverStated { get; set; }

    // ---------- SECURITY ----------
    public IReadOnlyList<string> SecretKindsFound { get; set; } = [];
    public bool ContainsSecret => SecretKindsFound.Count > 0;

    // ---------- DERIVED conditions ----------
    public bool IsEscalatedUnresolved { get; set; }
    public bool ResolvedWithoutRootCause { get; set; }
    public bool ResolvedFastWithThinTrail { get; set; }
    public bool KnowledgeOnlyInImages { get; set; }
    public bool NoCommentsAtAll { get; set; }

    // ---------- SCORING output ----------
    public double Score { get; set; }
    public List<ScoreContribution> Contributions { get; } = [];
}

/// <param name="Signal">Machine-readable signal name.</param>
/// <param name="Detail">Human-readable evidence, already redacted.</param>
/// <param name="Points">Weighted points added to the case score.</param>
/// <param name="Kind">FACT (counted from structured data) or HEURISTIC (keyword/text inference).</param>
public sealed record ScoreContribution(string Signal, string Detail, double Points, string Kind);
