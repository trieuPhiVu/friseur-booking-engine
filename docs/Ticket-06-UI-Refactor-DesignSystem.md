# Ticket 06 — Refactor UI Bảng lịch sang "Jira Workstation + Slack Channel" (Color Restraint System)

> **Mục tiêu:** Thay bảng màu salon ấm (kem/rêu/đất-nung, hex tự chế rải khắp nơi) bằng **Bộ Quy Chuẩn Thiết Kế tiết chế** (slate/white + accent border theo loại dịch vụ). Chuẩn hoá typography, touch-target iPad và thang z-index TRƯỚC khi làm Ticket 05 (Status Lifecycle) — để 05 chỉ việc gắn hành vi lên nền UI đã sạch.
>
> **Spec nguồn (đã chốt):** [`.claude/DesignSystemSpec.md`](../.claude/DesignSystemSpec.md). Tài liệu này là bản dịch spec → hiện trạng code → sub-tasks.

---

## 1. Rà soát hiện trạng (findings)

Các file UI liên quan và vướng mắc phát hiện được:

| File | Vai trò | Vướng gì hiện tại |
|------|---------|-------------------|
| `wwwroot/css/app.tailwind.css` | Nguồn Tailwind v4 (CSS-first) | Chỉ khai `--font-title`/`--font-sans` (Satoshi/Clash). **Chưa có token màu hệ thống, chưa có `--font-mono`.** Modal/reconnect hardcode màu kem `#FDFBF7`, rêu `#2D362E`. |
| `Components/Scheduler/SchedulerGrid.razor` | Lưới Đề-các (trục Y giờ, trục X thợ) | Nền + viền hardcode `#FDFBF7`/`#E4DDD0`. Header cột thợ chỉ có tên+chức danh — **thiếu avatar / dot online / capacity bar (Slack style)**. Vạch "now" màu đất-nung `#C97A63` (spec: rose-500). Ghost preview dùng emerald/red (spec: teal/rose). |
| `Components/Scheduler/SchedulerBlock.razor` | Khối 1 ca trên lưới | ⚠️ **Điểm nóng nhất.** Màu thẻ do `GetLiveStatusClass()` quyết theo *thời gian*: đang trong giờ → **cả thẻ đen rêu** `#2D362E`, ngoài giờ → beige `#F3EFE6`. **Không có accent-border theo loại dịch vụ. Không phản ánh Status** (Done/NoShow/Cancelled trông y hệt Confirmed). Pha Warten dùng `bg-white/10` (chỉ đọc được vì nền thẻ đang tối — sẽ mù khi đổi sang nền trắng). Sàn chiều cao 22px < **44px touch-target iPad**. Mốc giờ `text-[10px] tabular-nums` chưa `font-mono`. |
| `Components/Scheduler/AppointmentDetailPopup.razor` | Popup chi tiết read-only | Toàn bộ nền/viền hardcode kem-rêu-đất-nung. Badge status/source lấy từ `SchedulerVisuals` (emerald/stone/red — lệch palette slate mới). z-50 (đúng). |
| `Components/Scheduler/SchedulerVisuals.cs` | Gom màu/nhãn tập trung | `BlockAccent()` (màu theo loại dịch vụ) **là code chết — `SchedulerBlock` KHÔNG gọi**. `StatusDim()` cũng chưa dùng. Badge palette cũ. Đây là chỗ nên trở thành **single source of truth** cho token màu mới. |
| `Components/Scheduler/TimelineLayout.cs` | Toán toạ độ (pure) | Không màu — giữ nguyên. `BlockHeightPx=64`, sàn 22px trong `SchedulerGrid.BlockPositionStyle` cần nâng ⟶ `min-h-[44px]`. |

### Vấn đề gốc (root causes)
1. **Màu rải rác dạng hex tự chế (`bg-[#...]`)** trong 4 file → không có nguồn chân lý, đổi theme phải sửa nhiều nơi, dễ lệch.
2. **Ngữ nghĩa thẻ đang "1 chiều" theo thời gian** (live/overdue), trong khi spec mới tách **2 trục độc lập**: (a) *loại dịch vụ* = accent-border trái, (b) *trạng thái* = nền chìm + chip. Đây là thay đổi mô hình, không chỉ đổi màu.
3. **Status chưa được thể hiện trên lưới** — đây vừa là gap UI vừa là tiền đề bắt buộc cho Ticket 05.
4. **Touch-target & z-index chưa chuẩn hoá** cho iPad công cộng.

