# Ticket 10 — 1-Chạm Tạo Lịch Walk-in Bất Kể Giờ Nào (Quick Walk-in Booking)

> **Bối cảnh nghiệp vụ:** Khách vãng lai bước vào tiệm giờ nào cũng có. Anh chủ/lễ tân đứng ở quầy với iPad cần **1 chạm là có ca** — không mở wizard 3 bước của khách online, không gõ dropdown giờ/thợ. Chạm thẳng ô trống trên lưới → chọn 1 chip dịch vụ phổ biến → (tuỳ ý ±15′) → Save. Nếu ca lọt vào pha **Ủ** của ca hoá chất đang chạy thì tự lồng (Eingeschoben); nếu đè pha active ca cũ thì **vẫn cho ghi** nhưng bật cờ cảnh báo trùng lịch để lễ tân tự chịu trách nhiệm. Đây là "boss là chân lý tại quầy".
>
> `CreateAppointmentModal.razor` hiện là **mockup chưa nối backend** — ticket này thay thế nó bằng luồng tạo ca thật.

## 🎯 Mục tiêu tổng

1. **Bắt click ô trống** trên `SchedulerGrid` → lấy `(StaffId, StartTime)` snap **15′** (mịn hơn lưới block 30′ của engine).
2. **QuickWalkinPopover** neo tại điểm chạm: 6-8 preset chip 1-chạm + nút Fast-adjust `[−15m]`/`[+15m]` chỉnh thời lượng **in-memory** trước khi Save.
3. **Feedback real-time** trên popover: tính overlap + max-available-duration **thuần client-side** (không round-trip DB) → 3 trạng thái Passt / Eingeschoben / Double-booked.
4. **An toàn engine:** biến động ±15′ tự vẽ đúng qua `TopPx/SpanPx` (phút tuyệt đối); Save vẫn re-validate trong **Serializable tx** làm chân lý cuối; ghi đúng `iswalkin=true` + `bookingsource='WalkIn'`.
5. Giữ pattern dự án: component chỉ inject `SchedulerState` + `SchedulerCoordinator`; logic tạo ca đi qua coordinator → Application service; Domain thuần + `Result`; broadcast SignalR sau khi ghi.

## 🚫 Ràng buộc

- **KHÔNG migration DB.** Cột `iswalkin BOOLEAN` (`Scripts0001:54`) và `bookingsource CHECK IN (…'WalkIn'…)` (`Scripts0006`) đã tồn tại — chỉ *ghi* vào chúng.
- Comment/console tiếng Việt; class Tailwind literal (purge-safe); màu lấy từ `SchedulerVisuals`.

## ✅ Chốt quyết định (phiên thiết kế)

| # | Quyết định | Ghi chú |
|---|---|---|
| Q1 | **Double-book → CHO GHI + cờ cảnh báo.** | `BookingContext=AdminOverride` bỏ qua L3/L7/L8 và hard-constraint trùng thợ; vẫn ghi. Card hiện Skin rose (`SurfaceClass` + `ReasonLabel(CustomerDoubleBooked)`). Popover cảnh báo real-time trước khi bấm. |
| Q2 | **Preset = Top-N theo `sortorder`.** | Repo đã `ORDER BY sortorder, name`. Lấy N (mặc định 8) dịch vụ đầu. Anh chủ chỉnh thứ tự = chỉnh chip. Zero query mới. |
| Q3 | **±15m cộng/bớt vào pha Service (active).** | Chỉnh thẳng `ServiceMinutes`. Với chip đơn pha (Cắt, Gội Sấy — không có Ủ) đây là toàn bộ thời lượng. Sàn = 15′, không âm. |
| Q4 | **Popover NEO tại điểm chạm.** | Absolute theo `AnchorTopPx/LeftPx`, auto-flip khi tràn mép viewport. |
| Q5 | **Lệch vai thợ → CHẶN HẲN (khác double-book).** | Cắt trên ghế `iscutting=false` / hóa chất trên `ischemical=false` là `StaffNotCapable` — hard-constraint mà **AdminOverride KHÔNG nới** (mirror `TargetStaffAllows`). Popover khoá Save + banner rose "Falscher Mitarbeiter", tránh ca "tạo rồi biến mất" khi server re-validate từ chối. Double-book (Q1) vẫn cho ghi; lệch vai thì không. |

