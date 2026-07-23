# Ticket 05 — Vòng đời Trạng thái Lịch hẹn (Đóng ca / No-Show / Hủy)

> **Bối cảnh nghiệp vụ:** 18:45 tối. Khách 18:00 của Anh Hưng cắt xong đã về, khách 18:30 thì gọi báo bận không tới. Lễ tân chọn ca trên Live-Scheduler, Inspector cột phải (`AppointmentInspector`) mở ra định bấm "xong" cho ca đầu và "khách bùng" cho ca sau — **nhưng footer 3 nút hiện đang MOCK (disabled), chưa nối backend**, chỉ xem. Cuối ngày không ai "đóng" được ca, badge cảnh báo No-Show trên lưới thì có sẵn nhưng `noshowcount` **không bao giờ tăng** vì `Customer.IncrementNoShow()` chưa được gọi ở đâu. Ca hủy vẫn chiếm ô trên bảng, che mất chỗ trống thật.

## 🎯 Mục tiêu tổng

1. **Nối vòng đời trạng thái** `Confirmed → Done / NoShow / Cancelled` xuyên suốt Domain → Application → UI lễ tân.
2. **Kích hoạt bộ đếm No-Show** (`Customer.IncrementNoShow()` đang là dead code) đúng lúc bấm "Nicht erschienen".
3. **Giải phóng ô lịch:** ca `Cancelled` **ẩn hẳn** khỏi Scheduler Grid.
4. Giữ pattern dự án: Domain thuần + `Result`, transaction **Serializable** ở Application, **optimistic UI + snap-back + broadcast SignalR** (mirror kéo-thả 02d), **TDD** từng chặng.

## ✅ Chốt quyết định (phiên thiết kế)

| # | Quyết định | Ghi chú |
|---|---|---|
| Q1 | **Transition `Done` chỉ từ `Confirmed`.** | `Confirmed → Done`. Không cho đánh dấu Done ca quá khứ tùy ý. |
| Q2 | **Ca `Cancelled` ẨN HẲN khỏi Scheduler Grid.** | Giải phóng ô trống cho tiệm. Không hiện mờ/gạch. |
| Q3 | **Bấm NoShow tự động `+1 NoShowCount`** vào Customer profile, trong **cùng 1 transaction**. | Badge cảnh báo no-show (đã có) từ đây mới sống thật. |
| Q4 | **v1 KHÔNG hỗ trợ hoàn tác** (`NoShow → Confirmed`, `Done → Confirmed`...). | Giữ logic đơn giản & an toàn. Trạng thái cuối là **một chiều**. |
| Q5 | Scope chuẩn chỉ **05A → 05B → 05C → 05D**. | Domain → Persistence/App → UI → Khóa & regression. |

---

## 🔍 Trạng thái codebase hiện tại (đã verify)

