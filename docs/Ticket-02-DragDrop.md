# Ticket 02 — Kéo & Thả để Xếp lịch (Drag & Drop Reschedule)

> **Bối cảnh nghiệp vụ:** Anh Hưng chạm ngón tay vào một ca ở **Sảnh chờ** (Warteliste), kéo qua lưới Đề-các, thả vào cột **Chị Hóa** lúc **10:00**. UI tính lại tọa độ, biến thẻ thành khối lịch, và **ghi thẳng xuống DB**. Không có nút xác nhận nào.

## ⚠️ Đính chính tiền đề quan trọng

Tiền đề gốc "tự động chuyển trạng thái thành `Confirmed`" là **sai**:

- `Appointment.Status` chỉ là `string`, **không có enum**. Giá trị dùng: `Confirmed | Done | Cancelled | NoShow`.
- Ca ở Sảnh chờ **đã là `Confirmed` sẵn**. Cái phân biệt Sảnh chờ vs lưới là **`StaffId == Guid.Empty`** (`SystemConstants.Staff.UnassignedStaffId`), **KHÔNG phải status**.
- Vậy hành vi thật của kéo-thả = **Gán thợ** (`Guid.Empty → StaffId thật`) **+ Đặt lại giờ** (Reschedule). Không có bước "confirm".

→ Tên chức năng chuẩn: **Reassign & Reschedule**.

## Trạng thái codebase hiện tại (đã verify)

| Thành phần | Hiện có | Cần thêm cho Ticket 02 |
|---|---|---|
| `Appointment.AssignStaff(Guid)` | ✅ có (chặn `Guid.Empty`) | tái dùng |
| `Appointment.Reschedule(...)` | ❌ không | ➕ method mới (times đang `private set`) |
| `IAppointmentService` | chỉ `GetDailyTimelineAsync` (read-only) | ➕ `ReassignAndRescheduleAsync` |
| `IAppointmentRepository` | chỉ có `InsertAppointmentAsync` | ➕ `UpdateAppointmentAsync` |
| `SchedulerCoordinator` | read-only (Load/Refresh/ShowDetail…) | ➕ `ReassignAsync` (optimistic) |
| `TimelineLayout` | chỉ time→px (forward) | ➕ nghịch đảo px→block/time |
| `SchedulerHub` | broadcast string `"yyyy-MM-dd"` trên `AppointmentsChanged` | tái dùng contract |

**Pattern phải mirror:** `BookingService.CreateBookingAsync` (Serializable tx → `BuildTimelines` → `IsSlotValid` → write với `transaction`). Lưu ý: `BookingService` **không** tự broadcast SignalR — caller (`BookingCoordinator`) làm.

**Thứ tự thực hiện đề xuất:** `02c → 02b → 02a → 02d` (backend chân lý trước, UI sau, ghép cuối).

## 📊 Tiến độ

| Sub-ticket | Trạng thái |
|---|---|
| **02c** Backend Reassign & Reschedule Core | ✅ **XONG** — Domain + Repo + Service + 14 test (tổng 87 xanh, build 0 lỗi) |
| **02b** Client-side Snap & Validation Preview | ✅ **XONG** — TimelineLayout nghịch đảo + SchedulerState ghost + Coordinator validate + Grid overlay + dragDropEngine.js; 23 test mới (tổng 110 xanh, build 0 lỗi) |
| **02a** Pointer Events JS Engine | ✅ **XONG** — dragDropEngine.js đầy đủ (event delegation, ghost, threshold chống nhầm tap, pointercancel cleanup, suppress click); Coordinator `OnDragStart`/`OnDrop`; InboxCard `data-appointment-id`+`touch-action:none`; Page import module + DotNetObjectReference + dispose. Build 0 lỗi. |
| **02d** Optimistic UI & Realtime SignalR | ✅ **XONG** — `ReassignAsync` (optimistic + snap-back + broadcast) gắn vào `OnDrop`; **Smart Balanced Magnet Snap** dùng chung `OnPreviewMoved`/`OnDrop`; 11 test mới (tổng 121 xanh, build 0 lỗi) |

---

## 🎫 02a — Pointer Events JS Engine

**Mục tiêu:** Module JS bắt `pointerdown/move/up`, tạo ghost-card bay theo ngón tay trên iPad, bắn tọa độ drop về .NET.

### Phạm vi & file
- ➕ `wwwroot/js/dragDropEngine.js` (mới)
- ✏️ `Components/Scheduler/SchedulerInboxCard.razor` — gắn `data-appointment-id`, `touch-action: none`, init pointer listener
- ✏️ `Components/Pages/SchedulerPage.razor` — inject `IJSRuntime`, tạo `DotNetObjectReference`, import module

