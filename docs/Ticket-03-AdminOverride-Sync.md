# Ticket 03 — Phân lập Bối cảnh (Admin vs Online) & Đồng bộ Chân lý Client/Server

> **Bối cảnh nghiệp vụ:** 09:15 sáng. Chị Hóa vừa gọi báo trễ 30'. Anh Hưng mở màn Live-Dispatch, kéo ca 09:30 của khách sang cột khác để lấp chỗ, chấp nhận một khoảng hở 30' ngoài đời thực. Server **từ chối** với "TimeSlotOccupied" — dù ô đó trống trơn. Lý do: `BookingEngine.IsSlotValid` đang bắt Anh Chủ tuân **Luật 7 & 8 (chống phân mảnh)** như thể anh là khách đặt online. Đồng thời viền preview ở Client lại **xanh** (Client bỏ qua 7&8) → Client nói OK, Server nói KHÔNG → snap-back nháy khối, lễ tân hoang mang.

## 🎯 Mục tiêu tổng

1. **Phân lập bối cảnh:** một `BookingEngine` nhưng hai chế độ gác cổng — Online (cứng) vs Admin (thả lỏng).
2. **Đồng bộ 100% chân lý** giữa Client preview (`IsPreviewValid`) và Server (`IsSlotValid`): cùng luật, cùng kết quả, cùng lý do.
3. **Chuẩn hóa khối thời gian** (đã xong ở commit trước — chỉ cần phủ test).
4. **UX lý do lỗi:** viền đỏ kèm tooltip nói RÕ vì sao ("Trùng lịch khách X", "Quá tải ca sấy") thay vì báo chung chung.

## ✅ Chốt quyết định (phiên sáng nay)

| # | Quyết định | Ghi chú |
|---|---|---|
| Q1 | **Admin BỎ Luật 3 (Golden Hour) + Luật 7 & 8.** | Anh Chủ toàn quyền dời ca / lấp gap / chấp nhận hở 30'. |
| Q1 | **Admin GIỮ Luật 1, 2, 4, 5, 6.** | Cutoff quá khứ + giờ đóng cửa + Capacity thực tế (Cắt=1, Hóa chất=MaxParallel, Sấy≤3 thợ). Tooltip "Quá tải ca sấy" = L6 còn sống. |
| Q2 | **CustomerId-overlap đặt ở Application/Entity layer**, KHÔNG nhét vào `BookingEngine`. | Giữ `BookingEngine` thuần density-array (nguyên tắc CLAUDE.md: Domain pure/stateless). Client & Server dùng **chung 1 công thức interval-overlap**. |
| — | Online (Web): **1 lần đặt = 1 dịch vụ**, áp đủ 8 luật để giữ khung lịch đẹp. | Không đổi hành vi khách online. |
| 🔭 | Admin "thêm dịch vụ phát sinh / nới rộng thời gian" | **NGOÀI phạm vi Ticket 03** — ghi nhận cho ticket sau. |

---

## 🔍 Trạng thái codebase hiện tại (đã verify)