---

## 2. Bộ Quy Chuẩn chốt (tóm tắt để tra nhanh)

### 🎨 Màu
| Vùng | Class |
|------|-------|
| Canvas chính | `bg-slate-100` |
| Nền cột thợ (elevation-fix) | `bg-slate-200/50` (sẫm hơn 1 tông cho thẻ nổi) · ranh giới `border-r border-slate-300/80` |
| Header cột thợ (sticky) | `bg-white shadow-sm border-b-2 border-slate-300 z-40` (thanh công cụ Jira) |
| Thẻ ca (chưa xong) | `bg-white` · `border border-slate-300/90` · `shadow-sm hover:shadow-md` |
| Accent trái 4px — Cắt/Tạo kiểu | `border-l-4 border-l-blue-600` |
| Accent trái 4px — Hoá chất | `border-l-4 border-l-purple-600` |
| Accent trái 4px — Dưỡng/Gội/Sấy | `border-l-4 border-l-teal-500` |
| Active Phase | `bg-purple-50/60 text-purple-950 font-medium` |
| Waiting Phase (Ủ) | `bg-slate-100/90 text-slate-600 border border-dashed border-slate-300` + icon ⏳ |
| Ca Lồng (IsNested) | `mx-1.5 bg-amber-50/90 border-2 border-dashed border-amber-400 text-amber-950 shadow-md` |
| Done/Fertig | `bg-slate-50/80 opacity-60 border-slate-200` + chip `✓ Fertig` (`bg-slate-200 text-slate-700`) |
| No-Show | `bg-rose-50/80 border-rose-300 opacity-70` + chip `🚫 No-Show` (`bg-rose-100 text-rose-800`) |
| Conflict | `border-2 border-rose-500 bg-rose-50/40` |
| **Live (đang diễn ra)** | `ring-2 ring-blue-500` (nhẹ, KHÔNG nhuộm nền — xem Quyết định Q3) |

### 🔤 Typography & touch
- Chữ: `font-sans` (**Satoshi** — giữ nguyên toàn app) · Mốc giờ: `font-mono font-medium text-[11px] text-slate-500`.
- Tên khách: `font-bold text-slate-800 text-xs truncate` (iPad) → `sm:text-sm` (laptop).
- Min-height thẻ: `min-h-[44px]`. Padding: `p-1.5` (tablet) → `sm:p-2.5` (laptop).
- Micro-interaction: `active:scale-[0.98] transition-transform duration-75 cursor-pointer`.

### 🏗️ Thang Z-Index (Elevation)
`Grid z-0` → `Base card z-10` → `Nested card z-20` → `Now-indicator / Drag ghost z-30` → `Sticky header z-40` → `Modal z-50`.

> ⚠️ Hiện `SchedulerGrid` để **sticky header `z-30`** và **now-line `z-10`** → phải bơm lại: header → `z-40`, now-line → `z-30`.

---

## 3. Chiến lược kiến trúc (cách làm cho đúng, không chỉ thay hex)

**Nguyên tắc: tập trung token, mỏng hoá razor.** Biến `SchedulerVisuals.cs` thành nguồn chân lý duy nhất cho lớp màu, razor chỉ gọi hàm.

1. **`SchedulerVisuals` = design tokens.** Viết lại/bổ sung các hàm thuần trả class Tailwind:
   - `ServiceAccent(dto)` → `border-l-4 border-l-{blue-600|purple-600|teal-500}` theo `IsCutting`/`IsChemical`/else. (Thay `BlockAccent` cũ — xoá code chết.)
   - `SurfaceClass(dto, currentTime)` → chọn nền theo **Status trước, thời gian sau**: NoShow (rose chìm), Done (slate chìm), Confirmed+overdue (conflict rose viền), Confirmed đang-diễn-ra (`bg-white ring-2 ring-blue-500`), Confirmed thường (`bg-white`). (Cancelled ẩn khỏi lưới — thuộc Ticket 05, ticket này để `bg-white` mặc định.)
   - `StatusChip(status)` → `(icon+label, chipClass)` cho chip góc (`✓ Fertig`, `🚫 No-Show`).
   - Cập nhật `StatusBadge`/`SourceBadge` sang palette slate/blue/purple/teal.
   - Có thể tách hằng chuỗi class dùng lại (canvas/column/nowline...) để Grid gọi.
