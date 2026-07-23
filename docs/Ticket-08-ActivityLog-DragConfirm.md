# Ticket 08 — Nhật ký hoạt động (Slack-Feed) + Modal xác nhận Kéo-Thả

> **Bối cảnh nghiệp vụ:** 15:10 chiều, tiệm 3 ghế đang chạy. Lễ tân kéo ca 14:30 của chị Sabine sang
> khung 15:00 cho kịp thợ — nhưng ngón tay iPad trượt, ca **nhảy DB ngay lập tức** sang ô sai, phải kéo
> lại lần nữa (2 lần ghi + 2 lần broadcast SignalR cho cả tiệm). Đồng thời anh Hưng ở ghế trong hỏi vọng
> ra "ai vừa đổi lịch chị Sabine thế?" — **không có chỗ nào ghi lại** ai vừa tạo/đổi/hủy ca, mọi thay đổi
> chìm nghỉm. Cần: (1) một **modal hỏi trước khi ghi** để chống trượt tay, (2) một **dòng chảy hoạt động**
> kiểu Slack ở Cột Phải để cả quầy thấy tiệm vừa có động tĩnh gì.

## 🎯 Mục tiêu tổng

1. **Chặn ghi DB tức thì khi kéo-thả:** thả ca -> hiện **DragConfirmModal** hỏi "verschieben?"; **Bestätigen**
   mới gọi `ReassignAsync` (optimistic + Serializable tx + broadcast); **Abbrechen** trả card về chỗ cũ.
2. **Dòng chảy "Aktivitäten"** (Action-Log kiểu Slack) ghim đáy Cột Phải (State A, dưới Tages-Übersicht):
   card phẳng viền-trái màu-theo-loại, avatar 24px, rich-text + pill mono, đốm Live nhấp nháy, flash dòng mới.
3. Giữ pattern dự án: **optimistic UI + snap-back + SignalR** không đổi (chỉ dời điểm kích hoạt sang sau
   khi xác nhận); UI mockup trước, persistence audit-log ráp sau; **Touch-First iPad** cho mọi item.

## ✅ Chốt quyết định (phiên thiết kế)

| # | Quyết định | Ghi chú |
|---|---|---|
| Q1 | **Modal chỉ chặn KÉO-THẢ**, không đụng luồng tạo/hủy khác. | Đúng điểm đau "trượt tay" của kéo-thả. |
| Q2 | **Abbrechen KHÔNG cần snap-back** vì `Appointments` chưa hề bị mutate lúc thả. | Optimistic dời xuống nhánh Bestätigen -> hủy = chỉ xóa phiếu chờ. |
| Q3 | **Thả trúng đúng chỗ cũ (cùng thợ + cùng giờ) -> bỏ qua modal.** | Không phiền hỏi cho thao tác no-op (magnet snap hay hút về chỗ cũ). |
| Q4 | **Action-Log v1 là MOCK feed in-memory** (chưa có bảng audit DB). | Gieo mẫu lúc khởi động + `PushActivity` khi có thao tác thật; persistence để ticket sau. |
| Q5 | **Actor tạm cứng "Empfang"** (chưa có auth). | Nối tên người đăng nhập thật sau khi mở khóa auth (xem [[salon-ops-gaps]]). |
| Q6 | **3 màu phân loại:** Emerald = tạo ca / booking online; Amber = đổi giờ·chuyển thợ; Rose = hủy·No-Show. | Bám palette slate/white của [[ticket6-ui-refactor-designsystem]]. |

---

## 🔍 Trạng thái codebase (đã verify)

| Thành phần | Trước Ticket 08 | Sau Ticket 08 |
|---|---|---|
| `SchedulerCoordinator.OnDrop` | validate xong -> gọi thẳng `ReassignAsync` (ghi DB ngay) | dựng `PendingReschedule` + `SetPendingReschedule` -> bật modal; bỏ qua nếu no-op |
| `SchedulerCoordinator.ReassignAsync` | `Task` (void) | `Task<bool>` (true = ghi OK) -> Confirm biết có nên ghi log không |
| `SchedulerState` | Warteliste/filter/preview/salon-load | ➕ `ActivityLog` + `SeedActivityLog`/`PushActivity`; ➕ `PendingReschedule` + `SetPendingReschedule` |
| Cột Phải State A (`DispatchInbox`) | Header + Body + `TagesOverview` footer | ➕ `ActivityLogList` ghim dưới Tages-Übersicht |
| Modal | `CreateAppointmentModal` (07D) | ➕ `DragConfirmModal` mount ở `SchedulerPage` |
| CSS | animation popup đặt lịch | ➕ `.custom-scrollbar` + `@keyframes activity-fade-in/flash` (`.animate-fade-in`) |

**Thứ tự thực hiện:** `08A → 08B → 08C` (State/model -> Coordinator flow -> UI components & wire).

---

## 🎫 08A — Model + State (mock feed + phiếu chờ)

