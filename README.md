# Jira Discovery Tool

Công cụ phân tích **giai đoạn Discovery** cho ý tưởng *AI Resolution Platform*.

Mục tiêu duy nhất: **dùng dữ liệu Jira thật để phản biện cách chúng ta đang hiểu một "Case"**,
cụ thể là tìm chỗ **Canonical Case Model Draft 1 bị dữ liệu thật phá vỡ**.

Đây **không** phải sản phẩm. Không có API, không database, không vector store, không LLM,
không multi-agent, không Resolution Engine. Chỉ có một console app đọc file JSON và sinh báo cáo Markdown.

---

## ⚠️ CẢNH BÁO DỮ LIỆU NHẠY CẢM — ĐỌC TRƯỚC KHI CHẠY

File Jira export chứa dữ liệu thật của khách hàng. Kiểm tra thực tế trên mẫu 100 issue đã phát hiện:

- **JWT/bearer token dán thẳng vào comment** (đã xác nhận, không phải giả định);
- URL API nội bộ kèm token;
- số điện thoại và mã số thuế của khách hàng;
- email nội bộ và email khách hàng;
- tên doanh nghiệp và tên cơ sở lưu trú.

**Công cụ này xử lý như sau:**

| Biện pháp | Thực hiện |
|---|---|
| Mask trước khi ghi file | Mọi chuỗi trích dẫn đi qua `Util/Redactor.cs` trước khi vào báo cáo |
| Không in nội dung ra console | Console chỉ in số đếm và mã issue, không in comment |
| Không gọi mạng | Toàn bộ code không có một lời gọi HTTP nào |
| Không tải attachment | Chỉ đọc metadata (tên file, kích thước, mime type) |
| Không OCR | Nội dung bên trong ảnh được ghi nhận là **hộp đen**, không phải là đã đọc |
| Không gọi LLM | Toàn bộ phân tích là heuristic tất định |

**Trách nhiệm của bạn:**

- ❌ **Không commit** `data/*.json` lên Git — đã có `.gitignore` chặn sẵn.
- ❌ **Không chia sẻ** `docs/discovery/*.md` và `output/*.json` ra ngoài công ty. Đã mask nhưng vẫn còn
  tên khách hàng, tên nhân viên và diễn biến nghiệp vụ.
- ⚠️ Masking là **best-effort bằng regex**, không phải bảo đảm. Đọc lại báo cáo trước khi gửi cho người khác.

---

## Yêu cầu

- .NET SDK 8.0 trở lên (`dotnet --version`)

## Cách chạy

```bash
dotnet run --project src/JiraDiscovery -- data/jira-sample-100.json
```

Trên PowerShell:

```powershell
dotnet run --project src\JiraDiscovery -- data\jira-sample-100.json
```

### Tuỳ chọn

| Tham số | Mặc định | Ý nghĩa |
|---|---|---|
| `<path>` | *(bắt buộc)* | Đường dẫn file JSON Jira REST API v2 |
| `--top <N>` | `20` | Số case đưa vào báo cáo sâu |
| `--docs <dir>` | `docs/discovery` | Thư mục ghi Markdown |
| `--out <dir>` | `output` | Thư mục ghi JSON |

```bash
dotnet run --project src/JiraDiscovery -- data/jira-sample-100.json --top 30
```

### Định dạng đầu vào

Response của `GET /rest/api/2/search` kèm `expand=changelog`:

```json
{ "startAt": 0, "maxResults": 100, "total": 38380, "issues": [ ... ] }
```

Parser đọc **trực tiếp từ `fields`** các custom field sau; `changelog` chỉ dùng để dựng lịch sử thay đổi:

| Custom field | Ý nghĩa | Shape trong JSON |
|---|---|---|
| `customfield_11815` | Kỹ thuật phụ trách | user object |
| `customfield_10710` | Organizations | **mảng** `{id, name}` |
| `customfield_10410` | Customer Request Type | `{requestType:{name}, currentStatus:{status,statusDate}}` |
| `customfield_13811` | Đây là lỗi phần mềm? | option `{value}` |
| `customfield_13812` | Bạn tái lập lại được lỗi? | option `{value}` |
| `customfield_12313` | Version đang sử dụng | chấp nhận string / option / mảng |

### Ba trạng thái của một field — không phải hai