| Thành phần | Hiện tại | Cần đổi cho Ticket 03 |
|---|---|---|
| `BookingEngine.IsSlotValid(i, reqCtx, timeline)` → `bool` | 8 luật cứng, **không phân biệt bối cảnh**; trả `bool` | ➕ nhận bối cảnh; ➕ trả `ValidationReason` (enum) thay `bool` |
| `BookingRequestCtx` | `CutoffBlockIdx, DaysUntilBooking, ServiceTimeConfig, NewServiceSegment` | ➕ field `BookingContext Context` |
| Caller ONLINE | `BookingService.GetAvailableSlotsAsync` (L125), `CreateBookingAsync` (L239) | truyền `Context = SelfBooking` |
| Caller ADMIN | `AppointmentService.ReassignAndRescheduleAsync` (L196) | truyền `Context = AdminOverride`; ⚠️ đây chính là chỗ đang bug (áp L3/7/8 oan) |
| `AppointmentTimeSegment.CreateFromMinutes` | ✅ **đã Ceiling** pha Active (commit `62acf68`) | chỉ ➕ test khẳng định (35'/40' → 2 block) |
| Client `IsPreviewValid` → `bool` | đã bỏ L3/7/8, giữ close+cutoff+capacity+**va chạm 1 CỘT** | ➕ trả `ValidationReason`; ➕ overlap CustomerId **toàn salon** |
| Client `IsSlotFree` | chỉ quét `col.Items` (1 cột) | ⚠️ **thiếu**: khách A ở Cột 1 09:30 + kéo ca khác của A vào Cột 2 09:30 → hiện KHÔNG đỏ |
| `AppointmentPreview` record | `(StaffId, Start, Duration, bool IsValid)` | ➕ mang `ValidationReason` |
| `AppointmentTimeData` (feed `BuildTimelines`) | chỉ 4 mốc giờ + `IsChemical/IsCutting` — **không có CustomerId** | (không đụng — customer check đi đường Application/repo riêng) |
| Client `state.Appointments` | **có** đủ salon + `CustomerId` | tận dụng cho cross-column customer check |

**Nguồn bug bất đồng nhất:** Client (`SchedulerCoordinator.IsPreviewValid`) **đã** ngầm chạy chế độ Admin (bỏ L3/7/8), nhưng Server (`AppointmentService` → `IsSlotValid`) vẫn chạy full 8 luật. Ticket 03 = kéo Server về đúng chế độ Admin + bù CustomerId-overlap cho cả hai.

**Thứ tự thực hiện đề xuất:** `03A → 03B → 03C → 03D → 03E` (Domain trước, Server, Client, UX, test rounding cuối).

---

## 🎫 03A — Phân lập bối cảnh trong `BookingEngine` + trả `ValidationReason`

**Mục tiêu:** Một engine, hai chế độ. Đồng thời đổi `bool` → enum lý do để Server & Client nói chung ngôn ngữ.

### Phạm vi & file
- ➕ `Domain/Enums/BookingContext.cs` — `SelfBooking | AdminOverride`
- ➕ `Domain/Enums/ValidationReason.cs` — `Valid, PastCutoff, AfterClosingTime, GoldenHourViolation, CuttingLaneFull, ChemicalLaneFull, StaffPoolFull, CreatesDeadGap, FarFutureBigGap` (kèm `CustomerDoubleBooked` nếu gom về đây — xem 03B)
- ✏️ `Domain/Contexts/BookingRequestCtx.cs` — thêm `BookingContext Context`
- ✏️ `Domain/Services/BookingEngine.cs` — `IsSlotValid` trả `ValidationReason`; bọc L3, L7, L8 trong `if (ctx.Context == SelfBooking)`
- ✏️ callers: `BookingService` (2 chỗ, `SelfBooking`), `AppointmentService` (`AdminOverride`)

### Cơ chế
1. Mỗi `return false` hiện tại → đổi thành `return ValidationReason.<Lý do>`; cuối hàm `return ValidationReason.Valid`.
2. Ba khối L3 (golden-hour, dòng ~86), L7 (dòng ~121–144), L8 (dòng ~146–154) chỉ chạy khi `Context == SelfBooking`.
3. L1/L2 (cutoff, close) + L4/5/6 (capacity) chạy **mọi bối cảnh**.
4. Callers: `IsSlotValid(...) != ValidationReason.Valid` → fail. Server map reason → `Error` cụ thể (thay cho `TimeSlotOccupied` chung).

### Test (Domain.Tests)
- Admin: ca đứng cạnh gap 30' → `Valid` (trước đây `CreatesDeadGap`).
- Admin: ca ≥7 block đặt giữa ngày → `Valid` (bỏ golden-hour).
- Admin: vượt cap sấy (L6) → `StaffPoolFull` (vẫn chặn).
- Online: **giữ nguyên** toàn bộ hành vi cũ (regression 8 luật) — đây là lưới an toàn quan trọng nhất.

---