**File**
- ➕ `Components/Scheduler/ActivityLog.cs` — `ActivityCategory` (Created/Rescheduled/Cancelled),
  `ActivityLogEntry` (record: Actor, IsBot, Category, ActionPrefix·Customer·ActionSuffix, Badges,
  Timestamp, IsNew), `ActivityVisuals` (Border/Avatar/Initial), `ActivityLogMock.Seed(now)`.
- ✏️ `States/SchedulerState.cs` — `_activityLog` + `ActivityLog`/`SeedActivityLog`/`PushActivity`
  (gỡ cờ `IsNew` cũ, chèn dòng mới lên đầu có flash); `PendingReschedule` (record) +
  `SetPendingReschedule`. Đặt `PendingReschedule` cạnh `AppointmentPreview` (cùng file, cùng lối record).

## 🎫 08B — Coordinator flow (defer + confirm/cancel + log)

**File** ✏️ `Components/Scheduler/SchedulerCoordinator.cs`
- `InitializeAsync` — gieo `ActivityLogMock.Seed(NowBerlin())` **1 lần/phiên** (guard `Count == 0`).
- `OnDrop` — thay `return ReassignAsync(...)` bằng: no-op guard -> dựng `PendingReschedule` (nhãn giờ
  mới/cũ, tên khách **đã ẩn danh** GDPR, cờ `StaffChanged`) -> `SetPendingReschedule`.
- `ReassignAsync` -> `Task<bool>` (return false ở nhánh snap-back, true khi broadcast xong).
- ➕ `ConfirmRescheduleAsync` — xóa phiếu -> `ReassignAsync`; OK -> `PushActivity` dòng amber "verschoben".
- ➕ `CancelReschedule` — chỉ `SetPendingReschedule(null)`.

## 🎫 08C — UI components & wire

**File**
- ➕ `Components/Scheduler/ActivityLogList.razor` — header "Aktivitäten" + Live dot (`animate-ping`);
  danh sách `max-h-[220px] overflow-y-auto custom-scrollbar`; mỗi dòng `border-l-2` màu-loại + avatar
  24px (⚡ nếu `IsBot`, chữ cái đầu nếu người) + rich-text + pill `bg-slate-100 font-mono` + giờ góc phải;
  `select-none active:bg-slate-50 transition-colors duration-75`; dòng `IsNew` gắn `animate-fade-in`.
- ➕ `Components/Scheduler/DragConfirmModal.razor` — backdrop mờ + thẻ `rounded-2xl` (mirror
  `CreateAppointmentModal`); câu "Termin von **{Kunde}** auf `{Zeit}` verschieben?"; nêu Mitarbeiter khi
  `StaffChanged`; nút **Abbrechen** / **Bestätigen** (amber). `touch-manipulation` cho iPad.
- ✏️ `DispatchInbox.razor` — ➕ `[Parameter] ActivityLog` + render `<ActivityLogList>` dưới `<TagesOverview>`.
- ✏️ `SchedulerPage.razor` — truyền `ActivityLog="State.ActivityLog"`; mount `<DragConfirmModal>` (OnConfirm
  -> `ConfirmRescheduleAsync(_pageToken)`, OnCancel -> `CancelReschedule`).
- ✏️ `wwwroot/css/app.tailwind.css` — `.custom-scrollbar` (WebKit + Firefox) + `@keyframes`
  `activity-fade-in`/`activity-flash` gộp trong `.animate-fade-in` (flash amber rồi tự tắt, không cần JS).

---

## 🧪 Kiểm thử tay (mockup)

- [x] `dotnet build` cả solution — 0 lỗi; Tailwind target sinh `custom-scrollbar`/`animate-fade-in`/
      `border-l-{emerald,amber,rose}-400` vào `app.css`.
- [ ] Kéo ca sang giờ mới -> modal hiện, card **chưa** nhảy; **Abbrechen** -> card ở yên; **Bestätigen** ->
      card nhảy + dòng amber flash lên đầu Action-Log.
- [ ] Kéo sang **thợ khác** -> modal thêm dòng "Mitarbeiter: {Name}"; log có pill "→ {Thợ}".
- [ ] Thả về đúng chỗ cũ -> không hiện modal.
- [ ] Cuộn Action-Log khi > 220px cao -> thanh cuộn mỏng slate, không đẩy tràn Cột Phải.

## 🔭 Follow-up (ngoài scope v1)

1. **Persistence audit-log:** bảng `activity_log` (actor, action, appointment_id, payload, created_at) +
   repo Dapper; `PushActivity` ghi DB + đẩy realtime qua SignalR để **mọi máy** cùng thấy dòng chảy.
2. **Actor thật:** thay "Empfang" cứng bằng người đăng nhập sau khi mở khóa auth ([[salon-ops-gaps]]).
3. **Nối log cho các thao tác khác:** tạo ca (07D khi ráp backend), đổi status Done/NoShow/Cancelled
   ([[ticket5-status-lifecycle]]) -> mỗi hành động một dòng đúng màu.
4. **Nhãn thời gian tương đối** ("vor 3 Min") thay giờ tuyệt đối, tự tick theo timer 30s toàn trang (07A).