### Cơ chế
1. `pointerdown` trên card → `setPointerCapture` + clone card thành **ghost** `position:fixed`.
2. `pointermove` → ghost follow `(clientX, clientY)`; đồng thời `elementFromPoint` để highlight vùng lưới đang hover.
3. `pointerup` → đọc `elementFromPoint(x,y)`, xác định drop trúng lưới hay ngoài; `[JSInvokable]` gọi .NET với `(appointmentId, clientX, clientY)`.
4. `pointercancel` → dọn ghost, không làm gì.

### Acceptance Criteria
- [ ] Kéo mượt trên Safari iPad, không bị trang tự cuộn khi đang kéo (`touch-action: none`).
- [ ] Ghost bám sát ngón tay; thả **ngoài** lưới → ghost biến mất, state không đổi.
- [ ] `pointercancel` (cuộc gọi đến / gesture gián đoạn) → ghost được dọn sạch, không kẹt DOM.
- [ ] Không rò rỉ `DotNetObjectReference` (dispose khi component unmount).

### Rủi ro
- `touch-action` + chặn scroll khi kéo là chỗ dễ vỡ nhất trên iPad.
- `pointer-events` trên ghost phải `none` để `elementFromPoint` xuyên qua được.

---

## 🎫 02b — Client-side Snap & Validation Preview

**Mục tiêu:** Quy đổi tọa độ pixel → `(StaffId, StartTime snap 30')` và bật viền xanh/đỏ preview trên lưới.

### Phạm vi & file
- ✏️ `Components/Scheduler/TimelineLayout.cs` — **thêm hàm nghịch đảo** (hiện chỉ có time→px):
  - `int BlockFromTopPx(double y)` — nghịch của `TopPx`, snap về block gần nhất
  - `DateTimeOffset? TimeFromDropY(DateOnly date, double y)` — trả `null` nếu ngoài `[OpenHour, CloseHour]`
- ✏️ Grid / `SchedulerState.cs` — map `clientX` → chỉ số cột → `StaffId` (tái dùng `StaffColumns`)
- ✏️ `SchedulerGrid` / `SchedulerBlock` — lớp overlay preview (viền xanh/đỏ theo ô đang hover)

### Cơ chế
- Nhận `(clientX, clientY)` (đã trừ offset lưới) → cột → `StaffId`; Y → block → `StartTime` snap mốc 30'.
- Validate **client-side** dùng lại timeline arrays để báo màu **tức thì** (chỉ là gợi ý UX — chân lý ở 02c).

### Acceptance Criteria
- [ ] Thả giữa ô → snap về mốc 30' gần nhất; vị trí preview **khớp y hệt** nơi `SchedulerBlock` sẽ render.
- [ ] Ô hợp lệ → viền xanh. Vướng rule (quá giờ đóng cửa, thợ full) → viền đỏ + không cho thả.
- [ ] Kéo qua nhiều cột/ô → highlight cập nhật realtime, không giật.

### Rủi ro
- Tự chế công thức px thay vì tái dùng `BlockHeightPx` / `PixelsPerMinute` → lệch so với block đã render.
- Offset của lưới (scroll/padding) không được trừ đúng → lệch cả hàng.

---

## 🎫 02c — Backend Reassign & Reschedule Core ✅ ĐÃ TRIỂN KHAI

> **Đã hoàn tất** trọn 3 tầng + 14 unit test (tổng 87 xanh, build 0 lỗi). Xem **"Đã triển khai thực tế"** ở cuối mục để nắm các điểm khác plan gốc.

**Mục tiêu:** Method Application ghi DB, validate `IsSlotValid`, chạy trong **Serializable Transaction**. Đây là nguồn chân lý.

### Phạm vi & file
- ✏️ `FriseurBooking.Domain/Entities/Appointment.cs` — **thêm** `Result Reschedule(DateTime startUtc, DateTime serviceEnd, DateTime waitingEnd, DateTime endUtc)`:
  - Set lại 4 mốc thời gian (đang `private set`).
  - Giữ guard timeline như `CreateNew` (thứ tự start ≤ serviceEnd ≤ waitingEnd ≤ end).