## 🎫 03B — Hard Constraint: Trùng lịch cùng 1 Khách (CustomerId overlap toàn salon)

**Mục tiêu:** 1 khách không thể xuất hiện 2 khối chồng giờ ở 2 cột thợ khác nhau. Áp **cả hai** bối cảnh.

### Nguyên tắc (Q2): chân lý ở Application/Entity, KHÔNG ở BookingEngine
Công thức chung, viết 1 lần mỗi phía, cùng semantics:
```
overlap = start < other.EndTime && end > other.StartTime
        && other.CustomerId == thisCustomerId
        && other.AppointmentId != thisAppointmentId   // loại chính nó
        && thisCustomerId != Guid.Empty               // BỎ QUA khách vô danh
```
> **Chốt khi code:** guard `Guid.Empty`. Khách vô danh / ca chưa gắn CustomerId thật (Empty) KHÔNG được gom thành "cùng 1 khách" → nếu không, mọi ca `Empty` sẽ trùng nhau. Server so trên UTC, end mới = `startUtc + (EndTime-StartTime)` (Reschedule bảo toàn độ dài); Client so trên `DateTimeOffset` của `state.Appointments`.

### Phạm vi & file — Server
- ➕ `IAppointmentRepository.HasCustomerOverlapAsync(customerId, startUtc, endUtc, excludeAppointmentId, tx, ct)` (query nằm **trong** Serializable tx của reassign)
- ✏️ `AppointmentService.ReassignAndRescheduleAsync` — sau bước re-validate slot (BƯỚC 7), thêm BƯỚC 7.5 gọi overlap check; fail → `AppointmentErrors.CustomerDoubleBooked` (➕ error mới).
- Áp dụng tương tự trong `BookingService.CreateBookingAsync` (khách online cũng không được self-double-book).

### Phạm vi & file — Client (mirror)
- ✏️ `SchedulerCoordinator.IsSlotFree` (hoặc tách `HasCustomerOverlap`): quét **`state.Appointments` toàn salon** theo công thức trên (không chỉ `col.Items`).
- Kết quả: khách A ở Cột 1 @09:30 → kéo ca khác của A vào Cột 2 @09:30 → **viền đỏ ngay tại chỗ**.

### Test
- Service test: reassign gây trùng khách → `CustomerDoubleBooked`, rollback, không `UpdateAppointmentAsync`.
- Service test: reassign chồng giờ **khác khách** → vẫn OK (không nhầm).
- Coordinator test: `IsPreviewValid` bật `CustomerDoubleBooked` khi khối đích trùng khách khác cột.

---

## 🎫 03C — Client `IsPreviewValid` trả `ValidationReason` + mirror Admin Override

**Mục tiêu:** Preview khớp 100% kết quả API; đồng thời cung cấp lý do cho tooltip (03D).

### Phạm vi & file
- ✏️ `SchedulerCoordinator.IsPreviewValid` → trả `ValidationReason` (dùng chung enum Domain của 03A).
- ✏️ `SchedulerState.AppointmentPreview` — thay `bool IsValid` bằng `ValidationReason Reason` (thêm computed `IsValid => Reason == Valid` để chỗ tô màu cũ không vỡ).
- ✏️ `OnPreviewMoved`, `OnDrop`, `ResolveEffectiveBlock` — truyền/đọc `Reason` thay `bool`.
- **Mirror bối cảnh:** Client CHỈ chạy tập luật Admin (close + cutoff + capacity + customer-overlap + column-collision) — trùng khít với `AdminOverride` phía server sau 03A. Không được thêm/bớt luật lệch server.

### Điểm neo phải giữ khớp
| Luật | Server (AdminOverride) | Client preview |
|---|---|---|
| Cutoff quá khứ | ✅ | ✅ (đã có, cutoff = block hiện tại, không lead-time) |
| Giờ đóng cửa | ✅ | ✅ (`FitsBeforeClose`) |
| Capacity L4/5/6 | ✅ | ✅ (`SalonCapacityAllows`) |
| Customer overlap | ✅ (03B) | ✅ (03B) |
| Va chạm cùng cột | (server đếm pool, không cấm chồng cột) | ✅ rule UX riêng client (giữ) |
| L3 / L7 / L8 | ❌ bỏ | ❌ bỏ |

