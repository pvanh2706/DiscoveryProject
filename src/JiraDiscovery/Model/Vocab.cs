namespace JiraDiscovery.Model;

/// <summary>
/// Field names and keyword sets observed in THIS dataset (ezCloud Jira, project ES).
///
/// Two important facts drove this file:
///  1. The custom fields the brief asked about are mostly NOT in <c>fields</c>. The export carries
///     only <c>customfield_11815</c>. Every other custom field (Organizations, Customer Request Type,
///     "Đây là lỗi phần mềm?", "Bạn tái lập lại được lỗi?", Version, ...) appears ONLY inside
///     <c>changelog</c>, addressed by its Vietnamese display name.
///  2. Changelog field names are therefore matched by localised display name, not by customfield id.
/// </summary>
public static class Vocab
{
    // ---- The one custom field actually present in `fields` ----
    public const string CfTechnicalOwner = "customfield_11815"; // Kỹ thuật phụ trách

    // ---- Custom fields the brief named, and where they actually live ----
    public const string CfVersionInUse = "customfield_12313";      // Version đang sử dụng
    public const string CfOrganizations = "customfield_10710";     // Organizations
    public const string CfCustomerRequestType = "customfield_10410"; // Customer Request Type
    public const string CfIsSoftwareBug = "customfield_13811";     // Đây là lỗi phần mềm?
    public const string CfCanReproduce = "customfield_13812";      // Bạn tái lập lại được lỗi?

    public static readonly string[] BriefRequestedCustomFields =
    [
        CfTechnicalOwner, CfVersionInUse, CfOrganizations,
        CfCustomerRequestType, CfIsSoftwareBug, CfCanReproduce
    ];

    // ---- Changelog field display names (exact strings seen in the data) ----
    public const string ChTechnicalOwner = "Kỹ thuật phụ trách";
    public const string ChEscalations = "Escalations";
    public const string ChOrganizations = "Organizations";
    public const string ChSite = "Cơ sở (Site)";
    public const string ChIsSoftwareBug = "Đây là lỗi phần mềm?";
    public const string ChCanReproduce = "Bạn tái lập lại được lỗi?";
    public const string ChCustomerRequestType = "Customer Request Type";
    public const string ChWaitingCustomerReason = "Lý do chuyển trạng thái chờ khách";
    public const string ChClarifyRequest = "Làm rõ yêu cầu?";
    public const string ChHasGuide = "Đã có hướng dẫn chưa?";
    public const string ChVersion = "Version";
    public const string ChCustomerName = "Tên khách hàng";
    public const string ChRequestCategory = "Phân loại yêu cầu";
    public const string ChUrgency = "URGENCY (Mức độ nguy cấp)";
    public const string ChImpact = "IMPACT (Mức độ nghiêm trọng)";
    public const string ChDifficulty = "Mức độ khó của issue";
    public const string ChIntakeChannel = "Phương thức tiếp nhận";
    public const string ChCancelReason = "Lý do huỷ Issue";
    public const string ChFoundBy = "Found by";
    public const string ChIssueCategory = "Issue Category";
    public const string ChCallRecordUrl = "C247RecordURL";
    public const string ChCallDuration = "C247CallDuration";
    public const string ChCallEndTime = "C247CallEndTime";

    /// <summary>
    /// Changelog fields that carry no meaning for understanding how a case was handled.
    /// These are automation bookkeeping and would otherwise dominate every timeline.
    /// </summary>
    public static readonly HashSet<string> NoiseChangelogFields = new(StringComparer.Ordinal)
    {
        "LastCommentUser", "Story Points", "ezMessageStatus", "ezMessageUser",
        "WorklogId", "WorklogTimeSpent", "timespent", "timeestimate",
        "Number of remind", "RemoteIssueLink", "Rank"
    };

    // ---- Status semantics for this workflow ----
    public const string StatusEscalatedL3 = "Escalated to L3";
    public const string StatusWaitingSupport = "Waiting for support";
    public const string StatusWaitingCustomer = "Waiting for customer";
    public const string StatusWaitingConfirmation = "Waiting Confirmation";
    public const string StatusResolved = "Resolved";