- ✅ `AssignStaff(Guid)` — tái dùng (đã có, chặn `Guid.Empty`).
- ➕ `IAppointmentService.ReassignAndRescheduleAsync(Guid appointmentId, Guid staffId, DateTime berlinStart, CancellationToken)` → `Task<Result>`
- ➕ Impl trong `AppointmentService` (mirror `CreateBookingAsync`):
  1. TZ normalize Berlin → strip giây/ms → UTC; suy ra `targetDate`.
  2. Mở **Serializable transaction**.
  3. Load service time config → `AppointmentTimeSegment.CreateFromMinutes(...)`.
  4. `GetExistingAppointmentsAsync(targetDate, ...)` → **loại chính appointment đang kéo khỏi list**.
  5. `BookingEngine.BuildTimelines(...)` → build ctx → `IsSlotValid(targetBlockIdx, ...)`.
  6. Nếu fail → `Result.Failure(AppointmentErrors.TimeSlotOccupied)`, không ghi.
  7. `AssignStaff` + `Reschedule` → `UpdateAppointmentAsync(appt, transaction, ct)` → `CommitAsync`.
  8. `catch { RollbackAsync; throw; }`.
- ➕ `IAppointmentRepository.UpdateAppointmentAsync(Appointment, IDbTransaction, CancellationToken)` + impl Dapper (repo hiện chỉ có Insert).

### Acceptance Criteria
- [x] Slot bận → trả `Result.Failure`, DB không đổi.
- [x] 2 máy kéo cùng ca/ô cùng lúc → chỉ 1 thắng (Serializable + `FOR UPDATE`), máy kia nhận lỗi (không double-book).
- [x] Appointment đang kéo bị trừ khỏi timeline trước khi validate (không tự-va-chạm).
- [x] Thời gian ghi xuống là UTC; giờ nghiệp vụ tính theo Europe/Berlin.
- [x] Có unit test cho `Reschedule` (guard) + test self-collision (verify `excludeId == appointmentId`).

### Rủi ro
- **Quên loại chính nó khỏi timeline** → luôn báo trùng (`IsSlotValid` giả định slot trống cho chính ca đó). Đây là bug tiềm tàng số 1. → **Đã né:** truyền `excludeAppointmentId` xuống SQL.
- `Reschedule` không giữ đủ 3 phase (Service/Waiting/Styling) → sai model lịch. → **Đã né:** overload `Reschedule(newStart)` tịnh tiến giữ nguyên duration từng pha.

### ✅ Đã triển khai thực tế (điểm khác plan gốc)

**Domain — `Appointment.cs`:**
- `Reschedule(DateTime newStartTime)` — overload **tịnh tiến nguyên khối**, giữ duration 3 pha gốc (dùng cho kéo-thả). Service gọi overload này nên **không cần tự tính lại phase từ config**.
- `Reschedule(start, serviceEnd, waitingEnd, endTime)` — overload đầy đủ, gác cổng `Status=="Confirmed"` + thứ tự dải băng.
- `EnsureNormalizedUtc(dt)` — helper private gom tại **ctor lõi** (single source): quy UTC an toàn theo `DateTimeKind` (Utc/Local/Unspecified) + **gọt giây & mili** về tròn phút. `CreateNew` + `Restore` đều đi qua.
- `AssignStaff` — **thêm guard** `Status != "Confirmed"` (chặn đổi thợ ca Cancelled/NoShow/Done).
- `Restore(...)` — factory rehydrate từ DB (giữ `Id/Token/CreatedAt`), expression-bodied.

**Repository — `AppointmentRepository.cs`:**
- `GetByIdAsync(Guid id, IDbTransaction? transaction = null, ct)` — thêm **`FOR UPDATE`** (pessimistic lock) khi có transaction → chống 2 lễ tân thao tác cùng ca. *(Ngoài plan gốc.)*
- `UpdateAppointmentAsync` — cột DB dùng tên **không gạch dưới** (`staffid/starttime/serviceend/waitingend/endtime`), **không** phải `staff_id`. Map `40001 → ConcurrentCollision`, `affectedRows==0 → NotFound`.
- `GetExistingAppointmentsAsync(date, Guid? excludeAppointmentId = null, ct)` — nối `AND a.id <> @ExcludeId` khi có exclude.
- 3 Error mới: `AppointmentFetchByIdFailed`, `AppointmentUpdateFailed`, `Appointment.NotFound`.

**Application — `AppointmentService.cs`:**
- Chữ ký: `ReassignAndRescheduleAsync(Guid appointmentId, Guid staffId, DateTimeOffset newStartTime, ct)` — dùng **`DateTimeOffset`** (không phải `DateTime berlinStart`) để mirror TZ-handling của `CreateBookingAsync`.
- **Vá bug Lead Time (quan trọng):** bối cảnh **Lễ tân khác khách online** — KHÔNG áp 45p lead time. Khi `targetDate == today`: `cutoffBlockIdx = block(berlinNow)` → chỉ chặn kéo lùi quá khứ, cho phép xếp Walk-in giờ hiện tại.
- ctor thêm 2 dep: `IHairServiceRepository`, `IDbConnectionFactory` (đã đăng ký sẵn cho `BookingService`, không cần đụng DI).