2. **`app.tailwind.css`:** thêm `--font-mono` (stack mono hệ thống). Giữ `--font-sans` (Satoshi) làm chữ chính.
3. **Tách 2 trục ngữ nghĩa trong `SchedulerBlock`:** left-accent (loại dịch vụ) độc lập với surface (trạng thái/thời gian). Bỏ mô hình "cả thẻ đen khi live".
4. **Nền trắng → pha Warten phải đổi:** `bg-white/10` không còn đọc được ⟹ chuyển Waiting sang `bg-slate-100/90 border-dashed` + ⏳; Active sang `bg-purple-50/60`.
5. **Giữ nguyên toàn bộ toán `TimelineLayout`** (toạ độ pure) — refactor này thuần trình bày, không đụng logic đặt lịch/lane. Chỉ nâng sàn chiều cao 22px → 44px.

---

## 4. Sub-tasks (scope chốt: **06A → 06F thuần-UI**, rồi **06H polish density** ở cuối; 06G tách ticket riêng)

### 06A — Design tokens tập trung (`SchedulerVisuals` + `app.tailwind.css`)
- Thêm `--font-mono`.
- Viết `ServiceAccent`, `SurfaceClass`, `StatusChip`; cập nhật `StatusBadge`/`SourceBadge`; xoá `BlockAccent` chết.
- **Test:** cập nhật/thêm unit test cho các hàm map (mirror `SchedulerVisualsReasonLabelTests`) — mỗi Status/loại DV → đúng class.

### 06B — `SchedulerGrid` canvas + thang z-index + now-line
- Canvas `bg-slate-100`; cột `bg-slate-50/70` + `border-slate-200/80`; đường kẻ block sang slate.
- Sticky header `z-30 → z-40`; now-line `z-10 → z-30`, đổi màu `bg-rose-500`.
- Ghost preview: valid → teal, invalid → `border-rose-500 bg-rose-50/40` (đồng bộ Conflict); nhãn lý do đỏ giữ.
- Nâng sàn chiều cao khối `Math.Max(22,…)` → **44** trong `BlockPositionStyle` (đảm bảo `min-h-[44px]`).

### 06C — `SchedulerBlock` surface + accent + phase (trái tim refactor)
- Thẻ nền `bg-white` + `border-slate-200 shadow-sm hover:shadow-md`, **left-accent 4px** theo loại DV.
- Active phase `bg-purple-50/60 text-purple-950`; Waiting `bg-slate-100/90 border-dashed border-slate-300` + ⏳; Styling label slate.
- Tên khách `font-bold text-slate-800 text-xs sm:text-sm truncate`; giờ `font-mono text-[11px] text-slate-500`.
- Padding `p-1.5 sm:p-2.5`; `active:scale-[0.98] transition-transform duration-75 cursor-pointer`; `min-h-[44px]`.
- **Live:** ca đang trong khung giờ hiện tại → `ring-2 ring-blue-500` (bỏ hẳn nhuộm-đen cũ).

### 06D — Trạng thái trên lưới: Conflict + Done + No-Show (bản UI, tiền đề Ticket 05)
- Done: `bg-slate-50/80 opacity-60` + chip `✓ Fertig`. No-Show: `bg-rose-50/80 border-rose-300 opacity-70` + chip `🚫 No-Show`. Conflict: `border-2 border-rose-500 bg-rose-50/40` (thay `GetOverdueClass` đất-nung).
- Dùng `StatusChip`/`SurfaceClass` từ 06A — giữ ranh giới với hành vi (đổi status) sẽ do Ticket 05 làm.

