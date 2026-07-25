# Ticket 12 — UX Polish cho Live-Scheduler

Ticket gom các hạng mục đánh bóng trải nghiệm màn `/scheduler`, chia theo chặng:

| Chặng | Nội dung                                                              | Trạng thái                |
|-------|-----------------------------------------------------------------------|---------------------------|
| **A** | Chuông báo "Double Ding" khi máy khác đổi ca                           | ✅ XONG (commit `55aceb1`) |
| **B** | Card hóa chất vẽ đúng vị trí nhãn pha + thu cột phải để xem toàn lịch  | ✅ XONG                    |

---

# Chặng A — Chuông báo "Double Ding"

## 📌 Bối cảnh & Nghiệp vụ
Khi có thay đổi trên bảng lịch (khách đặt online hoặc máy/tab khác kéo-thả, đổi status, tạo walk-in), SignalR Hub sẽ đẩy tín hiệu real-time về. Lễ tân tại quầy không thể dán mắt 100% vào màn hình iPad/PC, nên một tiếng "ding-ding" đanh gọn sẽ giúp họ nhận biết ngay lập tức để cập nhật công việc mà không bỏ sót ca.

---

## 🎯 Mục tiêu
* **Phát âm thanh "Double Ding" tự nhiên** qua **Web Audio API thuần** (không phụ thuộc file `.mp3` tĩnh) mỗi khi bảng lịch nhận được signal biến đổi.
* **Lọc thông minh (Self-echo Filtering):** Chỉ phát chuông khi signal đến từ **máy/tab khác** hoặc **khách đặt online**. Nếu chính lễ tân trên tab hiện tại vừa kéo-thả hay thao tác, chuông sẽ **im lặng** (tránh dội âm gây phiền).
* **Resiliency & Autoplay Compliance:** Tự động unlock `AudioContext` ngay ở cú chạm/click đầu tiên của lễ tân. Tuyệt đối không throw exception, không log warning làm rác console, không ngắt luồng reload SignalR nếu browser chặn audio.
* **UX Mute/Unmute:** Cung cấp toggle icon 🔔/🔕 trên Header `/scheduler` để lễ tân tùy ý Bật/Tắt âm thanh (lưu trạng thái vào `localStorage`).

---

## 🏗️ Chi tiết triển khai

### 1. Audio Engine (`wwwroot/js/scheduler-audio.js`)
* **Web Audio Synthesis:** Tổng hợp 2 nốt sin-wave **800 Hz** (0 ms) và **1050 Hz** (110 ms), mỗi nốt dài **90 ms**.
* **Envelope Ramping:** Áp dụng Envelope Gain (Attack **12 ms**, tắt dần hàm mũ) giúp loại bỏ hoàn toàn tiếng "cụp" (pop/click) ở đầu và cuối nốt. Peak volume đặt nhẹ nhàng ở mức **0.18**.
* **Unlock & Fallback:** `unlockAudio()` đăng ký event listener `click`/`keydown` (dùng cờ `capture: true` để chắc chắn bắt được gesture đầu tiên). Mọi lỗi playback hay thiếu file fallback `.mp3` đều được bọc `try-catch` nuốt gọn.
* **Storage Protection:** Đọc/ghi `localStorage` key `scheduler_sound_enabled` có bọc `try-catch` an toàn cho cả chế độ duyệt web ẩn danh (Incognito).

### 2. SignalR Origin Filtering (Lọc nguồn phát)
* **`SchedulerCoordinator.OriginId`:** Khai báo một `Guid` định danh Scoped duy nhất cho mỗi Circuit/Tab.
* **Hub Contract Update:** Phương thức `BroadcastAppointmentsChangedAsync` trên `SchedulerHub` mở rộng gửi kèm 2 tham số: `(string date, string originId)`.
* **External Origin Handling:** Khi khách đặt lịch online qua `BookingCoordinator`, signal gửi đi với `originId = SchedulerHub.ExternalOrigin` (`""`).
* **Condition:** `SchedulerPage` lắng nghe event `On<string, string>`, chỉ kích hoạt `playDoubleDing()` khi:
  $$\text{soundEnabled} \land (\text{originId} \neq \text{localOriginId})$$

### 3. Integration & UI Polish
* Gắn script `scheduler-audio.js` vào `App.razor`.
* Thêm nút Toggle Chuông (🔔 / 🔕) trên Toolbar/Header của `SchedulerPage.razor`, đồng bộ trạng thái trực tiếp với `schedulerAudio.setEnabled()`.

---

## 🧪 Acceptance Criteria & Verified Results
* ✅ **Self-Echo:** Thao tác trên Tab A → Tab A reload lịch **im lặng**; Tab B (và các máy quầy khác) **phát tiếng "double ding"**.
* ✅ **Online Booking:** Khách đặt online từ Landing Page → Tất cả các máy quầy `/scheduler` đều **phát tiếng "double ding"**.
* ✅ **Autoplay Safe:** Mới mở trang chưa tương tác → SignalR push về không bị văng lỗi Unhandled Exception/Console Error.
* ✅ **Test Suite:** Toàn bộ **247 test cũ + mới vẫn xanh 100%**, build không sinh warning.