Đây là quy tắc quan trọng nhất của parser:

| Trạng thái | Nghĩa | Kết luận được phép rút ra |
|---|---|---|
| `Present` | export có, dữ liệu có | về cách team làm việc |
| `ExportedButEmpty` | export có, dữ liệu rỗng | **về cách team làm việc** — field tồn tại mà không ai điền |
| `NotExported` | export không có | **chỉ về export**, không kết luận gì về dữ liệu thật |

Gộp hai trạng thái cuối sẽ biến một lỗ hổng export thành một kết luận sai về quy trình của team.
Xem [`Model/FieldState.cs`](src/JiraDiscovery/Model/FieldState.cs).

Ngoài ra parser vẫn khoan dung với thiếu trường, `null`, mảng rỗng, comment dài, attachment nhiều,
changelog lớn — không có trường hợp nào làm chương trình dừng.

---

## Kết quả sinh ra

```
docs/discovery/
  discovery-summary.md        ← ĐỌC FILE NÀY TRƯỚC
  discovery-worst-cases.md    20 case phân tích sâu (timeline, evidence, knowledge gap)
  scoring-method.md           Cách chấm điểm + bảng trọng số

output/
  dataset-profile.json        Thống kê tổng hợp
  issue-profile.json          Chỉ số của cả 100 issue
  worst-cases.json            Top N kèm chi tiết điểm
```

---

## Cách công cụ hoạt động

```
data/*.json
    │
    ├─ IssueParser        đọc khoan dung + phân biệt 3 trạng thái field
    ├─ SignalExtractor    đếm tín hiệu (lọc bot trước khi đếm)
    ├─ Narrative          phân loại Ý ĐỊNH từng comment → dựng lại câu chuyện xử lý
    ├─ Scorer             chấm điểm tất định, trọng số hiển thị công khai
    ├─ TimelineBuilder    dựng lại dòng thời gian, loại bỏ nhiễu automation
    ├─ CaseAnalyzer       gắn nhãn FACT / INFERENCE / UNKNOWN cho từng nhận định
    ├─ DatasetProfiler    thống kê toàn bộ + danh sách "không xác định được"
    └─ Report/*           sinh Markdown + JSON
```

### Qualitative reconstruction

Mỗi comment của người được phân loại theo **việc nó làm** (hỏi khách / báo kết quả kiểm tra /
bàn giao / hướng dẫn / báo xong / làm việc đối tác), kèm actor và timestamp. Nhờ đó
**Investigation** và **Resolution** được dựng lại thành *chuỗi có thứ tự*, không phải một danh sách
từ khoá rời rạc.

- **Thứ tự bước** = `FACT` (theo timestamp).
- **Nhãn ý định** = `INFERENCE` (khớp từ khoá — có thể sai).

Một comment chứa chữ *"đã xử lý"* là bằng chứng có người gõ câu đó — **không** phải bằng chứng
vấn đề đã được giải quyết.

### Nguyên tắc phân tích

Ba nhãn được dùng nhất quán trong toàn bộ báo cáo:

| Nhãn | Nghĩa |
|---|---|
| `FACT` | Đọc trực tiếp từ trường có cấu trúc |
| `INFERENCE` | Suy luận từ khớp từ khoá hoặc thứ tự sự kiện — có thể sai |
| `UNKNOWN` | Không đủ dữ liệu. Không đoán |

**Suy luận không bao giờ được nâng lên thành sự thật.** Khi cần nói về mức bằng chứng, dùng thang
`SPECULATIVE → PLAUSIBLE → SUPPORTED → VERIFIED → INVALIDATED`, **không** dùng số kiểu `0.82`.

Metric nào không xác định được từ dữ liệu thì ghi rõ **"không xác định được"** kèm lý do
(mục 1.8 của `discovery-summary.md`), thay vì trả về 0 rồi để người đọc hiểu nhầm.

### Lọc tài khoản tự động

Dataset có **hai** tài khoản automation (`$SystemAuto` và `ezMessage System`) tạo ra khoảng
**2/3 toàn bộ changelog**. Không lọc chúng thì ba metric mà brief yêu cầu đều sai:
số người tham gia, số lần đổi trạng thái, và số lần description bị sửa.
Việc lọc nằm ở `ActorRef.IsBot` — nếu Jira của bạn có tài khoản bot khác, thêm login vào đó.

