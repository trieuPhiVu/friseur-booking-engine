# Ticket 07 — Thanh Điều hướng & Toolbar cho Live-Scheduler (kiểu Jira)

> **Bối cảnh nghiệp vụ:** Màn Live-Scheduler (`/scheduler`) là "bàn làm việc" của lễ tân suốt ca. Nhưng nó đang **thiếu khung điều hướng chuyên nghiệp**: toolbar chỉ là mấy nút ngày nhét inline trong page, không có đồng hồ giờ thật (dù cả engine chạy theo giờ Berlin), không biết SignalR còn kết nối hay đã rớt (mất live update mà không ai hay), không có nút tạo ca cho lễ tân, và toàn bộ màn lại bị bọc trong `NavMenu` **marketing** của landing page. Mục tiêu: dựng thanh điều hướng 2 tầng kiểu Jira (Global Nav + Board Toolbar) bám đúng Bộ Quy Chuẩn Thiết Kế đã chốt ở Ticket 06.
>
> **Spec thiết kế nguồn:** `.claude/DesignSystemSpec.md` (khung "thanh công cụ Jira" — xem [[ticket6-ui-refactor-designsystem]] 06K). **Ticket liên quan:** [[ticket5-status-lifecycle]] (filter Status sẽ ăn khớp), [[salon-ops-gaps]] (auth là P0 vận hành, chặn user-menu).

## 🎯 Mục tiêu tổng

1. **Tách toolbar** khỏi `SchedulerPage.razor` thành component riêng, style theo khung Jira (đồng bộ header cột thợ 06K).
2. **Lấp 3 gap P0 hiện hữu:** đồng hồ Berlin live, chỉ báo trạng thái kết nối SignalR, bộ đếm tải (Termine / Warteliste).
3. **Điều hướng 2 tầng** (P1): Global Nav (brand + tab module + search) trên layout RIÊNG cho scheduler — thoát khỏi NavMenu marketing.
4. Đặt nền cho các tính năng lớn (P2): tạo ca nhanh cho lễ tân, view tuần — nhưng **khoanh rõ scope** để không nuốt vào P0.
5. Giữ pattern dự án: component mỏng, màu qua `SchedulerVisuals`, class Tailwind literal, không đụng `BookingEngine`/`TimelineLayout` ở P0–P1.

---

## 🔍 Trạng thái codebase hiện tại (đã verify — file:line)

| Thành phần | Hiện tại | Ghi chú cho Ticket 07 |
|---|---|---|
| Trang host | `Components/Pages/SchedulerPage.razor` — `@page "/scheduler"`, render **InteractiveServer** (kế thừa từ `App.razor:21`) | Toolbar đang **inline** `SchedulerPage.razor:22-69` |
| Layout | Dùng chung `MainLayout` + `NavMenu` **marketing** (không có `@layout` override) | ➕ cần `SchedulerLayout` riêng (07B) |
| Điều hướng ngày | ✅ ĐÃ CÓ: nút lùi/tiến, `<input type="date">`, "Heute", refresh (`SchedulerPage.razor:22-69`); coordinator `GoToDateAsync`/`ShiftDayAsync`/`GoToTodayAsync`/`RefreshAsync` (`SchedulerCoordinator.cs:101-119`) | **Tách + style lại**, KHÔNG viết lại logic |
| Nạp dữ liệu | `GetDailyTimelineAsync(DateOnly, ct)` (`AppointmentService.cs:28`); repo `GetTimelineAppointmentsAsync(startUtc, endUtc)` **vốn nhận range** (`AppointmentRepository.cs:80`); guard `MaxScanRangeDays=7` chừa sẵn Weekly (`AppointmentService.cs:25-26`) | Backend range-ready; UI khóa 1 ngày |
| Đồng hồ Berlin | `IDateTimeProvider.GetBerlinNow()`; timer `SchedulerGrid.razor:148-159` đập **mỗi 30s** → `_currentTime` cho now-line (`:172`) | ❌ **Chưa hiển thị HH:mm** cho lễ tân |
| SignalR | Hub `Hubs/SchedulerHub.cs` (`/hubs/scheduler`, msg `AppointmentsChanged`); page subscribe `SchedulerPage.razor:128-143` với `WithAutomaticReconnect()` | ❌ **Không có UI trạng thái**; `Reconnecting/Reconnected/Closed` chưa handle; lỗi StartAsync bị nuốt (`:149-153`) |
| Tạo ca | Chỉ wizard **công khai** cho khách (`Components/Booking/`, `BookingCoordinator.ConfirmAndSubmitAsync` → `BookingService.CreateBookingAsync`); booking luôn vào Warteliste (`BookingService.cs:297` `UnassignedStaffId`) | ❌ **Không có nút/flow tạo ca cho lễ tân** (WalkIn/Internal) |
| View | Chỉ 1 ngày; `TimelineLayout.cs` hardcode `TotalBlocks=20`, `OpenHour=9`, bỏ thành phần NGÀY (`:27-28`); trục X = cột **thợ** | Woche = đổi mô hình trục → scope lớn |
| Auth | ❌ **KHÔNG có** (`AddAuthentication/[Authorize]/ClaimsPrincipal…` = rỗng); `/scheduler` mở công khai; không có khái niệm "lễ tân đang đăng nhập" | User-menu/phân quyền **bị chặn** |

