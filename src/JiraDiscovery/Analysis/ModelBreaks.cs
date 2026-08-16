namespace JiraDiscovery.Analysis;

/// <summary>A specific way a real case contradicts Canonical Case Draft 1.</summary>
public sealed record ModelBreak(string Code, string Title, string Explanation);

/// <summary>
/// Catalog of Draft 1 contradictions, so the per-case reports and the summary report speak the
/// same vocabulary and the summary can count how many cases hit each break.
/// </summary>
public static class ModelBreaks
{
    public static readonly ModelBreak SnapshotLosesLifecycle = new(
        "MB01", "Case là snapshot nên mất lifecycle",
        "Draft 1 mô tả Case như một trạng thái tại thời điểm đọc. Case này chỉ hiểu được khi đọc chuỗi sự kiện theo thời gian.");

    public static readonly ModelBreak NoWaitingState = new(
        "MB02", "Không có khái niệm 'đang chờ ai'",
        "Draft 1 không phân biệt chờ khách / chờ nội bộ / đang điều tra. Case này dừng lại vì đang chờ, không phải vì đã xong.");

    public static readonly ModelBreak OwnerIsTeamNotPerson = new(
        "MB03", "Ownership trỏ tới team account, không phải người",
        "Trường 'Kỹ thuật phụ trách' chứa tài khoản dùng chung (Team ezCrs, Team ezFolio...). Draft 1 giả định Ownership là con người xác định.");

    public static readonly ModelBreak OwnershipChurn = new(
        "MB04", "Ownership thay đổi nhiều lần, Draft 1 chỉ giữ giá trị cuối",
        "Ai từng cầm case và bàn giao lúc nào là tri thức bị mất nếu chỉ lưu owner hiện tại.");

    public static readonly ModelBreak ClassificationMutable = new(
        "MB05", "Phân loại case thay đổi giữa chừng",
        "IssueType/Component/Version đổi trong quá trình xử lý. Draft 1 coi Problem/Context là thuộc tính tĩnh.");

    public static readonly ModelBreak MultiProblemPerCase = new(
        "MB06", "Một Case chứa nhiều Problem",
        "Draft 1 giả định 1 Case = 1 Problem. Case này có dấu hiệu chứa nhiều vấn đề tách biệt.");

    public static readonly ModelBreak EvidenceInImages = new(
        "MB07", "Evidence chỉ nằm trong ảnh",
        "Nội dung quyết định nằm trong screenshot. Draft 1 coi Evidence là text có thể đọc được.");

    public static readonly ModelBreak EvidenceOutsideJira = new(
        "MB08", "Evidence nằm ngoài Jira",
        "Bản ghi cuộc gọi tổng đài / trao đổi ngoài hệ thống. Draft 1 giả định Evidence nằm trong Case.");

    public static readonly ModelBreak EvidenceNoVisibility = new(
        "MB09", "Evidence không có visibility",
        "Export không mang trường visibility của comment, nên không phân biệt được nội bộ và khách hàng thấy được.");

    public static readonly ModelBreak EvidenceSensitivity = new(
        "MB10", "Evidence chứa dữ liệu nhạy cảm",
        "Có token/credential nằm thẳng trong comment. Draft 1 không có sensitivity nên không thể chặn tái sử dụng.");

    public static readonly ModelBreak InvestigationEmpty = new(
        "MB11", "Investigation rỗng",
        "Không khôi phục được bước kiểm tra nào từ dữ liệu. Nhóm Investigation của Draft 1 không có nguồn để điền.");

    public static readonly ModelBreak ResolutionDetailMissing = new(
        "MB12", "Resolution chỉ có kết quả, không có hành động",
        "Case đóng bằng câu báo kết quả. Draft 1 giả định Resolution mô tả được đã làm gì.");

    public static readonly ModelBreak ResolutionNoActor = new(
        "MB13", "Resolution thiếu actor và thời điểm",
        "Trường resolution của Jira chỉ có giá trị 'Fixed'; ai fix, fix cái gì, lúc nào đều không có.");

    public static readonly ModelBreak ReopenInvalidates = new(
        "MB14", "Reopen chứng minh resolution trước đó sai",
        "Case rời trạng thái kết thúc rồi quay lại. Draft 1 không có cách đánh dấu một resolution đã bị bác bỏ.");

    public static readonly ModelBreak HandoffInText = new(
        "MB15", "Bàn giao nằm trong text, không nằm trong field",
        "Việc chuyển việc diễn ra qua @mention trong comment chứ không qua đổi assignee. Draft 1 đọc field sẽ không thấy handoff.");