---

## 🎫 03D — UX Tooltip Lý do + Smart Magnet Snap (giữ nguyên)

**Mục tiêu:** Viền đỏ biết nói.

### Phạm vi & file
- ➕ Helper map `ValidationReason` → chuỗi ngắn (Đức/Việt) cho tooltip:
  `CustomerDoubleBooked` → "Trùng lịch khách", `StaffPoolFull` → "Quá tải ca sấy", `CuttingLaneFull` → "Kẹt ghế cắt", `ChemicalLaneFull` → "Quá tải nhuộm", `AfterClosingTime` → "Quá giờ đóng cửa", `PastCutoff` → "Giờ đã trôi qua"…
- ✏️ Component preview/ghost — hiện tooltip theo `Preview.Reason` khi đỏ.
- ✏️ Snap-back (server reject) — dùng `ErrorInfo.Description` đã cụ thể hóa từ 03B để toast khớp tooltip.

### Magnet Snap — GIỮ NGUYÊN
- `ResolveEffectiveBlock` (ca Sảnh chờ hút về giờ gốc, chỉ nhả theo ngón tay khi ô gốc Hard Collision) **không đổi logic**, chỉ đổi kiểu trả của `IsPreviewValid` mà nó gọi (`!= Valid` thay `== false`).
- Test: ô gốc trùng khách → nhả theo ngón tay (không hút mù quáng vào ô đỏ).

---

## 🎫 03E — Chuẩn hóa khối thời gian (Ceiling) — CHỈ PHỦ TEST

**Trạng thái:** ✅ Code đã xong ở commit `62acf68` — `CreateFromMinutes` dùng `Math.Ceiling` cho pha Service & Styling, `Round` cho Waiting.