---

## 🧠 Mô hình & thành phần

### Toạ độ → (StaffId, StartTime) — tái dùng mẫu drag-drop

Ô trống hiện **không có** `@onclick` (`SchedulerGrid.razor:118` chỉ có `data-staff-index`). Bổ sung theo đúng mẫu `dragDropEngine.js` + `SchedulerCoordinator.OnDrop`:

```csharp
// TimelineLayout.cs — engine layout hiện snap 30′ (BlockFromTopPx = floor(y/64)).
// Walk-in cần snap 15′ → bổ sung helper mới, KHÔNG đụng logic block 30′ cũ.
public static DateTime TimeFromClickY(DateOnly date, double y, TimeZoneInfo berlinTz)
{
    var rawMin  = Math.Max(0, y) / PixelsPerMinute;      // px → phút kể từ OpenHour (9h)
    var snapped = (int)(Math.Round(rawMin / 15.0) * 15); // snap 15′
    return StartOfMinute(date, OpenHour, snapped, berlinTz); // dựng DateTimeOffset Berlin, xử DST như StartOfBlock
}
```

```
[JSInvokable] SchedulerCoordinator.OnEmptySlotClickAsync(int staffIndex, double clickY, double anchorLeftPx)
  → StaffId  = State.StaffColumns[staffIndex].StaffId
  → Start    = TimelineLayout.TimeFromClickY(State.SelectedDate, clickY, berlinTz)
  → State.OpenWalkinDraft(new WalkinDraft(StaffId, Start, staffName, TopPx(Start), anchorLeftPx))
```

### `WalkinDraft` (state-object, giống `PendingReschedule`)

```csharp
// SchedulerState: WalkinDraft? WalkinDraft { get; }  (null = popover ẩn)
public record WalkinDraft(Guid StaffId, DateTime StartTime, string StaffName,
                          double AnchorTopPx, double AnchorLeftPx);
```

### Preset chip cần phân rã pha → DTO admin mới

`PublicServiceDto` **không** expose per-phase minutes. Thêm:

```csharp
// Application/DTOs/WalkinPresetDto.cs
public record WalkinPresetDto(
    Guid Id, string Name, int ServiceMinutes, int WaitingMinutes,
    int StylingMinutes, int BufferMinutes, bool IsChemical, bool IsCutting, string DisplayPrice)
{
    public int TotalMinutes => ServiceMinutes + WaitingMinutes + StylingMinutes + BufferMinutes;
}

// IPublicCatalogService.GetWalkinPresetsAsync(int take = 8)
//   → hairRepository.GetAllAsync() (đã ORDER BY sortorder) → Take(take) → map.
```

---

## ⚙️ Bộ não real-time — `WalkinSlotAnalyzer` (thuần, client-side)

Soi gương `TimelineLayout.ActiveSegments` + `FindWaitingHost` để **cùng chân lý** với engine layout. Chạy in-memory trên `SchedulerState.Appointments` lọc theo `WalkinDraft.StaffId` — mỗi lần đổi chip / ±15 chỉ tính lại struct này, **không gọi DB**.