---

# Chặng B — Card hóa chất & Thu cột phải

## 📌 Bối cảnh & Nghiệp vụ
Hai điểm bám vào nhau khi lễ tân xem lưới trên iPad/PC quầy:

1. **Card hóa chất vẽ sai vị trí nhãn pha.** Ca đa pha (Tönung/Färben/Strähnen…) vẽ 3 dải Service → Einwirkzeit → Styling định vị tuyệt đối theo px ruler, còn **header (giờ/khách/dịch vụ) là overlay `absolute top-0` nên KHÔNG co theo dải pha 1**. Nhãn pha 1 vì thế phải né header bằng padding **cứng `pt-14` (56px)**. Nhưng thang lưới là `64px / 30'` → **2,133 px/phút**, nên chiều cao pha Service thật là:

   | Service phase | Cao dải pha 1 | So với header 3 dòng (~58px) |
   |---------------|---------------|------------------------------|
   | 20' (Tönung/Färben Kurz, Ansatz Farbe) | 42,7px | thấp hơn 15px → header lấn cả sang dải Einwirkzeit |
   | 25' (Tönung Mittel, Strähnen halben Kopf Kurz) | 53,3px | thấp hơn 5px |
   | 30' (Tönung Lang, Haubensträhnen, Dauerwelle) | 64px | chỉ dư 6px |
   | 35–60' (Strähnen ganzen Kopf, Blondierung, Balayage) | 75–128px | đủ chỗ |

   → Padding 56px đẩy nhãn `🎨 Tönung` **xuống mém đáy dải/cắt mất** ở **quá nửa nhóm hóa chất trong catalog**, không phải case biên.

2. **Cột phải chiếm 320px vĩnh viễn.** `DispatchInbox`/`AppointmentInspector` là `w-80 shrink-0` → cột thợ (`flex-1 min-w-[180px]`) bị bóp, đông thợ là phải cuộn ngang mới thấy hết lịch.

---

## 🎯 Mục tiêu
* Nhãn pha **luôn nằm trong lòng dải của chính nó** ở MỌI thời lượng, không đụng header, không lấn dải kế bên — mà **KHÔNG được đổi toán trục Y** (ranh giới pha vẫn rơi tuyệt đối đúng vạch giờ, ca lồng `Eingeschoben` vẫn khớp khít ô Einwirkzeit).
* Cho lễ tân **gập cột phải dạt sang phải** để lưới chiếm hết bề ngang khi cần xem toàn bộ lịch ngày.

---

## 🏗️ Chi tiết triển khai

### 1. Header co theo chiều cao pha 1 (`SchedulerBlock.razor`)
Đảo chiều phụ thuộc: **pha 1 cao bao nhiêu thì header được dày bấy nhiêu** (trước đây header dày cố định rồi bắt pha 1 chịu).

* 3 mật độ header (`HeaderDensity`), px là chiều cao THỰC đo theo font/leading/padding của `Header()`:
    * `Full` ≈ **58px** — 3 dòng: giờ tổng / khách / dịch vụ + giá (như cũ).
    * `Tight` ≈ **40px** — 2 dòng, bỏ dòng dịch vụ + giá.
    * `Micro` ≈ **24px** — dồn 1 dòng ngang (mirror nhánh `IsCompact`), cho walk-in tuỳ biến siêu ngắn.