### Việc còn lại
- ➕ Test khẳng định: svc 35' → 2 block; svc 40' → 2 block (60'); 30' → 1; 31' → 2.
- ➕ Test đối xứng `CreateFromDateTimeBounds` (lịch cũ) vs `CreateFromMinutes` (khách mới) ra **cùng số block** → chống lệch mốc lúc `BuildTimelines`.

---

## 📊 Tiến độ

| Sub-ticket | Trạng thái |
|---|---|
| **03A** Phân lập bối cảnh + `ValidationReason` | ✅ **XONG** — enum `BookingContext`/`ValidationReason`; `BookingEngine.ValidateSlot` (reason) + `IsSlotValid` wrapper bool; L3/L7/L8 gate `SelfBooking`; `AppointmentService` → `AdminOverride` + map reason→Error; **62 Domain + 91 Service test xanh, build 0 lỗi** |
| **03B** CustomerId overlap (Server + Client) | ✅ **XONG** (commit `cd33e3c`): ➕ `IAppointmentRepository.HasCustomerOverlapAsync(customerId, startUtc, endUtc, excludeAppointmentId, tx, ct)` + impl (`SELECT EXISTS`, `status='Confirmed'`, chạy trong tx); `AppointmentService` BƯỚC 7.5 (exclude chính ca) + `BookingService.CreateBookingAsync` (exclude=null) → `CustomerDoubleBooked`; Client `SchedulerCoordinator.HasCustomerOverlap` quét `state.Appointments` toàn salon, **bỏ qua `Guid.Empty`**, cắm vào `IsPreviewValid`. **Test: 96 Service + 62 Domain xanh** (reassign trùng khách→chặn+no-update; chồng giờ khác khách→OK; online tự-trùng→chặn+no-insert; coordinator preview chéo cột đỏ/xanh). Mỗi test file gọi create/reassign phải có default mock `HasCustomerOverlapAsync→false` (Moq trả null cho `Result<bool>` un-setup → NRE). |
| **03C** Client `IsPreviewValid` trả reason + mirror | ✅ **XONG** (chưa commit): ➕ enum `ValidationReason.StaffColumnBusy` (CLIENT-ONLY — Server chỉ đếm pool toàn tiệm); `SchedulerCoordinator.IsPreviewValid`→ đổi tên **`EvaluatePreview`** trả `ValidationReason`, reorder khớp Server: **PastCutoff → AfterClosingTime → Cap(L4/5/6) → CustomerDoubleBooked → StaffColumnBusy**; `SalonCapacityAllows` trả `ValidationReason` (Chemical/Cutting/StaffPool, pha tràn giờ đóng→AfterClosingTime); `AppointmentPreview` record `bool IsValid`→`ValidationReason Reason` + computed `IsValid => Reason==Valid`; call-sites OnPreviewMoved/OnDrop/ResolveEffectiveBlock. **Test: +15 (mỗi reason + 3 priority-order), toàn solution 169 xanh (62 Domain + 107 Tests)** |
| **03D** Tooltip lý do + Magnet snap giữ nguyên | ✅ **XONG** (chưa commit): ➕ `SchedulerVisuals.ReasonLabel(ValidationReason)` → nhãn NGẮN **tiếng Đức** (khớp nghĩa `AppointmentErrors.FromReason` → tooltip lưới == toast snap-back); `SchedulerGrid.razor` bóng ma ĐỎ bơm chip `bg-red-600` lý do ngay giữa khối (bóng xanh không nhãn); snap-back toast **giữ nguyên** (`ReassignAsync` đã dùng `ErrorInfo.Description` cụ thể từ 03B); Magnet snap `ResolveEffectiveBlock` **KHÔNG đổi logic** (03C đã chuyển sang `== Valid`). **Test: +18 (`SchedulerVisualsReasonLabelTests`: Valid→rỗng, mọi lý do chặn có nhãn, 7 chuỗi Đức chốt), toàn solution 187 xanh (62 Domain + 125 Tests)** |
| **03E** Test rounding + wire SalonConfigConstants | ✅ **XONG** (chưa commit): test rounding cốt lõi đã có sẵn từ `62acf68` (`AppointmentTimeSegmentRoundingTests`), nay ➕ edge `31'→2 block` + theory ĐỐI XỨNG 2 factory (`CreateFromMinutes` vs `CreateFromDateTimeBounds`) ra cùng số block (chống lệch mốc `BuildTimelines`). **Trả nợ 03A:** wire `SalonConfigConstants` vào `BookingEngine` (literal `20/7/0/9/1/4/3/8` → hằng có tên: `TotalBlocksInDay`, `GoldenHourThresholdBlocks`, `MorningAnchorBlock`, `AfternoonAnchorBlock`, `DeadGapBlocks`, `SmallServiceMaxBlocks`, `FarBookingDaysThreshold`, `HugeGapBlocks`) + `TimelineLayout.TotalBlocks` → `SalonConfigConstants.TotalBlocksInDay` (const=const, single source Client/Server). Swap literal→hằng cùng giá trị → 0 đổi hành vi, regression xanh. **Test: 68 Domain + 125 Tests = 193 xanh, build 0 lỗi.** |

## ⚠️ Rủi ro & lưu ý
- **Đổi `IsSlotValid` `bool`→enum** đụng mọi test Domain hiện có → sửa call-site test là phần lớn công. Cân nhắc giữ overload `bool` mỏng gọi bản enum nếu muốn giảm nhiễu (không khuyến nghị lâu dài).
- **Customer-overlap 2 nơi** (repo query server + LINQ client) → nguy cơ drift. Bắt buộc chú thích cùng công thức + test cả hai phía để chốt bất biến.
- Giữ pattern múi giờ convert→sanitize→convert-back; overlap check ở server so trên **UTC** (start/end đã sanitize), client so trên `DateTimeOffset` của `state.Appointments`.
- Không đổi hành vi khách online (Ticket này chỉ nới cho Admin) — regression suite online là bắt buộc xanh.