```csharp
public readonly record struct WalkinFit(
    int   MaxActiveMinutes,  // tối đa cắm được trước pha ACTIVE ca kế (để gate nút +15 / cảnh báo)
    bool  LandsInWaiting,    // lọt trọn pha Ủ 1 ca cũ → IsNested (render lùi NestInsetPx=30)
    Guid? HostId,
    bool  OverlapsActive,    // đè pha active ca cũ → Skin double-booked
    int   OverflowMinutes);  // lố bao nhiêu phút vào active

public static class WalkinSlotAnalyzer
{
    public static WalkinFit Analyze(DateTime start, int minutes,
                                    IReadOnlyList<AppointmentTimelineDto> sameStaffNeighbors)
    {
        var end = start.AddMinutes(minutes);

        // 1) Host pha Ủ để lồng (đồng luật FindWaitingHost: WaitingEnd > ServiceEnd && start≥ServiceEnd && end≤WaitingEnd)
        var host = sameStaffNeighbors.FirstOrDefault(a =>
            a.WaitingEnd > a.ServiceEnd && start >= a.ServiceEnd && end <= a.WaitingEnd);

        // 2) Đoạn thợ BẬN thật = Service ∪ Styling (pha Ủ KHÔNG tính) — mirror ActiveSegments
        var active = sameStaffNeighbors
            .SelectMany(a => new[] { (a.StartTime, a.ServiceEnd), (a.WaitingEnd, a.EndTime) })
            .Where(s => s.Item2 > s.Item1).OrderBy(s => s.Item1).ToList();

        // 3) Cạnh active kế tiếp ≥ start → trần thời lượng
        DateTime? nextEdge = active.Where(s => s.Item1 >= start).Select(s => (DateTime?)s.Item1).FirstOrDefault();
        var ceiling  = host is { } h ? Min(h.WaitingEnd, nextEdge ?? h.WaitingEnd) : (nextEdge ?? CloseTime(start));
        var maxActive = Math.Max(0, (int)(ceiling - start).TotalMinutes);

        // 4) Đè pha active nào không? (bỏ qua chính host)
        var overflow = active.Where(s => !(host is { } hh && s.Item1 == hh.WaitingEnd))
                             .Sum(s => OverlapMinutes(start, end, s.Item1, s.Item2));

        return new WalkinFit(maxActive, host is not null && overflow == 0,
                             host?.AppointmentId, overflow > 0, overflow);
    }
}
```

**3 nhánh feedback ↦ `WalkinFit`:**

| Điều kiện | Banner | Card khi Save |
|---|---|---|
| `!OverlapsActive && !LandsInWaiting` | 🟢 `Passt — {MaxActiveMinutes}m frei` | thường |
| `!OverlapsActive && LandsInWaiting` | 🟡 `Wird eingeschoben (Einwirkzeit)` | `IsNested` (engine `PackLanesWithPhases` tự nhận vì `start≥ServiceEnd && end≤WaitingEnd`) |
| `OverlapsActive` | 🔴 `⚠ Überschneidet aktive Phase (+{OverflowMinutes}m)` | Skin rose `SurfaceClass` + `ReasonLabel(CustomerDoubleBooked)`; CTA đổi `bg-rose-600` "Trotzdem speichern" |

Nút `[+15m]` khi `_effectiveMinutes + 15 > MaxActiveMinutes` **vẫn cho bấm** nhưng banner nhảy sang 🔴 (Q1 cho ghi). Nút `[−15m]` sàn tại 15′.

---

## 🧩 Component `QuickWalkinPopover.razor` (Components/Scheduler/)

```
Parameters:
  WalkinDraft? Draft                                  // null = ẩn (pattern DragConfirmModal.Pending)
  IReadOnlyList<WalkinPresetDto> Presets
  IReadOnlyList<AppointmentTimelineDto> Neighbors     // ca cùng StaffId (State cấp sẵn)
  EventCallback<WalkinConfirmRequest> OnConfirm
  EventCallback OnCancel

@code:
  WalkinPresetDto? _selected;
  int _adjustDelta;                                   // bội số 15, reset khi đổi preset
  int _effectiveMinutes => (_selected?.TotalMinutes ?? 0) + _adjustDelta;
  WalkinFit _fit => WalkinSlotAnalyzer.Analyze(Draft!.StartTime, _effectiveMinutes, Neighbors);

UI (trong @if (Draft is { } d)):
  ├─ backdrop trong suốt bắt click-ngoài → OnCancel   (KHÔNG mờ toàn màn như modal — vì neo điểm chạm)
  ├─ card absolute @ (AnchorTopPx, AnchorLeftPx) + auto-flip; @onclick:stopPropagation
  │   ├─ Header: "Walk-in · {StaffName} · {StartTime:HH:mm}"
  │   ├─ Preset chips: @foreach → <button> (chọn = ring-2 ring-slate-900; badge ServiceAccent)
  │   ├─ Fast-adjust: [−15m]  <b>{_effectiveMinutes}m</b>  [+15m]
  │   ├─ Live banner theo _fit (3 nhánh trên)
  │   └─ CTA: [Speichern] bg-slate-900  |  nếu _fit.OverlapsActive → bg-rose-600
```