**Test:** `AppointmentRescheduleTests` (Domain, 8) + `AppointmentServiceTests_ReassignAndReschedule` (Application, 6). Đã vá 15 mock setup cũ do đổi chữ ký `GetExistingAppointmentsAsync` + ctor `AppointmentService`.

---

## 🎫 02d — Optimistic UI & Realtime SignalR

**Mục tiêu:** Ghép UI với Backend, xử lý snap-back + toast lỗi khi server reject, broadcast SignalR cho các máy khác.

### Phạm vi & file
- ✏️ `Components/Scheduler/SchedulerCoordinator.cs` — **thêm** `Task ReassignAsync(Guid apptId, Guid staffId, DateTime berlinStart, CancellationToken)`:
  1. Cập nhật `state.Appointments` **lạc quan** (đổi `StaffId` + giờ ngay) → `NotifyStateChanged()`.
  2. Gọi `appointmentService.ReassignAndRescheduleAsync(...)`.
  3. Nếu `IsFailure` → **revert** state về nguyên trạng + set `state.ErrorMessage`.
  4. Nếu OK → broadcast.
- ✏️ Broadcast: inject `IHubContext<SchedulerHub>`, gửi string `"yyyy-MM-dd"` trên `SchedulerHub.AppointmentsChanged` (đúng contract hiện có; `OnAppointmentsChangedAsync` đã lắng nghe sẵn).
- ✏️ `Components/Pages/SchedulerPage.razor` — hiển thị toast/error khi có `ErrorMessage`.

### Acceptance Criteria
- [x] Thả hợp lệ → khối xuất hiện **tức thì** (trước round-trip); server OK → giữ nguyên.
- [x] Server reject → khối **snap-back** về Sảnh chờ + toast nêu lý do (banner `ErrorMessage`).
- [x] Máy B thấy ca di chuyển trong ~1s không cần F5 (reload khi `changedDate == SelectedDate`).
- [x] Self-echo SignalR không gây nháy/double khối trên máy vừa thao tác (reload idempotent).

### ✅ Đã triển khai thực tế (điểm khác plan gốc)

- **Chữ ký:** `ReassignAsync(Guid appointmentId, Guid staffId, DateTimeOffset newStartTime, CancellationToken)` — dùng `DateTimeOffset` (mirror service), TỰ tra `current` + staff-name từ `state` nên không cần truyền DTO/tên thợ.
- **Optimistic patch:** `current with { StaffId, StaffName/Title (từ AllStaff), StartTime/ServiceEnd/WaitingEnd/EndTime += delta }` — tịnh tiến NGUYÊN KHỐI 3 pha (mirror `Appointment.Reschedule(newStart)`). Snapshot = tham chiếu list cũ (list bất biến) → revert chỉ gán lại.
- **➕ Smart Balanced Magnet Snap (ngoài plan):** `ResolveEffectiveBlock(dragged, col, fingerBlock, duration)` dùng CHUNG cho `OnPreviewMoved` + `OnDrop` → nơi thả KHỚP y hệt ghost preview. Ca Sảnh chờ → **LUÔN hút về giờ gốc** nếu ô gốc hợp lệ (KHÔNG dùng bán kính ±1 — thẻ Sảnh chờ ở sidebar list nên Y ngón tay vô nghĩa về thời gian; bán kính khiến magnet gần như không kích hoạt); ô gốc vướng (bận/quá cap) → nhả theo ngón tay; ca đã-có-thợ → luôn theo ngón tay (Reschedule). Thêm `TimelineLayout.BlockOf`, tách `IsSlotFree` dùng chung.
- **Test:** `FriseurBooking.Tests/Scheduler/SchedulerCoordinatorReassignTests.cs` (11 test): optimistic OK/reject/no-op + trust-boundary OnDrop + 4 nhánh magnet (preview) + 2 magnet (drop khớp preview). Mock `IHubContext` qua `Clients.All → IClientProxy.SendCoreAsync`.

### Rủi ro
- Optimistic update + broadcast của chính mình → nếu máy A nhận lại broadcast của mình sẽ nháy. Cân nhắc gắn `connectionId` để bỏ echo, hoặc đảm bảo reload idempotent.
- Revert state phải sao lưu bản gốc trước khi mutate lạc quan.

---

## Ghi chú tích hợp chung
- **Contract SignalR tái dùng:** gửi string `"yyyy-MM-dd"` (Berlin) trên `SchedulerHub.AppointmentsChanged`.
- **Sentinel:** `Guid.Empty == UnassignedStaffId == SchedulerState.WartelisteStaffId`.
- **Không throw cho lỗi nghiệp vụ** — dùng `Result`/`Error` theo convention repo.