### 06E — Ca Lồng (IsNested) tương phản trên nền Ủ xám
- `mx-1.5 bg-amber-50/90 border-2 border-dashed border-amber-400 text-amber-950 shadow-md z-20`.
- Nhãn góc "Eingeschoben" giữ, đổi từ đất-nung sang amber. Đồng bộ ghost lồng trong `SchedulerGrid`.

### 06F — `AppointmentDetailPopup` sang palette slate
- Overlay `bg-slate-900/40`; thẻ `bg-white border-slate-200`; header `bg-slate-50`; link SĐT `text-blue-600`; badge dùng token 06A. Giữ `z-50`, dvh, safe-area.

### 06H — Card Density & Content (pass polish CUỐI, làm SAU 06D–06F) ✅ XONG
> Gom các ý "card cô đọng / chắc nịch" để làm một lần cho đồng bộ, tránh sửa góc phải & inset nhiều lượt.
> **Quyết định thẩm mỹ (user chốt):** (a) CÓ avatar tròn viết tắt trên mọi card; (b) source hiện = icon nhỏ góc phải trên card Confirmed; (c) nhãn pha dùng **tiếng Đức** (đồng bộ Warten/Styling/Eingeschoben cũ) — KHÔNG dùng bản Việt trong dự thảo.
- ✅ **Thụt lề card khỏi vách cột:** qua **toán vị trí** trong `BlockPositionStyle` — base `CardInsetPx=6` (thay khe 2px của `BlockGapPx/2` cũ); ca lồng nâng `NestInsetPx 6→12` để amber vẫn nổi "khung" trong host. Bóng ma preview đồng bộ: base `inset-x-1.5`, lồng `inset-x-3`.
- ✅ **Bo góc + bóng:** nâng `rounded-[4px]`→`rounded-lg` (card + ghost preview); `shadow-sm hover:shadow-md` giữ từ 06C.
- ✅ **Cụm góc trên phải (loại trừ nhau qua if/else):** ca lồng → `Eingeschoben`; Done/NoShow → chip số-phận (06D); còn lại (Confirmed) → **icon nguồn** `SourceGridIcon` (`🌐 Online` / `📞 Direkt`). Mốc giờ chừa `pr-6` để không chui dưới góc.
- ✅ **Dòng tên khách:** avatar tròn viết tắt (`SchedulerVisuals.Initials` suy TỪ `MaskedCustomerName`, VD "Alex M."→"AM") + tên `font-bold text-slate-800`.
  - ✅ **GDPR:** card lưới chỉ dùng `MaskedCustomerName`, KHÔNG có SĐT (SĐT chỉ trong popup nội bộ 06F).
- ✅ **Warten cô đọng:** `bg-slate-100/90 border-y border-dashed border-slate-300 px-1` + `⏳ Einwirkzeit (@waitMin Min) – frei` (thời lượng thật tính từ WaitingEnd−ServiceEnd).
- ✅ **Test:** thêm ca cho `SourceGridIcon` (Online↔Direkt) + `Initials` (mask→viết tắt) trong `SchedulerVisualsTokenTests`. 225 test xanh.

### ~~06G — Header cột thợ kiểu Slack (avatar + dot + capacity bar)~~ → **TÁCH TICKET RIÊNG**
- Cần dữ liệu mới (avatar URL, sức chứa) mà `StaffColumn` chưa có → đụng repo/DTO, ra ngoài phạm vi "thuần-UI" của Ticket 06. Ghi nhận làm sau.