Ráp vào `SchedulerPage.razor` cạnh các modal cũ:
```razor
<QuickWalkinPopover Draft="State.WalkinDraft" Presets="State.WalkinPresets"
                    Neighbors="State.NeighborsFor(State.WalkinDraft?.StaffId)"
                    OnConfirm="req => Coordinator.CreateWalkinAsync(_pageToken, req)"
                    OnCancel="State.CloseWalkinDraft" />
```

---

## 🔌 Backend (không migration)

1. **`Appointment.CreateWalkIn(...)`** — factory clone `CreateNew` nhưng `isWalkIn: true` (`CreateNew` đang hardcode `false`, `Appointment.cs:93`). Giữ nguyên gác cổng invariant timeline.
2. **`AppointmentRepository.InsertAppointmentAsync`** — path walk-in set `bookingsource = 'WalkIn'` (hiện chưa set cột này khi tạo).
3. **`IBookingService.CreateWalkinBookingAsync(request)`** — clone pipeline `CreateBookingAsync` nhưng:
   - `BookingContext = AdminOverride` (thả L3/L7/L8);
   - **bỏ** chặn `HasCustomerOverlapAsync` / `StaffColumnBusy` → cho ghi double-book (Q1), chỉ log cảnh báo;
   - `TargetStaffId` = staff đã click (không auto-gán);
   - vẫn chạy trong **Serializable tx**; vẫn `AppointmentTimeSegment.CreateFromMinutes` (Service từ `_effectiveMinutes`).
4. **`SchedulerCoordinator.CreateWalkinAsync(pageToken, WalkinConfirmRequest)`** — gọi service (Result), optimistic thêm vào `State`, broadcast `SchedulerHub.AppointmentsChanged` (mẫu `BroadcastAppointmentsChangedAsync`), snap-back nếu `IsFailure`.
5. **JS interop** — bổ sung `dragDropEngine.js` (hoặc file mới) bắt `click`/`tap` trên vùng ô trống → `invokeMethodAsync('OnEmptySlotClickAsync', staffIndex, clickY, anchorLeftPx)`.

---

## 📦 Scope theo chặng (TDD từng bước)

| Chặng | Nội dung | Test chốt |
|---|---|---|
| **10A** | `TimeFromClickY` (snap 15′) + JS bắt click ô trống + `OnEmptySlotClickAsync` map `(StaffId, StartTime)` + `WalkinDraft` mở/đóng trên `SchedulerState`. | `TimelineLayoutTests`: click Y ↦ StartTime snap 15′ đúng (kể cả DST). |
| **10B** ✅ | `WalkinPresetDto` + `GetWalkinPresetsAsync(take)` Top-N sortorder. Bơm vào `SchedulerState.WalkinPresets`. | `GetWalkinPresets_ServiceTests` (8): đúng N, giữ thứ tự repo, phân rã pha, biên (rỗng/lỗi/take vượt/take≤0). |
| **10C** ✅ | `WalkinSlotAnalyzer` thuần + unit test 3 nhánh (Passt / Eingeschoben / Double-booked) + `MaxActiveMinutes`. | `WalkinSlotAnalyzerTests`: lồng pha Ủ, đè active, sát ca kế, sát giờ đóng. Đối chiếu số liệu với `PackLanesWithPhases`. |
| **10D** ✅ | `QuickWalkinPopover.razor` neo điểm chạm + chip + ±15 + banner live + CTA đổi màu + chặn lệch vai (Q5). Logic ±15 tách ra `WalkinEditState` thuần. Ráp vào `SchedulerGrid` (trong `[data-grid-area]`) ← `SchedulerPage`. | `WalkinEditStateTests` (10): chọn chip, ±15 sàn 15′, +15 không trần, đổi chip reset delta. Kiểm tay iPad phần render. |
| **10E** | `Appointment.CreateWalkIn` + repo `bookingsource='WalkIn'` + `CreateWalkinBookingAsync` (AdminOverride, cho double-book) + `SchedulerCoordinator.CreateWalkinAsync` + broadcast SignalR. | Service test: ghi `iswalkin=true`+`WalkIn`; double-book VẪN ghi; re-validate Serializable; máy khác nhận `AppointmentsChanged`. |