    public static readonly ModelBreak CrossCaseRecurrence = new(
        "MB16", "Cùng vấn đề lặp ở case khác",
        "Có link Cloners / link phân cấp tới ticket khác. Ranh giới Case không trùng ranh giới Problem.");

    public static readonly ModelBreak ContextVersionMissing = new(
        "MB17", "Context thiếu version/environment",
        "versions, fixVersions, environment rỗng toàn bộ dataset. Nhóm Context của Draft 1 không có nguồn dữ liệu.");

    public static readonly ModelBreak CompletenessNotUniform = new(
        "MB18", "Knowledge Completeness không thể chấm chung một thang",
        "Case hướng dẫn người dùng và case lỗi phần mềm cần loại tri thức khác nhau; một điểm số chung sẽ sai cho cả hai.");

    public static readonly ModelBreak CaseSpansScopes = new(
        "MB19", "Case trải trên nhiều phạm vi",
        "Nhiều component / nhiều site / organization thay đổi trên cùng một ticket.");

    public static readonly ModelBreak DescriptionMutable = new(
        "MB20", "Description bị ghi đè",
        "Mô tả gốc bị sửa nhiều lần nên bản đọc được hôm nay không phải điều khách báo ban đầu.");

    public static readonly ModelBreak NoCommentEvidence = new(
        "MB21", "Case không để lại dấu vết nào",
        "Không comment (hoặc không description) — không có gì để dựng Investigation/Resolution.");

    public static readonly ModelBreak TriageNeverConcluded = new(
        "MB22", "Draft 1 giả định Case biết mình là loại gì",
        "Trường \"Đây là lỗi phần mềm?\" = \"Không chắc chắn lắm\". Case tồn tại và được xử lý mà chưa bao giờ " +
        "kết luận được nó có phải lỗi hay không. Draft 1 không có chỗ cho một Case chưa phân loại xong.");

    public static readonly ModelBreak CannotReproduceBreaksVerification = new(
        "MB23", "Không tái lập được thì Verification vô nghĩa",
        "\"Bạn tái lập lại được lỗi?\" = Không. Draft 1 có nhóm Verification nhưng không có gì để kiểm chứng " +
        "khi bản thân hiện tượng không dựng lại được.");

    public static readonly ModelBreak IntakeAndEngineeringDisagree = new(
        "MB24", "Kênh tiếp nhận và kỹ thuật phân loại khác nhau",
        "Customer Request Type (khách chọn lúc gửi) mâu thuẫn với Issue Type (nội bộ gán). " +
        "Draft 1 chỉ có một khái niệm phân loại, không thể hiện được hai góc nhìn cùng tồn tại.");

    public static readonly ModelBreak CaseSpansOrganizations = new(
        "MB25", "Một Case thuộc nhiều Organization",
        "Ticket gắn nhiều hơn một khách hàng. Draft 1 giả định Context có một chủ thể duy nhất.");

    public static readonly ModelBreak FieldExistsButNeverFilled = new(
        "MB26", "Field tồn tại nhưng không ai điền",
        "\"Version đang sử dụng\" được export và rỗng ở toàn bộ dataset. Đây KHÁC với việc field không có: " +
        "nó chứng minh việc thêm field vào schema không tạo ra dữ liệu.");

    public static readonly ModelBreak PortalStatusDiverges = new(
        "MB27", "Khách và nội bộ dùng hai bộ từ vựng trạng thái",
        "Portal hiển thị nhãn tiếng Việt hướng khách hàng, issue mang tên workflow tiếng Anh, và ánh xạ là " +
        "nhiều-một (\"Đang xử lý\" và \"Đưa lên kỹ thuật\" cùng ra \"Escalated to L3\"). " +
        "Đây không phải mâu thuẫn trạng thái, nhưng Draft 1 chỉ có MỘT trạng thái nên không thể hiện được " +
        "việc khách và nội bộ nhìn case bằng hai ngôn ngữ khác nhau.");

    public static readonly IReadOnlyList<ModelBreak> All =
    [
        SnapshotLosesLifecycle, NoWaitingState, OwnerIsTeamNotPerson, OwnershipChurn,
        ClassificationMutable, MultiProblemPerCase, EvidenceInImages, EvidenceOutsideJira,
        EvidenceNoVisibility, EvidenceSensitivity, InvestigationEmpty, ResolutionDetailMissing,
        ResolutionNoActor, ReopenInvalidates, HandoffInText, CrossCaseRecurrence,
        ContextVersionMissing, CompletenessNotUniform, CaseSpansScopes, DescriptionMutable,
        NoCommentEvidence, TriageNeverConcluded, CannotReproduceBreaksVerification,
        IntakeAndEngineeringDisagree, CaseSpansOrganizations, FieldExistsButNeverFilled,
        PortalStatusDiverges
    ];
}