---

## 🗺️ Lộ trình (roadmap) & thứ tự thực hiện

```
P0  ─ 07A  Board Toolbar nền tảng (tách + Jira + đồng hồ + kết nối + đếm tải)  ✅
P1  ─ 07B  Layout riêng + Global Nav (brand + tab + search)                    ✅
    └ 07C  Filter (Mitarbeiter / Status / Quelle) trên toolbar                 ✅
P2  ─ 07D  "Neuer Termin" — tạo ca nhanh cho lễ tân (WalkIn/Internal)
    └ 07E  View tuần (Woche)  ← có thể TÁCH ticket riêng
🔒  ─ (chặn)  User-menu + phân quyền route  ← phụ thuộc ticket Auth
```

Làm tuần tự; **07A giao được độc lập** và mang giá trị ngay. 07D/07E là scope lớn, chỉ mở khi P0–P1 ổn.

---

## 🎫 Lộ trình P0

### 07A — Board Toolbar nền tảng ✅ XONG
**Mục tiêu:** biến mớ nút inline thành một thanh công cụ Jira gọn, và lấp 3 gap sờ thấy ngay (giờ thật, kết nối, tải).

**Đã làm:**
- ✅ Tách toolbar inline → `Components/Scheduler/SchedulerToolbar.razor` (thuần trình bày: nhận state + bắn `EventCallback`, không giữ timer/logic ngày). Khung Jira `rounded-2xl border-slate-200 bg-white shadow-sm`.
- ✅ **1 timer 30s DUY NHẤT** dời từ `SchedulerGrid` lên `SchedulerPage`: `_currentTime` (offset Berlin) bơm xuống CẢ Toolbar (đồng hồ `HH:mm` font-mono) LẪN Grid (màu live + now-line). `SchedulerGrid` bỏ `@implements IDisposable`/`@inject Clock`/timer riêng → nhận `[Parameter] CurrentTime`.
- ✅ **Badge kết nối SignalR:** đăng ký `Reconnecting/Reconnected/Closed` + set theo kết quả `StartAsync` (trước bị nuốt) → enum `SignalRConnectionState` + `SchedulerVisuals.ConnectionBadge` (🟢 Live / 🟡 Verbinde… / 🔴 Getrennt). Timer dispose trong `DisposeAsync`.
- ✅ **Đếm tải:** "X Termine · Y warten" từ `State.Appointments.Count`/`State.InboxItems.Count`.
- ✅ **Shell trang sang slate:** `bg-[#FDFBF7]/#2D362E/#C97A63` (palette ấm cũ Ticket 06 chưa đụng) → `bg-slate-100`/`text-slate-800`; banner lỗi → rose. Nhãn ngày Đức đầy đủ ("Dienstag, 22. Juli 2026") ép culture `de-DE`.
- ✅ **Test:** +3 ca `ConnectionBadge` trong `SchedulerVisualsTokenTests` (41 ca token). Full suite **241 test xanh**; `dotnet build` LandingPage xanh.