    /// <summary>Statuses that mean the case was considered finished; a move OUT of one is a reopen.</summary>
    public static readonly HashSet<string> TerminalStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Resolved", "Closed", "Done", "Duplicated", "Canceled", "Cancelled"
    };

    public static bool IsWaitingCustomer(string? status) =>
        status is not null && status.Contains("Waiting for customer", StringComparison.OrdinalIgnoreCase);

    // ================================================================
    //  Keyword sets — Vietnamese support/technical vocabulary.
    //  Everything derived from these is HEURISTIC and must be reported as such.
    // ================================================================

    /// <summary>Phrases that would indicate an explicit causal explanation was written down.</summary>
    public static readonly string[] RootCauseMarkers =
    [
        "nguyên nhân", "root cause", "lỗi do", "do lỗi", "bị lỗi do",
        "vấn đề nằm ở", "gốc rễ", "sở dĩ", "là bởi vì", "lý do là"
    ];

    /// <summary>Announcements of an outcome that carry no explanation of what was done.</summary>
    public static readonly string[] OutcomeOnlyMarkers =
    [
        "đã xử lý", "xử lý xong", "đã xong", "đã fix", "fix xong", "đã hoàn thành",
        "oki", "ok rồi", "okie", "đã báo khách", "đã báo khách sạn", "đã báo sales",
        "đã cập nhật", "done", "đã hỗ trợ xong", "hoàn thành", "đã ok"
    ];

    /// <summary>
    /// Canned/templated text that carries no case-specific knowledge.
    /// Two intake form variants exist ("Mô tả chi tiết lỗi" for faults, "Mô tả yêu cầu" for requests);
    /// missing the second one made template descriptions get classified as real handoff prose.
    /// </summary>
    public static readonly string[] BoilerplateMarkers =
    [
        "kính gửi quý khách",
        "chúng tôi xin chân thành cảm ơn quý khách",
        "mô tả chi tiết lỗi:",
        "mô tả yêu cầu",
        "người báo lỗi, bộ phận báo lỗi",
        "người yêu cầu, bộ phận yêu cầu",
        "trân trọng cảm ơn quý khách"
    ];

    /// <summary>
    /// Customer-portal status labels observed in this dataset, mapped to the internal workflow status
    /// each one corresponds to.
    ///
    /// The portal shows Vietnamese customer-facing wording while the issue carries the English
    /// workflow name. Comparing the two strings directly reports a "divergence" on every
    /// Vietnamese-labelled case — an artefact of language, not a finding. Only a pair that is neither
    /// identical nor a known alias is worth a human look.
    ///
    /// Note the mapping is many-to-one: both "Đang xử lý" and "Đưa lên kỹ thuật" surface as
    /// "Escalated to L3", so the customer cannot tell those two situations apart.
    /// </summary>
    public static readonly Dictionary<string, string> PortalStatusAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Giải quyết xong"] = "Resolved",
        ["Đang xử lý"] = "Escalated to L3",
        ["Đưa lên kỹ thuật"] = "Escalated to L3",
        ["Đợi khách hàng cung cấp thông tin"] = "Waiting for customer",
        ["Đã tiếp nhận yêu cầu"] = "Waiting for support"
    };

    /// <summary>Investigation actions recoverable from free text. Key = label, value = trigger phrases.</summary>
    public static readonly (string Label, string[] Terms)[] InvestigationPatterns =
    [
        ("REMOTE_ACCESS",     ["ultraviewer", "ultra viewer", "teamviewer", "team viewer", "remote vào", "kết nối máy", "truy cập máy"]),
        ("DB_CHECK",          ["database", "truy vấn", "câu query", " query", "bảng dữ liệu", "check db", "kiểm tra db", "trên db"]),
        ("LOG_CHECK",         ["kiểm tra log", "check log", "xem log", "log lỗi", "nhật ký hệ thống", "trace"]),
        ("REPRO_REQUEST",     ["thử lại", "tái hiện", "tái lập", "thao tác lại", "làm lại giúp", "kiểm tra lại giúp"]),
        ("INFO_REQUEST",      ["cho mình xin", "gửi giúp", "cung cấp giúp", "chụp màn hình", "chụp giúp", "quay video", "gửi hình", "cho xin thông tin"]),
        ("CONFIG_INSPECT",    ["kiểm tra cấu hình", "check cấu hình", "kiểm tra cài đặt", "xem cấu hình", "chưa được cấu hình"]),
        ("HANDOFF_TO_TECH",   ["chuyển kỹ thuật", "báo kỹ thuật", "team kỹ thuật", "chuyển team", "nhờ team", "báo anh", "hỗ trợ tiếp"]),
        ("PHONE_CONTACT",     ["gọi điện", "qua đt", "qua điện thoại", "liên hệ khách", "gọi khách", "gọi lại"]),
        ("VENDOR_CHECK",      ["nhà cung cấp", "đối tác", "bên thứ 3", "phía đối tác", "phía easy", "bên partner"])
    ];

    /// <summary>Resolution-type classification. Order matters: first match wins per phrase scan.</summary>
    public static readonly (string Label, string[] Terms)[] ResolutionPatterns =
    [
        ("CODE_FIX",               ["sửa code", "fix code", "hotfix", "deploy", "build lại", "release bản", "patch", "commit", "đẩy bản"]),
        ("UPGRADE",                ["nâng cấp", "update version", "lên bản", "upgrade", "cập nhật phiên bản"]),
        ("DATA_FIX",               ["sửa dữ liệu", "sửa data", "update dữ liệu", "cập nhật lại dữ liệu", "xoá bản ghi", "xóa bản ghi", "chỉnh data", "update db", "sửa lại bản ghi"]),
        ("CONFIG_CHANGE",          ["cấu hình", "config", "cài đặt lại", "mapping", "phân quyền", "bật lại", "tắt đi", "khai báo", "thiết lập", "cập nhật token"]),
        ("RESTART",                ["khởi động lại", "restart", "reboot", "reset service", "bật lại dịch vụ"]),
        ("EXTERNAL_SYSTEM_ACTION", ["nhà cung cấp xử lý", "đối tác xử lý", "phía đối tác đã", "bên easy", "phía easy", "bên thứ 3 xử lý"]),
        ("WORKAROUND",             ["tạm thời", "workaround", "cách tạm", "trước mắt", "giải pháp tạm"]),
        ("USER_GUIDANCE",          ["hướng dẫn", "đã báo khách", "đã hướng dẫn", "chỉ khách", "khách thao tác", "báo khách sạn"])
    ];

    /// <summary>Signals that a single ticket is carrying more than one problem.</summary>
    public static readonly string[] MultiProblemMarkers =
    [
        "ngoài ra", "thêm nữa", "bên cạnh đó", "vấn đề thứ", "lỗi thứ",
        "vấn đề 2", "lỗi 2", "đồng thời còn", "một vấn đề nữa", "còn một lỗi"
    ];

    // ================================================================
    //  Comment intent — what a comment DOES, not just what words it contains.
    //
    //  This is what turns a keyword list into a reconstructed narrative: each human comment is
    //  attributed to an actor and a moment, and labelled with the move it makes in the case.
    //  Order matters — the first matching intent wins, so specific moves are listed before
    //  generic ones ("báo khách đã xong" must beat "hướng dẫn khách").
    // ================================================================
    public static readonly (string Code, string Label, string[] Terms)[] CommentIntents =
    [
        ("TEMPLATE", "Thư mẫu tự động gửi khách",
            ["kính gửi quý khách", "chúng tôi xin chân thành cảm ơn quý khách", "trân trọng cảm ơn quý khách"]),

        ("OUTCOME", "Báo kết quả đã xong",
            ["đã xử lý xong", "đã xử lý", "xử lý xong", "đã xong", "đã fix", "fix xong", "đã hoàn thành",
             "đã báo khách", "đã báo khách sạn", "đã báo sales", "oki", "ok rồi", "okie", "đã ok",
             "đã cập nhật xong", "hoàn thành", "đã hỗ trợ xong", "đã khắc phục"]),

        ("REPORT_CHECK", "Báo kết quả kiểm tra",
            ["kiểm tra thấy", "em kiểm tra", "anh kiểm tra", "qua kiểm tra", "sau khi kiểm tra",
             "check thấy", "thấy rằng", "hiện tại đang", "nguyên nhân", "do lỗi", "lỗi do",
             "chưa được cấu hình", "đang bị", "phát hiện"]),

        ("ASK_CUSTOMER", "Hỏi/yêu cầu khách cung cấp thêm",
            ["cho mình xin", "cho em xin", "gửi giúp", "cung cấp giúp", "chụp màn hình", "chụp giúp",
             "quay video", "gửi hình", "cho xin thông tin", "khách kiểm tra lại giúp", "nhờ khách",
             "thử lại giúp", "thao tác lại giúp", "kiểm tra lại giúp"]),

        ("HANDOFF", "Chuyển việc cho người/nhóm khác",
            ["chuyển kỹ thuật", "báo kỹ thuật", "team kỹ thuật", "chuyển team", "nhờ team",
             "hỗ trợ tiếp", "team chuyển", "nhờ anh", "nhờ chị", "báo anh", "chuyển anh", "chuyển chị"]),

        ("VENDOR", "Làm việc với đối tác/nhà cung cấp",
            ["nhà cung cấp", "đối tác", "bên thứ 3", "phía đối tác", "phía easy", "bên partner", "bên easy"]),

        ("GUIDANCE", "Hướng dẫn khách thao tác",
            ["hướng dẫn", "anh/chị vào", "chị vào mục", "anh vào mục", "thao tác như sau",
             "làm theo các bước", "vui lòng vào", "chọn mục"]),

        ("PHONE", "Trao đổi qua điện thoại",
            ["gọi điện", "qua đt", "qua điện thoại", "đã gọi", "gọi khách", "gọi lại", "liên hệ khách"])
    ];

    /// <summary>Values of "Đây là lỗi phần mềm?" that mean triage never reached a conclusion.</summary>
    public static readonly string[] UncertainBugFlagValues =
    [
        "không chắc chắn", "chưa xác định", "chưa rõ"
    ];

    /// <summary>Values of "Bạn tái lập lại được lỗi?" that mean the problem could not be reproduced.</summary>
    public static readonly string[] CannotReproduceValues =
    [
        "không"
    ];

    /// <summary>Waiting-on-customer language, used to separate UNKNOWN kinds.</summary>
    public static readonly string[] WaitingCustomerMarkers =
    [
        "chờ khách", "đợi khách", "khách chưa phản hồi", "chưa nhận được phản hồi",
        "nhờ khách kiểm tra", "khách kiểm tra lại giúp"
    ];
}