---

## ✔️ Acceptance Criteria

1. Chạm ô trống bất kỳ trên lưới → popover mở **tại điểm chạm** với đúng thợ + giờ (snap 15′).
2. Chạm 1 chip → tạo được ca chỉ với 1 chạm nữa (Save); không cần gõ giờ/thợ.
3. `[−15m]`/`[+15m]` đổi thời lượng in-memory, card tương lai vẽ đúng cao (`SpanPx` theo phút tuyệt đối), không lệch trục Y.
4. Ca lọt trọn pha Ủ ca hoá chất → tự render **Eingeschoben** (`IsNested`, lùi 30px), không báo trùng.
5. Ca đè pha active ca cũ → popover 🔴 cảnh báo `+{x}m` real-time; bấm "Trotzdem speichern" vẫn ghi và card hiện Skin rose double-booked.
6. Ca lưu có `iswalkin=true`, `bookingsource='WalkIn'`, badge "Walk-in" amber hiện đúng.
7. Máy khác đang mở cùng ngày tự reload qua SignalR.
8. Toàn bộ test cũ vẫn xanh; không có migration mới.

## 📌 Chi tiết triển khai (10A–10D — ĐÃ CODE) & còn lại 10E

> Trạng thái: **10A/10B/10C/10D xong**, build + test xanh (Domain 72 + Tests 226). Chỉ còn **10E persistence**.

### 10B — Preset backend (thứ tự & phân rã pha)
- `Application/DTOs/WalkinPresetDto.cs` — `record` phơi **từng pha** (`ServiceMinutes/WaitingMinutes/StylingMinutes/BufferMinutes` + `IsChemical/IsCutting/DisplayPrice`) + `TotalMinutes` computed. Khác `PublicServiceDto` (chỉ có tổng) vì popover cần chỉnh riêng pha Service (Q3) và Analyzer cần mốc pha.
- `IPublicCatalogService.GetWalkinPresetsAsync(int take = 8)`: gọi `hairRepository.GetAllAsync()` (đã `ORDER BY sortorder ASC, name…`) rồi **chỉ `.Take(N)` + map** — Top-N theo đúng thứ tự anh chủ đã sắp, **zero query mới**. `take ≤ 0 → rỗng` (chặn rác); repo lỗi → **propagate `Failure`** (không nuốt).
- Nạp **1 lần/phiên** qua `SchedulerCoordinator.EnsureWalkinPresetsAsync()` trong `InitializeAsync` (idempotent; lỗi repo → giữ rỗng, popover báo "Keine Dienste verfügbar" chứ không sập). Coordinator ctor **+1 dependency `IPublicCatalogService`**.