* Ngưỡng chọn tầng theo `SvcPhasePx = SpanPx(StartTime → ServiceEnd)`:

  | Điều kiện | Header | Nhãn pha 1 |
  |---|---|---|
  | Ca đơn (không có pha Ủ thật) | `Full` | — (không vẽ pha) |
  | `SvcPhasePx ≥ 58 + 15` → service ≥ ~35' | `Full` | `🎨 Tönung` **+ mốc giờ pha** |
  | `SvcPhasePx ≥ 40` → service ~19'–34' | `Tight` | `🎨 Tönung` (bỏ mốc giờ — đã có ở header) |
  | `SvcPhasePx < 40` → service < ~19' | `Micro` | — |
  | Dư dưới header < 15px (service ≤ 25') | (theo trên) | **— (dải tím trần)** |

* `padding-top` của dải pha 1 nay là **inline style = `HeaderPx`** (bỏ hẳn `pt-14`) → một nguồn số duy nhất, không còn magic number rời rạc.
* Pha 2/3 thêm guard `FitsPhaseLabel(bandH)` (≥ 15px) — Ủ tối thiểu 30' nên hầu như luôn vẽ, guard là chốt an toàn cho ca rút giờ/tuỳ biến.
* Bù thông tin khi header rút gọn: `title` trên chính thẻ (`CardTitle` = `ServiceName · PriceAtBooking`), tầng `Full` để `null` để không tooltip trùng lặp. Tên dịch vụ + giá vẫn nguyên trong Inspector.
* **KHÔNG chạm** `TimelineLayout` / `BookingEngine` / DTO → trục Y, ca lồng, drag-drop, snap không đổi hành vi.

### 2. Thu cột phải (`SchedulerState` + `SchedulerPage` + `SchedulerSubheader`)
* `SchedulerState.RightPanelCollapsed` = `_rightPanelCollapsed && SelectedAppointment is null`:
  lựa chọn thu/mở **chỉ áp cho State A (Übersicht)**; chọn 1 ca thì **Inspector LUÔN tự bung** (bấm card mà cột vẫn ẩn = lễ tân không thấy phản hồi), đóng Inspector thì trả về đúng trạng thái thu đã chọn.
* `ToggleRightPanel()` đảo theo trạng thái **ĐANG THẤY** chứ không theo cờ thô, và khi thu thì `SelectedAppointment = null` → bấm nút lúc Inspector đang mở là "thu lại", không phải cú bấm chết.
* View: bọc `@if/else` cột phải bằng khung `shrink-0 overflow-hidden transition-[width] duration-200` + `w-80 ⇄ w-0`; thu thì bỏ luôn `gap-4` của hàng. **Hai component con không sửa 1 dòng nào** (tự mang `w-80`, bị khung cha cắt = hiệu ứng trượt ra lề).
* Nút `«/»` trên sub-header (cạnh 🔔/⟳), có `title`/`aria-label`/`aria-pressed` tiếng Đức.
* Handler ở page hạ **popover walk-in** trước khi đảo: neo của nó là px tuyệt đối của cột thợ (`AnchorLeftPx/AnchorWidthPx` do `dragDropEngine.js` đo lúc chạm ô) nên đổi bề ngang lưới là neo lệch khỏi ô.

---

## ⚠️ Side effect đã soát
* **Kéo-thả: an toàn.** `dragDropEngine.js` đo `getBoundingClientRect()` **ngay trong từng pointer event** (không cache lúc `init`) → lưới đổi bề ngang không làm lệch snap/ghost.
* **Popover walk-in: đã xử lý** — hạ draft khi toggle (neo px tuyệt đối).
* **Popover "+N" (cascade): an toàn** — neo `top` px trong lòng cột + `left-1.5 right-1.5`, co giãn theo cột.
* **Now-line / ghost / cột thợ: an toàn** — đều `%` hoặc `left-0 right-0` hoặc `flex-1`.
* **Sidebar 64px bên trái: CHỦ Ý KHÔNG chạm** — `margin-left: 64px` / `left: 64px` / `width: calc(100vw - 64px)` đang hardcode ở 3 chỗ (`SchedulerLayout` + `SchedulerPage`); thu nó phải kéo CSS variable qua cả layout (rủi ro lệch sub-header) mà chỉ được 64px so với 320px của cột phải.
* **Deploy: Dockerfile KHÔNG cần đổi** — không thêm file/npm package/env/migration; Node 20 + `npm ci` đã có sẵn trong stage `build-env`, target MSBuild `Tailwind` (`BeforeTargets="Build"`) tự sinh lại `wwwroot/css/app.css` khi `dotnet publish`, nên class mới (`w-0`, `transition-[width]`) vào image bình thường.

---

## 🧪 Acceptance Criteria & Verified Results
* ✅ **Tönung Lang (30')**: nhãn `🎨 Tönung` nằm gọn dưới header 2 dòng, không dính mép đáy dải.
* ✅ **Tönung Kurz/Mittel (20'/25')**: header 2 dòng vừa khít trong dải pha 1, **không còn lấn xuống Einwirkzeit**; dải tím trần, tên dịch vụ đọc ở tooltip/Inspector.
* ✅ **Strähnen/Blondierung/Balayage (≥35')**: giữ nguyên bố cục 3 dòng + mốc giờ pha như trước.
* ✅ **Trục Y không đổi**: ranh giới pha vẫn đúng vạch giờ, ca lồng `Eingeschoben` vẫn khớp ô Einwirkzeit.
* ✅ **Thu cột phải**: lưới giãn hết bề ngang, kéo-thả vẫn snap đúng ô; click card khi đang thu → Inspector tự bung; đóng Inspector → thu lại.
* ✅ **Test Suite**: Domain **72** + Tests **248** = **320 test xanh**, `dotnet build FriseurBooking.sln` **0 lỗi**.

## 📝 Follow-up (chưa làm)
* **Bản "spine"** cho card đa pha: header nằm THẬT ở đỉnh thẻ, 3 pha thu về 1 dải dọc 6px bên lề trái, chỉ pha Ủ giữ nền band. Hết va chạm chữ ở mọi thời lượng **và** giữ được cả tên dịch vụ + giá trên thẻ ngắn. Chặng B chọn giải pháp tầng vì rẻ hơn (1 file, 0 test ảnh hưởng).
* Ghi nhớ lựa chọn thu/mở cột phải vào `localStorage` (giống `scheduler_sound_enabled`).