| Thành phần | Hiện tại | Cần đổi cho Ticket 05 |
|---|---|---|
| `Appointment.MarkAsNoShow()` | ✅ có (`Confirmed → NoShow`), guard `InvalidStatusTransition` | giữ nguyên; phủ test ma trận |
| `Appointment.Cancel()` | ✅ có (`→ Cancelled`, chặn nếu Done/Cancelled) | giữ nguyên; phủ test |
| `Appointment.MarkAsDone()` | ❌ **thiếu** (chỉ có guard chuỗi "Done" trong `Cancel`) | ➕ thêm (`Confirmed → Done`) |
| `AppointmentRepository.UpdateAppointmentAsync` | chỉ `SET staffid, starttime, serviceend, waitingend, endtime` — **không ghi status** | ➕ `UpdateStatusAsync(id, status, tx)` (chỉ set `status`) |
| `Customer.IncrementNoShow()` / `HasReachedNoShowLimit()` (≥3) | ✅ có nhưng **0 caller** (dead code) | nối vào flow; ➕ SQL persist |
| `CustomerRepository` | chỉ `UpsertCustomerAsync` (upsert theo phone) | ➕ `IncrementNoShowAsync(customerId, tx)` (`UPDATE customers SET noshowcount = noshowcount + 1`) |
| `AppointmentService` | có `ReassignAndRescheduleAsync` (Serializable tx) | ➕ `ChangeStatusAsync(appointmentId, target, ct)` |
| `AppointmentInspector.razor` (Cột phải, State B) | shell 3 tầng ĐÃ có; footer 3 nút **MOCK `disabled`** (chỉ hiện với ca `Confirmed`) | bỏ `disabled` + nối handler `ChangeStatusAsync` cho Fertig / Nicht erschienen / Stornieren |
| `SchedulerHub.AppointmentsChanged` | ✅ realtime broadcast (dùng cho kéo-thả) | tái dùng sau khi đổi status |
| Scheduler Grid render (`SchedulerState.StaffColumns` / `SchedulerVisuals`) | vẽ mọi ca theo status; nhãn "Storniert" có sẵn | lọc ẩn `Cancelled` (Q2); da Done/NoShow |
| Khóa kéo-thả | `data-draggable` chỉ gắn ca `Confirmed`; backend `AssignStaff/Reschedule` chặn non-Confirmed | ➕ test khẳng định (05D) |

**Thứ tự thực hiện:** `05A → 05B → 05C → 05D` (Domain trước, rồi Persistence/Application, rồi UI, cuối là khóa & regression).

---

## 🎫 05A — Domain: hoàn thiện máy trạng thái (thuần, không I/O)

**Mục tiêu:** một máy trạng thái một chiều, rõ ràng, phủ test đầy đủ trước khi có I/O.

### Phạm vi & file
- ✏️ `Domain/Entities/Appointment.cs` — ➕ `MarkAsDone()` (`Confirmed → Done`, sai trạng thái → `InvalidStatusTransition`). Rà lại guard `MarkAsNoShow` / `Cancel` cho nhất quán.
- ✏️ `Domain/Errors/AppointmentErrors.cs` — dùng lại `InvalidStatusTransition` / `CannotCancelFinishedAppointment` (thêm error mới chỉ khi cần).

### Bảng chuyển trạng thái hợp lệ (v1, một chiều)
| Từ \ Tới | Done | NoShow | Cancelled |
|---|---|---|---|
| **Confirmed** | ✅ | ✅ | ✅ |
| Done | ❌ | ❌ | ❌ |
| NoShow | ❌ | ❌ | ❌ |
| Cancelled | ❌ | ❌ | ❌ |

### Test (`FriseurBooking.Domain.Tests`)
- Confirmed → Done/NoShow/Cancelled: `Success`, status đổi đúng.
- Mọi transition từ Done/NoShow/Cancelled: `Failure` đúng `Error`, status **không đổi**.
- `Cancel()` từ Confirmed OK; từ Done/Cancelled → `CannotCancelFinishedAppointment`.

---

## 🎫 05B — Persistence + Application: ghi status trong 1 transaction

**Mục tiêu:** đổi trạng thái + (nếu NoShow) tăng đếm khách một cách **nguyên tử**.

### Phạm vi & file
- ✏️ `Application/Interfaces/IAppointmentRepository.cs` + `Infrastructure/Repositories/AppointmentRepository.cs` — ➕ `UpdateStatusAsync(Guid id, string status, IDbTransaction tx, CancellationToken ct)` (chỉ `SET status`, **không đụng 4 mốc giờ**).
- ✏️ `Application/Interfaces/ICustomerRepository.cs` + `Infrastructure/Repositories/CustomerRepository.cs` — ➕ `IncrementNoShowAsync(Guid customerId, IDbTransaction tx, CancellationToken ct)`.
- ✏️ `Application/Interfaces/IAppointmentService.cs` + `Application/Services/AppointmentService.cs` — ➕ `ChangeStatusAsync(Guid appointmentId, string target, CancellationToken ct)`:
  1. Mở transaction **Serializable**.
  2. Bốc aggregate (`Restore`) → gọi đúng domain method (`MarkAsDone` / `MarkAsNoShow` / `Cancel`); `Failure` → rollback, trả lý do.
  3. `UpdateStatusAsync`.
  4. **Nếu NoShow:** `IncrementNoShowAsync(customerId)` **trong cùng tx**.
  5. Commit; lỗi giữa chừng → rollback + rethrow (theo convention CLAUDE.md).