**Phạm vi & file**
- ➕ `Components/Scheduler/SchedulerToolbar.razor` — component mới, nhận `[Parameter]`: `SelectedDate`, `CurrentTime`, `ConnectionState`, `TermineCount`, `WartenCount` + `EventCallback` cho lùi/tiến/chọn-ngày/hôm-nay/refresh. Bám khung Jira (`bg-white shadow-sm border-b border-slate-200 z-40`, đồng bộ 06K).
- ✏️ `Components/Pages/SchedulerPage.razor` — thay block inline `22-69` bằng `<SchedulerToolbar … />`; truyền state + nối lại callback về `Coordinator`.
- ✏️ **Đồng hồ Berlin:** hiển thị `HH:mm` (font-mono, đồng bộ token giờ). Nguồn: đưa `_currentTime` từ `SchedulerGrid` timer 30s lên (hoặc để `SchedulerPage` giữ 1 timer chung bơm xuống cả Grid lẫn Toolbar — tránh 2 timer). Kèm nhãn ngày Đức "Dienstag, 22. Juli 2026".
- ✏️ **Chỉ báo kết nối SignalR:** ở `SchedulerPage.razor:128-143` đăng ký `_hub.Reconnecting += …`, `Reconnected += …`, `Closed += …` → cập nhật 1 enum `SignalRState { Live, Reconnecting, Disconnected }` (bọc `InvokeAsync(StateHasChanged)`). Toolbar vẽ badge: 🟢 `Live` / 🟡 `Verbinde…` / 🔴 `Getrennt` (map nhãn+màu qua helper mới trong `SchedulerVisuals`). Xử lý luôn lỗi StartAsync đang bị nuốt (`:149-153`) → set `Disconnected`.
- ✏️ **Đếm tải:** "X Termine · Y warten" từ `state.StaffColumns`/`state.InboxItems` (đọc sẵn, chỉ hiển thị).

**Test**
- `SchedulerVisuals` helper mới cho SignalR state (mirror `SchedulerVisualsTokenTests`): mỗi state → đúng nhãn Đức + class.
- (Nếu tách được logic) unit test map ngày → nhãn Đức; smoke render toolbar.
- Full suite không vỡ; `dotnet build` xanh.

**Ngoài phạm vi 07A:** không đụng logic ngày (tái dùng nguyên coordinator), không thêm layout/nav, không tạo ca.

---

## 🎫 Lộ trình P1

### 07B — Layout riêng + Global Nav ✅ XONG
**Mục tiêu:** tách scheduler khỏi NavMenu marketing; dựng tầng điều hướng module.

**Đã làm:**
- ✅ `Components/Layout/SchedulerLayout.razor` — layout RIÊNG, 2 tầng kiểu Jira: **Global Nav** (cố định, không cuộn) + `<main>` là vùng cuộn DUY NHẤT. Shell `h-screen overflow-hidden` khóa body-scroll → Board Toolbar (07A) chỉ cần `sticky top-0` là dính chặt đỉnh vùng cuộn (không dội body). `SchedulerPage` khai `@layout SchedulerLayout`; bỏ `min-h-screen/bg` ở page để không tạo vùng cuộn thứ hai.
- ✅ **Global Nav:** brand/salon "Hung Style" (single-tenant hardcode; chừa chỗ branch-switcher), tab module `Tagesplan` (active) · Kunden · Services · Statistik (`disabled` + badge "Demnächst" — chưa có trang), **global search** ghi thẳng `SchedulerState.SetSearch`.
- ✅ **Search client-side (trong ngày đang xem):** `SchedulerState.SetSearch` + `MatchesSearch` (tên khách/ẩn-danh, SĐT, `BookingRef`, dịch vụ, tên thợ, case-insensitive) → `StaffColumns`/`InboxItems` tự lọc; `WartelisteCount` KHÔNG bị lọc (đếm tải cả ngày). Full-text cross-day để ticket sau.
- ✅ **Khung 2 vùng chuẩn hóa:** Grid `flex-1` + Warteliste phải (nới `w-72` → `w-80`); Toolbar 07A `sticky top-0`. KHÔNG dựng cột trái (chốt: giữ 2 vùng).
- ✅ **Test:** `SchedulerStateSearchTests` (7 ca) — lọc theo từ khóa trên cột + Sảnh chờ, dedup re-render, đếm tải không lọc.

### 07C — Filter trên Board Toolbar ✅ XONG
**Mục tiêu:** lễ tân lọc nhanh cột/ca — thuần client-side, không đụng query DB.