### 06I — Bám sát `DesignSystemSpec` từng dòng + dứt điểm lỗi render mốc giờ ✅ XONG
> Pass rà lại `SchedulerBlock` theo spec iPad Native và xử lý 2 lỗi trình bày phát hiện khi kiểm mắt.
- ✅ **Accent Bar dạng pill thụt-vào:** đổi thanh accent từ dán mép full-height sang `absolute left-1 top-1.5 bottom-1.5 w-[4px] rounded-full` (đúng spec §1, vạch nổi tách mép). Padding nội dung `pl-3 → pl-2.5` để chừa vạch.
- ✅ **ServiceName ở CẢ 2 nhánh:** chuyển dòng mô tả tổng dịch vụ vào `Header()` dùng chung (`<p class="mb-1 mt-0.5 truncate text-[10px] font-normal text-slate-500">`) — trước đây ca **đa pha bị thiếu** (vi phạm spec §3). Bỏ bản lặp `text-[11px]` ở nhánh ca đơn.
- ✅ **Đồng bộ token pha active:** `bg-fuchsia-100/70 text-fuchsia-900 → bg-fuchsia-50/70 text-fuchsia-950`; tên pha `font-bold → font-semibold` (spec §4).
- ✅ **Fix chèn đè mốc giờ (ca 09:00–10:15):** mỗi Phase Pill về `flex min-h-[22px] items-center justify-between px-1.5 py-0.5`; mốc giờ góc phải gộp về **1 dòng nghèo** `HH:mm–HH:mm` (bỏ 2 `<span class="block">` xếp dọc gây trào `overflow`).
- ✅ **Compact Mode (ca < 30', vd 11:30–11:50):** thêm `IsCompact => (EndTime−StartTime) < 30 phút`; render nhánh ưu tiên cao nhất — 1 dòng ngang canh giữa `flex items-center gap-1.5 truncate pr-10 text-[11px]` (giờ mono + viết-tắt màu theo `AvatarColor` + tên khách truncate). Ca ≥ 30' giữ layout 3 dòng / multi-phase.
- ✅ **Test:** `SchedulerVisualsTokenTests` cập nhật cho `AvatarColor`/`SourceLabel`/`ServiceAccent` (fuchsia) — 38 test xanh.

### 06J — `SchedulerInboxCard` (Sảnh chờ) bám cùng ngôn ngữ với `SchedulerBlock` ✅ XONG
> Thẻ Warteliste vẫn kẹt design cũ (`rounded-[4px]`, badge nguồn/status nhiều màu sky/violet/amber, không accent, không avatar, không giá, hover-lift `duration-200`) trong khi lưới đã sang hệ slate/white 06C–06I → Sảnh chờ & Lưới đọc như 2 app khác nhau. Pass này đồng bộ **bằng cách gọi lại đúng helper `SchedulerVisuals`** (đổi 1 chỗ, 2 nơi khớp) — không thêm token mới.
- ✅ **Vỏ thẻ:** `rounded-[4px] → rounded-2xl` + `overflow-hidden`; nền `CardSkin()` = literal nhánh mặc định `SurfaceClass` (`shadow-xs bg-white border border-slate-200/80`) + `StatusDim` làm chìm Done/NoShow. Sảnh chờ là ca CHƯA gán/CHƯA tới giờ nên KHÔNG tô live/lố-giờ theo trục thời gian (không nhận `CurrentTime`).
- ✅ **Accent Bar loại-DV:** thêm dải pill dọc `absolute left-1 top-1.5 bottom-1.5 w-[4px] rounded-full` qua `ServiceAccent` (đồng nhất khối lưới); nội dung bọc trong `div py-1.5 pl-3 pr-2` chừa vạch.
- ✅ **Header:** mốc giờ `font-mono tabular-nums text-[13px] font-black` + `(X Min)` tổng phút; **avatar viết-tắt** màu-theo-tên (`AvatarColor`/`Initials`) + tên đã ẩn danh; dòng dịch vụ `text-[10px] text-slate-500` + **giá** `font-mono` phải (trước đây thiếu).
- ✅ **Cụm góc (loại trừ qua if/else, mirror khối lưới):** Done/NoShow → `StatusChip`; Confirmed → pill nguồn slate `SourceGridIcon` (🌐/📞) + `SourceLabel` (thay `SourceBadge` nhiều màu cũ).
- ✅ **Motion:** `duration-200` hover-lift → `duration-75` + `active:scale-[0.98] active:shadow-sm` + `hover:shadow-md`; `focus:ring` → `focus-visible:ring` (chỉ hiện cho bàn phím, không chọi touch).
- ✅ **Drag:** `data-draggable` → **chỉ ca Confirmed** (mirror guard backend `AssignStaff` & `SchedulerBlock`); `touch-action:none` chỉ gắn khi kéo được.
- ✅ **Giữ nguyên phần riêng của Sảnh chờ:** tối ưu change-detection per-thẻ (`OnParametersSet`/`ShouldRender`, nay precompute thêm `_statusChip`/`_srcIcon`/`_srcLabel`/`_totalMin`), badge cảnh báo **No-Show** (đổi sang chip `rounded-md` mới).
- ⚠️ **Đổi hành vi có chủ đích:** bỏ badge "Bestätigt" hiện mọi thẻ → Confirmed dùng pill nguồn (giống lưới: nằm ở Sảnh chờ ≈ đã xác nhận); Done/NoShow vẫn có chip số-phận riêng.
- ✅ `dotnet build` LandingPage xanh (Tailwind tự biên dịch lại). `SourceBadge`/`StatusBadge` cũ vẫn còn dùng ở `AppointmentDetailPopup` → không thành code chết.

### 06K — Staff Header: giữ khung Jira, thêm avatar (hybrid) ✅ XONG
> Header cột thợ chỉ có tên + chức danh (chữ hoa tracking-wider) → thiếu điểm neo thị giác, lệch tông với card (đã có avatar viết-tắt từ 06H). Pass này thêm avatar cho header **mà không phá** định danh "thanh công cụ Jira" đã chốt (06B / spec §2).
> **Quyết định (user chốt):** GIỮ khung Jira (không đổi sang "Apple flat" `backdrop-blur`) — nên **KHÔNG đụng `DesignSystemSpec.md`** (dòng header spec vẫn đúng). Chỉ đổi ruột cột.
- ✅ **Khung Jira giữ nguyên:** `sticky top-0 z-40 border-b-2 border-slate-300 bg-white shadow-sm` (không translucent/blur).
- ✅ **Ruột cột → layout avatar:** `flex items-center gap-2` — trái là avatar viết-tắt `font-mono text-sm font-black` màu-theo-tên qua `AvatarColor(col.Name)`/`Initials(col.Name)` (DÙNG CHUNG helper với card khách → 2 vùng khớp tông); phải là cụm dọc tên thợ (`text-xs font-bold text-slate-800`) + tên ghế/chức danh (`text-[10px] font-normal text-slate-400`, bỏ uppercase tracking-wider cũ). Padding `px-2 → px-3`.
- ✅ **GDPR:** `Initials`/`AvatarColor` vốn cho tên khách đã-ẩn-danh, nay nhận thẳng `col.Name` — tên thợ là dữ liệu công khai (không như tên khách) nên không vướng; màu avatar thuần trang trí.
- ✅ `dotnet build` LandingPage xanh (Tailwind tự biên dịch lại).

---

## 5. Quyết định đã chốt (Decisions)
- **Q1 — Font:** ✅ **Giữ Satoshi** làm `font-sans` chính toàn app. Chỉ **bổ sung stack `font-mono`** cho mốc thời gian.
- **Q2 — Scope:** ✅ **Khoanh 06A → 06F thuần-UI** (không đụng repo/backend). **Tách 06G** (Slack header data) sang ticket riêng.
- **Q3 — Live card:** ✅ **Bỏ hẳn** hiệu ứng nhuộm-đen cả thẻ. Ca đang diễn ra chỉ dùng **`ring-2 ring-blue-500`** nhẹ; nhận biết thời gian thực dựa vào **now-line**.

## 6. Rủi ro & lưu ý kỹ thuật
- **Tailwind purge:** class động sinh từ chuỗi C# phải là **literal đầy đủ** để `@source` quét được — không ghép `border-l-{x}` bằng nội suy runtime. Giữ chuỗi nguyên vẹn trong switch.
- **Không đụng** `TimelineLayout`/`BookingEngine`/logic lane — chỉ trình bày.

## 7. Kiểm thử & nghiệm thu
- Unit test cho `SchedulerVisuals` (06A) xanh: mỗi loại DV → đúng accent; mỗi Status → đúng surface/chip.
- Chạy `dotnet build` + `dotnet test FriseurBooking.sln` (mốc hiện tại ~200 test xanh, không được vỡ).
- Kiểm mắt trên iPad landscape: touch-target ≥44px, không chói, phân tầng z đúng (nested nổi trên Ủ, header ghim khi cuộn, modal trên cùng).
- So khớp với spec `.claude/DesignSystemSpec.md` từng dòng màu.