### Test (`FriseurBooking.Tests`, mock repo)
- Done → gọi `UpdateStatusAsync("Done")`, **không** tăng no-show.
- NoShow → `UpdateStatusAsync("NoShow")` **và** `IncrementNoShowAsync` đúng customerId.
- Cancel → `UpdateStatusAsync("Cancelled")`.
- Transition sai (ca đã Done) → `Failure`, **không** gọi repo update.
- Lỗi ở bước tăng no-show → rollback, không ghi status (verify không commit).

---

## 🎫 05C — UI lễ tân: nút thao tác trên Inspector cột phải + realtime

**Mục tiêu:** lễ tân đóng ca / đánh dấu bùng / hủy ngay trên Inspector cột phải, lưới cập nhật tức thì mọi máy.

### Phạm vi & file
- ✏️ `Components/Scheduler/AppointmentInspector.razor` — footer 3 nút **Fertig** (Done) / **Nicht erschienen** (NoShow) / **Stornieren** (Cancel) đã dựng sẵn dạng MOCK (`disabled`, chỉ hiện với ca `Confirmed`). Việc của 05C: **bỏ `disabled`**, trả màu về đậm, nối `@onclick` → handler Coordinator; ca đã chốt (Done/NoShow/Cancelled) tiếp tục **không render footer** (đã đúng sẵn).
  > ℹ️ Trước đây popup chi tiết là `AppointmentDetailPopup.razor` — đã **gỡ bỏ**, hợp nhất về Inspector cột phải (Grid + Sảnh chờ cùng một mô hình chọn `Coordinator.ShowDetail`).
- ✏️ `Components/Scheduler/SchedulerCoordinator.cs` — ➕ handler gọi `ChangeStatusAsync` theo **optimistic**: vá trạng thái tức thì → **snap-back** nếu server từ chối (mirror `ReassignAsync`) → `BroadcastAppointmentsChangedAsync` khi OK.
- ✏️ `SchedulerState` / `SchedulerVisuals` / `SchedulerBlock.razor` — **ẩn ca `Cancelled`** khỏi cột (Q2); da cho Done (mờ + tick) và NoShow (nhãn/gạch). Badge no-show khách tự cập nhật theo dữ liệu mới.

### Test (`FriseurBooking.Tests`)
- Coordinator status-change: optimistic đổi status tức thì + broadcast khi server OK; **snap-back** + `ErrorMessage` khi server `Failure`; không broadcast khi lỗi (theo harness `SchedulerCoordinatorReassignTests`).
- Ca `Cancelled` không xuất hiện trong `StaffColumns`.

---

## 🎫 05D — Khóa & regression

**Mục tiêu:** đảm bảo trạng thái cuối là ngõ cụt an toàn, không rò hành vi cũ.

### Phạm vi & test
- Khẳng định ca **không-Confirmed** không kéo-thả được: không gắn `data-draggable`; backend `AssignStaff`/`Reschedule` trả `InvalidStatusTransition` (đã có guard — thêm test chốt).
- Ẩn/không render nút thao tác cho ca đã chốt (Done/NoShow/Cancelled).
- Full suite xanh; cập nhật số test tổng.

---

## 📌 Ngoài phạm vi Ticket 05 (ghi nhận cho ticket sau)
- Hoàn tác trạng thái (undo) — có chủ đích **loại khỏi v1** (Q4).
- Walk-in (tạo ca tại quầy), khách tự hủy/đổi, thông báo email/SMS — các P0/P1 khác.