**Đã làm:**
- ✅ `Components/Scheduler/SchedulerFilter.razor` — 3 dropdown kiểu Jira: **Mitarbeiter** (ẩn/hiện nguyên CỘT thợ theo `Id`), **Status** (`Confirmed`/`Done`/`NoShow` — giấu Done/NoShow cho gọn, ăn khớp [[ticket5-status-lifecycle]]), **Quelle** (`Online`/`Phone`/`WalkIn`/`Internal`). Component tự `@inject SchedulerState` + mutate thẳng (mirror ô Search); đóng/mở bằng `_open` (không JS) + 1 backdrop trong suốt bắt click-ra-ngoài.
- ✅ **State lọc trong `SchedulerState`:** 3 tập ẩn (`_hiddenStaff`/`_hiddenStatuses`/`_hiddenSources`) — rỗng = hiện tất. `ToggleStaff/Status/Source`, `ClearFilters`, `HasActiveFilters`, `Hidden*Count`. `StaffColumns` áp Mitarbeiter (ẩn cột) + `MatchesFilters` (Status/Quelle trong cột); `InboxItems` áp Status/Quelle (Sảnh chờ không thuộc cột thợ). `WartelisteCount` vẫn KHÔNG bị lọc.
- ✅ **Nhãn/màu tái dùng `SchedulerVisuals`:** `StatusBadge` (pill trạng thái) + `SourceLabel` (nhãn nguồn Đức). Class Tailwind literal đầy đủ (purge-safe).
- ✅ Đặt trong vùng `sticky top-0` cùng Toolbar → cuộn lưới vẫn thấy filter.
- ✅ **Test:** `SchedulerStateFilterTests` (9 ca) — ẩn cột Mitarbeiter, giấu Status/Quelle trên cột lẫn Sảnh chờ, `WartelisteCount` không lọc, `ClearFilters` gỡ sạch, dedup re-render.

---

## 🎫 Lộ trình P2

### 07D — "Neuer Termin": tạo ca nhanh cho lễ tân (WalkIn/Internal)
**Mục tiêu:** nút "+ Neuer Termin" (CTA primary Jira) để lễ tân tạo ca tại quầy — hiện **chưa có**.
- Tái dùng `BookingService.CreateBookingAsync` (`BookingService.cs:136`) với `BookingSource = WalkIn/Internal`; ca mới vào Warteliste (như booking online) hoặc gán thẳng thợ.
- UI: mở popup gọn (chọn service + giờ + tên/SĐT khách) — cân nhắc tái dùng `Components/Booking/` wizard hay dựng popup lễ tân riêng (nhẹ hơn). **Cần chốt** (xem câu hỏi mở).
- ⚠️ Scope backend+UI đáng kể → là một chặng độc lập, không gộp P0.

### 07E — View tuần (Woche)  ← đề xuất TÁCH ticket riêng
- Backend gần sẵn (`GetTimelineAppointmentsAsync` nhận range; guard 7 ngày). **Rào cản chính:** `TimelineLayout.cs` khóa 1 ngày (`TotalBlocks/OpenHour`, bỏ NGÀY `:27-28`), trục X = thợ → view tuần cần đổi mô hình trục (ngày × thợ). Now-line/cutoff cũng chỉ so 1 ngày.
- Đề xuất: ghi nhận là **ticket riêng** (thay đổi toán layout lớn), toolbar 07A chỉ chừa sẵn chỗ nút `[Tag | Woche | Liste]` ở dạng `disabled`.

---

## 🔒 Bị chặn (blocked)
- **User-menu + phân quyền `/scheduler`**: chưa có hạ tầng auth (`AddAuthentication`/`[Authorize]` = rỗng, route mở công khai). Phụ thuộc một ticket Auth (P0 vận hành theo [[salon-ops-gaps]]). Toolbar chừa chỗ avatar user nhưng **không** dựng cho tới khi có auth.

---

## ❓ Câu hỏi mở cần chốt trước khi code
1. **Đồng hồ — 1 timer hay 2?** Đưa timer 30s hiện có của `SchedulerGrid` lên `SchedulerPage` để bơm xuống cả Grid + Toolbar (khuyến nghị, tránh trùng), hay để Toolbar giữ timer riêng?
2. **"Neuer Termin" (07D)** mở **popup lễ tân gọn tự dựng** hay **tái dùng wizard 3 bước** `Components/Booking/`? Ca tạo ra vào Warteliste hay gán thẳng thợ đang mở popup?
3. **View tuần (07E)** làm trong ticket này hay **tách ticket riêng** (khuyến nghị tách vì đụng `TimelineLayout`)?
4. **Layout riêng (07B)**: có muốn scheduler thoát hẳn NavMenu marketing ngay ở ticket này không, hay tạm chấp nhận dùng chung?

---

## 📌 Rủi ro & lưu ý kỹ thuật
- **Timer trùng:** thêm timer ở Toolbar mà không gỡ/không dùng chung dễ tạo 2 nguồn `StateHasChanged` lệch pha → ưu tiên 1 timer chung.
- **Tailwind purge:** class động (badge kết nối) phải literal đầy đủ trong `SchedulerVisuals` — không nội suy runtime.
- **Không đụng** `BookingEngine`/`TimelineLayout` ở P0–P1 (thuần trình bày + wiring UI).
- **InteractiveServer:** mọi state sống ở circuit server; đăng ký event `HubConnection` phải `Dispose` đúng (mirror timer dispose `SchedulerGrid.razor:203`).