### 10D — Popover (neo, state, banner, chặn vai)
- **Vị trí render:** popover đặt **TRONG `[data-grid-area]`** (phần tử `position:relative`) chứ không ở page-level, vì `AnchorTopPx = TimelineLayout.TopPx(start)` và `AnchorLeftPx` là **toạ độ nội-dung của lưới**. Đặt ở đây thì `top/left` absolute khớp đúng ô đã chạm và **cuộn theo lưới**. Bọc `@if (WalkinDraft is …)` trong `SchedulerGrid` → **mỗi lần chạm ô mới = instance mới** (reset sạch state chỉnh sửa, `firstRender` chạy lại để focus ESC).
- **Đóng:** backdrop `fixed inset-0 z-40` bắt click-ngoài; card `absolute z-50` + `@onclick:stopPropagation`; **ESC** qua `_card.FocusAsync()` (firstRender) + `@onkeydown`. Đây là **pattern ESC đầu tiên** của dự án (trước giờ chỉ có backdrop/✕).
- **Auto-flip:** hiện chỉ **flip DỌC** thuần-CSS (`openUp` khi `AnchorTopPx > GridHeightPx*0.55` → `translateY(-100%)`), tránh tràn mép dưới. **Flip NGANG chưa làm** — cần đo viewport nên để JS refinement (đã ghi chú trong code).
- **State chỉnh sửa tách khỏi razor:** `WalkinEditState` (thuần, không I/O, unit-test không cần bUnit):
  - `SelectPreset` reset delta; `Increase()` **luôn cho tăng** (không trần — banner lo cảnh báo, Q1); `Decrease()` chặn tại **sàn pha Service 15′** (`CanDecrease = EffectiveServiceMinutes − 15 ≥ 15`).
  - Phân biệt **`EffectiveTotalMinutes`** (hiển thị + đưa vào `WalkinSlotAnalyzer`) vs **`EffectiveServiceMinutes`** (delta chỉ vào pha Service — đưa vào backend override ở 10E). Chip đơn pha thì hai số bằng nhau.
- **Banner LIVE** (`SchedulerVisuals.WalkinBannerInfo(WalkinFit)`): 🟢 emerald "Passt — {N}m frei" / 🟡 amber "Wird eingeschoben" / 🔴 rose "Überschneidet aktive Phase (+{x}m)". CTA đổi màu + nhãn "Trotzdem speichern" khi `OverlapsActive`.
- **Chặn lệch vai (Q5):** `WalkinDraft` mang thêm `StaffIsCutting/StaffIsChemical` (Coordinator bơm từ `AllStaff` khi chạm ô). Popover tính `_capabilityMismatch` (mirror `TargetStaffAllows`): preset cắt trên thợ không-cắt / hóa chất trên thợ không-hóa-chất → banner rose "Falscher Mitarbeiter" + **khoá Save**. Khác double-book: lệch vai là bất khả nên chặn hẳn.
- **Speichern (10D là seam):** `SchedulerCoordinator.CreateWalkinAsync(WalkinConfirmRequest, ct)` hiện **chỉ đóng popover + đẩy 1 dòng ActivityLog** "Walk-in angelegt". **Chưa ghi DB** — có sẵn `// TODO (10E)` đúng chỗ. `WalkinConfirmRequest(StaffId, StaffName, StartTime, Preset, EffectiveServiceMinutes, OverlapsActive)`.

### 10E — CÒN LẠI (persistence)
Thay phần stub trong `CreateWalkinAsync` bằng: `Appointment.CreateWalkIn(isWalkIn:true)` → repo insert set `bookingsource='WalkIn'` → `IBookingService.CreateWalkinBookingAsync` (`AdminOverride`, **cho double-book** nhưng **giữ hard-constraint vai thợ**, Serializable tx, pha Service từ `EffectiveServiceMinutes`) → optimistic add vào `state.Appointments` + `BroadcastAppointmentsChangedAsync`.

## 🔗 Liên quan

- Ticket-09 (per-staff engine) — `TargetStaffId`, `StaffCapability`, `AdminOverride` đã có sẵn để tái dùng.
- Ticket-08 (`DragConfirmModal` state-object pattern, ActivityLog — cân nhắc log walk-in).
- Ticket-06 (Color Restraint — `SchedulerVisuals` là nguồn màu/nhãn).