---

## "Worst Case" nghĩa là gì

**Không** phải "ticket làm ẩu", **không** phải "case khó nhất".

`Worst` = **case có khả năng phá vỡ Canonical Case Draft 1 cao nhất**. Một ticket được xử lý gọn gàng
vẫn có thể đứng đầu bảng nếu nó chứng minh mô hình của chúng ta không mô tả nổi nó.

Trọng số ưu tiên **tín hiệu cấu trúc** (đổi phân loại giữa chừng, reopen, link clone, bàn giao ẩn)
hơn **tín hiệu khối lượng** (nhiều comment, nhiều file). Chi tiết: [scoring-method.md](docs/discovery/scoring-method.md).

Trọng số hiện tại là **phán đoán, chưa được kiểm chứng bằng nhãn do người gán**.
Coi thứ hạng là **gợi ý thứ tự đọc**, không phải kết luận. Muốn phản biện: sửa hằng số trong
`src/JiraDiscovery/Analysis/Scorer.cs` → `Weights`, chạy lại, tài liệu tự cập nhật theo.

---

## Giới hạn đã biết

| Giới hạn | Ảnh hưởng |
|---|---|
| Mẫu chỉ trải **~5 ngày** và **~3/4 case chưa đóng** | Đây là lát cắt hiện tại, **không phải** kho lịch sử. Kết luận "tri thức bị mất sau khi xong" **chưa** được mẫu này chứng minh — nó mới chứng minh "tri thức không được ghi ngay từ đầu" |
| Không đọc nội dung ảnh | Phần lớn case có attachment — nội dung kỹ thuật nằm ngoài tầm với |
| Heuristic từ khoá tiếng Việt | Có false positive/negative. Từ điển **do người viết tool tự soạn, chưa ai trong team duyệt** — đây là rủi ro hệ thống lớn nhất |
| Không phát hiện mâu thuẫn ngữ nghĩa | Tín hiệu "description mâu thuẫn comment" bị **cố tình bỏ qua** thay vì đoán bừa |
| Không so khớp nội dung giữa các case | "Cùng vấn đề ở nhiều khách hàng" chỉ thấy được qua link `Cloners` hoặc nhiều organization |
| Không gộp case liên kết | Ticket tổng đài và ticket xử lý được chấm riêng dù có thể là một vụ việc |

Danh sách đầy đủ các trường hợp **dương tính giả** (đánh giá nhầm) nằm ở mục 5 của
[scoring-method.md](docs/discovery/scoring-method.md) — đọc mục đó trước khi tin bất kỳ tín hiệu
`HEURISTIC` nào.

---

## Những gì công cụ này KHÔNG làm

Nằm ngoài phạm vi Discovery một cách có chủ ý:
production architecture · frontend · API backend · database · vector database · embeddings · RAG ·
multi-agent · MCP · KnowledgeRecord schema · Resolution Engine · auto-reply khách hàng ·
gọi LLM bên ngoài · gửi dữ liệu Jira ra ngoài · tải attachment · OCR · microservices.

---

## Cấu trúc thư mục

```
data/                             file JSON Jira (KHÔNG commit)
docs/discovery/                   báo cáo sinh tự động
output/                           JSON sinh tự động
src/JiraDiscovery/
  Program.cs                      CLI + orchestration
  Json/Jx.cs                      accessor JSON khoan dung
  Model/Records.cs                model nội bộ + phân biệt bot/team/người
  Model/IssueParser.cs            parse phòng thủ
  Model/Vocab.cs                  tên trường + từ điển tiếng Việt
  Analysis/CaseSignals.cs         tập tín hiệu + thang bằng chứng
  Analysis/SignalExtractor.cs     trích tín hiệu
  Analysis/Scorer.cs              trọng số + chấm điểm
  Analysis/TimelineBuilder.cs     dựng timeline, lọc nhiễu
  Analysis/CaseAnalyzer.cs        gắn nhãn FACT/INFERENCE/UNKNOWN
  Analysis/ModelBreaks.cs         danh mục điểm gãy của Draft 1
  Analysis/DatasetProfiler.cs     thống kê + "không xác định được"
  Report/                         sinh Markdown
  Util/Redactor.cs                mask dữ liệu nhạy cảm
  Util/Txt.cs                     xử lý text tiếng Việt + markup Jira
```
