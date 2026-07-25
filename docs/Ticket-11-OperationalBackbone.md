# Ticket 11 — Xương sống Vận hành: Auth-Gate + Status-Wire + Notify (Betriebsrückgrat)

> **Bối cảnh nghiệp vụ:** Live-Scheduler giờ đã mạnh phần *xếp lịch* — engine 3-pha, kéo-thả, walk-in 1-chạm (Ticket 10). Nhưng **cái loop tiệm chạm mỗi ngày** thì vẫn hở: (1) mở `http://…/scheduler` là **ai cũng điều phối được** — không đăng nhập, không khoá; (2) cuối ngày **không "đóng" được ca** — 3 nút Fertig/No-Show/Storno trong `AppointmentInspector` đang `disabled` (mockup), `noshowcount` không bao giờ tăng; (3) khách đặt online/điện thoại **không nhận xác nhận/nhắc lịch** — chỉ có 1 dòng `// TODO WhatsApp/SMS`. Ticket này gom 3 trụ "xương sống vận hành" thành 1 roadmap có thứ tự, biến cái board đẹp thành công cụ **dùng thật** ở quầy.
>
> Đây là **ticket epic (roadmap)** kiểu Ticket-07: chia 3 chặng độc lập, mỗi chặng ship được riêng. Chặng A trỏ về thiết kế sẵn có ở `Ticket-05`; B/C đặc tả mới. Vài quyết định còn **để ngỏ** (mô hình auth, provider notify) — chốt tại phiên thiết kế của từng chặng trước khi code.
>
> **📌 Tiến độ:** Chặng **A — XONG**; Chặng **B — XONG** (build + 247 test xanh; smoke-test gate 302→/login đạt; xem mục Chặng B). Chặng **B-2 (actor thật) — ticket tương lai, chưa code**. Chặng **C — chưa code**.

## 🎯 Mục tiêu tổng

1. **Đóng vòng đời status** `Confirmed → Done/NoShow/Cancelled` xuyên Domain→App→UI (chặng A = thực thi `Ticket-05`).
2. **Khoá cửa** `/scheduler` sau 1 lớp đăng nhập; **gắn actor thật** vào ActivityLog thay "Empfang" hardcode (chặng B).
3. **Thông báo khách** (xác nhận lúc đặt + nhắc trước hẹn) qua 1 provider, có consent GDPR + template tiếng Đức (chặng C — thiết kế trước, code sau).
4. Giữ pattern dự án: Domain thuần + `Result`; transaction **Serializable** ở Application; **optimistic UI + snap-back + broadcast SignalR**; **TDD** từng chặng; comment/console tiếng Việt; màu từ `SchedulerVisuals`.

## 🚫 Ràng buộc

- Chặng A **KHÔNG migration** (cột `status`, `noshowcount` đã có). Chặng B/C **có thể** thêm migration (bảng `app_users`/`outbox`) — thêm file `Scripts000N_*.sql` mới, **không sửa script đã chạy**.
- Không phá single-tenant hiện tại; nhưng auth phải để **đường nâng cấp** multi-staff/RBAC về sau không phải đập đi.
- Notify: **không** hard-code khoá API vào repo — đọc từ config/env (mẫu `ConnectionStrings__PostgresConnection`).

## ✅ Chốt quyết định (phiên thiết kế) & Câu hỏi mở

| # | Quyết định | Trạng thái |
|---|---|---|
| Q1 | **Thứ tự triển khai: A (status) → B (auth) → C (notify).** Status ROI cao nhất & gần xong; auth khoá cửa + cho log biết "ai"; notify là tảng ngoài lớn nhất. | ✅ chốt |
| Q2 | **Status là thực thi nguyên `Ticket-05` (05A–05D).** Không thiết kế lại; chặng A của ticket này = "làm Ticket-05". | ✅ chốt — **đã ship** (xem chặng A). |
| Q3 | **Auth model:** `1 login chung cho iPad quầy` **hay** `mỗi thợ 1 tài khoản (RBAC)`? | ✅ chốt **1-login** (đã ship chặng B). Hệ quả: actor log = `"Empfang"` cho mọi người → tách ra **chặng B-2** (tương lai). |
| Q4 | **Notify provider:** WhatsApp Business API / SMS (Twilio, MessageBird…) / Email? Kênh nào là chính ở Đức? | ❓ MỞ — cần cân chi phí + verify số + consent. |
| Q5 | **Walk-in không nằm trong luồng notify** (khách đứng ngay quầy). Chỉ ca Online/Phone mới gửi xác nhận/nhắc. | ✅ chốt (đề xuất) |

---

## 🔍 Trạng thái codebase (đã verify)

| Trụ | Hiện tại | Khoảng hở |
|---|---|---|
| **Auth** | ✅ **XONG (chặng B).** Cookie auth + `/login` + gate `[Authorize]` trên `/scheduler`; `ICurrentUser` nối actor vào 3 điểm ghi log. *(Trước chặng B: `0` — không auth, actor `"Empfang"` hardcode.)* | Actor vẫn hiện "Empfang" vì login chung đặt claim `Name = "Empfang"` → **chặng B-2**. Hub chưa `[Authorize]`; WebApi chưa gate endpoint. |
| **Status** | ✅ **XONG (chặng A).** Domain đủ `MarkAsDone`/`MarkAsNoShow`/`Cancel`; write-path `UpdateStatusAsync`+`IncrementNoShowAsync`+`ChangeStatusAsync` (Serializable tx); 3 nút Inspector đã nối; Cancelled ẩn khỏi lưới. | — (còn ActivityLog cho status-change: hoãn sang chặng B, xem ghi chú chặng A). |
| **Notify** | 1 dòng `// TODO Bắn Task ngầm gửi WhatsApp/SMS` trong `BookingService.CreateBookingAsync`. | Toàn bộ: provider client + consent + template + outbox + scheduler nhắc. |

---

## 🎫 Chặng A — Status write-path (thực thi Ticket-05) — ✅ XONG

**Mục tiêu:** đóng vòng lặp hằng ngày — lễ tân bấm Fertig/No-Show/Storno ngay trên Inspector, lưới cập nhật tức thì mọi máy.

**Phạm vi:** thực hiện đúng `docs/Ticket-05-StatusLifecycle.md` các chặng **05A→05D**:
- 05A Domain: ➕ `Appointment.MarkAsDone()` (`Confirmed→Done`); rà guard `MarkAsNoShow`/`Cancel`.
- 05B Persistence/App: ➕ `IAppointmentRepository.UpdateStatusAsync` (chỉ `SET status`), ➕ `ICustomerRepository.IncrementNoShowAsync`, ➕ `IAppointmentService.ChangeStatusAsync` (Serializable tx; NoShow ⇒ `+1 noshowcount` **cùng tx**).
- 05C UI: bỏ `disabled` 3 nút `AppointmentInspector` + handler Coordinator optimistic/snap-back/broadcast; **ẩn hẳn ca `Cancelled`** khỏi `StaffColumns`.
- 05D Khoá & regression: ca không-`Confirmed` không kéo-thả; không render nút cho ca đã chốt.

**Tận dụng sẵn:** Ticket-08 (`BroadcastAppointmentsChangedAsync`, `PushActivity`), Ticket-10 (`CreateWalkinAsync` là mẫu optimistic+broadcast+log gần nhất).

**Test chốt:** ma trận transition (Domain); `ChangeStatusAsync` Done không tăng no-show / NoShow có tăng cùng tx / transition sai không ghi (App, mock); Coordinator optimistic+broadcast+snap-back; `Cancelled` vắng mặt trong `StaffColumns`.

### ✅ Đã ship — bản đồ triển khai thực tế

| Tầng | File | Nội dung |
|---|---|---|
| Domain (05A) | `Appointment.cs` | ➕ `MarkAsDone()` (`Confirmed→Done`); `MarkAsNoShow`/`Cancel` guard qua `InvalidStatusTransition`. |
| Domain (05B) | `Errors/Error.cs` | ➕ `RepoErrors.CustomerUpdateNoShowFailed`, `CustomerErrors.CustomerNotFound`. |
| Persistence (05B) | `AppointmentRepository.UpdateStatusAsync`, `CustomerRepository.IncrementNoShowAsync` | `SET status` gọn; tăng `noshowcount` trong tx truyền vào. |
| App (05B) | `AppointmentService.ChangeStatusAsync` | Serializable tx: bốc ca → hành vi Domain theo `switch(newStatus)` → `UpdateStatusAsync` → **NoShow gate** → commit. |
| App (fix) | `BookingService.WalkInCustomerId` | `private`→**`public`**: `ChangeStatusAsync` mượn Id sentinel để **miễn phạt No-Show** cho khách vãng lai. |
| UI (05C) | `SchedulerCoordinator.ChangeStatusAsync` | optimistic (Cancelled→gỡ lưới+đóng Inspector; Done/NoShow→đổi badge, NoShow `+1` chip) → backend → snap-back nếu lỗi → broadcast (self-echo reload = chân lý). |
| UI (05C) | `AppointmentInspector.razor` | 3 nút bỏ `disabled`, nối `OnChangeStatus`; cờ `_busy` chống double-tap; footer chỉ hiện ca `Confirmed`. |
| UI (05C) | `SchedulerPage.razor` | truyền `OnChangeStatus` → `Coordinator.ChangeStatusAsync(..., _pageToken)`. |
| Test | 2 file `AppointmentServiceTests_*` | bổ sung `Mock<ICustomerRepository>` vào ctor (constructor đã nhận thêm `customerRepository`). |

> Cancelled ẩn khỏi lưới theo **2 lớp**: repo lọc `Cancelled` ở tầng đọc (`StaffColumns` chỉ nhận ca đã tải) + Coordinator gỡ lạc quan tức thì; reload sau broadcast là chân lý.

### ⚠️ Lệch so với đặc tả 05 (chốt lại ở đây)
- **No-Show miễn cho walk-in:** `ChangeStatusAsync` chỉ `IncrementNoShowAsync` khi `CustomerId != BookingService.WalkInCustomerId` — mọi ca walk-in dồn về 1 khách sentinel "Laufkundschaft" nên cộng phạt sẽ phình vô nghĩa. (Bổ sung ngoài 05, khớp mô hình walk-in của Ticket-10.)
- **ActivityLog cho status-change: HOÃN sang chặng B.** `ActivityCategory` chưa có value `Done`/`NoShow`, và feed v1 vẫn là mock — nối actor + category status ở chặng B (đúng chỗ log biết "ai bấm"). Nút vẫn chạy đủ, chỉ chưa đẩy dòng log.
- **Confirm dialog No-Show/Storno:** hiện bấm-là-chạy (khớp mockup gốc + v1 no-undo của Ticket-05). Confirm modal (mẫu kéo-thả Ticket-08) là follow-up nếu muốn.

> ⚠️ Chặng A **phải xong trước** nút "Fertig" mới có nghĩa, và trước khi chặng B gắn actor — vì log status change cần biết "ai bấm".

---

## 🎫 Chặng B — Auth-Gate (khoá `/scheduler` + actor thật) — ✅ XONG

**Mục tiêu:** không đăng nhập thì không vào được màn điều phối; mọi thao tác ghi (kéo-thả, walk-in, đổi status) mang **tên người thật** thay "Empfang".

### Hướng khuyến nghị (Q3 = 1-login) — nhỏ, đủ khoá, có đường lên RBAC
- **Cookie authentication** thuần ASP.NET Core (không kéo cả ASP.NET Identity cho v1): `AddAuthentication(CookieAuthenticationDefaults…)` + `UseAuthentication/UseAuthorization` trong cả 2 host `Program.cs` (LandingPage + WebApi giữ đối xứng).
- **1 credential chung** cho quầy: đọc từ config `Auth:CounterPasscode` (override env `Auth__CounterPasscode`), **hash** (không lưu plaintext). Trang `/login` (Blazor) nhận passcode → set cookie → redirect `/scheduler`.
- **Gate:** `@attribute [Authorize]` trên `SchedulerPage` (+ layout); `SchedulerHub` yêu cầu auth. Ẩn màn public booking khỏi gate (khách vẫn đặt online tự do).
- **Actor vào log:** thêm `ICurrentUser` (đọc `HttpContext.User`/claim) inject vào `SchedulerCoordinator`; thay literal `"Empfang"` ở `PushActivity`/`CreateWalkinAsync`/status-change bằng tên actor. Mặc định vẫn "Empfang" nếu login chung không mang tên.

### Đường nâng cấp (Q3 = RBAC, để ngỏ)
- Bảng `app_users(id, username, passhash, role, staffid?)` (migration mới) + map user↔staff → log đích danh + sau này lọc "ca của tôi". Cookie/claim giữ nguyên interface `ICurrentUser` nên **chặng B không phải viết lại**.

### Test chốt
- Truy cập `/scheduler` chưa login → redirect `/login` (integration/gate test).
- Sai passcode → không set cookie; đúng → vào được.
- `ICurrentUser` bơm đúng actor vào `ActivityLogEntry` (thay "Empfang").

### ✅ Đã ship — bản đồ triển khai thực tế (chốt Q3 = 1-login)

| Tầng | File | Nội dung |
|---|---|---|
| App | `Common/Interfaces/ICurrentUser.cs` | Interface thuần (bool/string) + default `ActorName` → fallback "Empfang" khi chưa login / login chung không tên. Đường lên RBAC không đổi interface. |
| App | `Common/Auth/CounterPasscodeVerifier.cs` | Kiểm mã quầy pure: SHA-256 + `FixedTimeEquals` (chống timing), không giữ plaintext; chưa cấu hình → luôn `false`. |
| Host (Blazor) | `Components/Auth/CircuitCurrentUser.cs` | `ICurrentUser` đọc từ **`AuthenticationStateProvider` của circuit** — KHÔNG `IHttpContextAccessor` (HttpContext null sau render đầu → actor rỗng). |
| Host (Blazor) | `Components/Auth/RedirectToLogin.razor` + `Routes.razor` | `AuthorizeRouteView` + `NotAuthorized`→`RedirectToLogin` (kèm `returnUrl`). |
| Host (Blazor) | `Components/Pages/Login.razor` + `Layout/BlankLayout.razor` | Form HTML thuần POST `/auth/login` (`data-enhance="false"`) — trang interactive KHÔNG tự set cookie được. |
| Host (Blazor) | `Program.cs` | `AddAuthentication(Cookie)` (`SalonAuth`, 12h, sliding) + `AddAuthorization` + `AddCascadingAuthenticationState` + `AddHttpContextAccessor`; endpoint `POST /auth/login|logout` (`SignInAsync`/`SignOutAsync`, `DisableAntiforgery`, chống open-redirect); `UseAuthentication/UseAuthorization`. |
| Host (Blazor) | `SchedulerPage.razor` | `@attribute [Authorize]`. |
| Host (Blazor) | `Layout/SchedulerLayout.razor` | Avatar "A" → nút **Abmelden** (form POST `/auth/logout`). |
| Host (Blazor) | `SchedulerCoordinator.cs` | Inject `ICurrentUser`; thay 2 literal `"Empfang"` (reschedule + walk-in) bằng `currentUser.ActorName`; **➕ đẩy log đổi-status** (Done/NoShow/Storno) mang actor thật. |
| Host (Blazor) | `Components/Scheduler/ActivityLog.cs` | ➕ `ActivityCategory.Done`/`NoShow` + màu (Done→emerald, NoShow→rose). |
| Host (WebApi) | `HttpContextCurrentUser.cs` + `Program.cs` | Đối xứng: `ICurrentUser` qua `IHttpContextAccessor` + cookie scheme + `UseAuthentication/UseAuthorization` (chưa gate endpoint — hạ tầng để bật `[Authorize]` sau). |
| Config | `appsettings*.json` | `Auth:CounterPasscode` (placeholder rỗng ở committed; dev = `salon2024` ở Development). |
| Test | `Auth/CounterPasscodeVerifierTests` + `CurrentUserActorTests` | Hash-compare đúng/sai/chư-cấu-hình; `ActorName` login/chưa-login/không-tên. |

### ⚠️ Lệch so với đặc tả B (chốt lại ở đây)
- **Hub KHÔNG `[Authorize]` (chốt Q: chỉ khoá trang).** `SchedulerHub` được circuit InteractiveServer **tự-nối** nên không mang cookie trình duyệt → gắn `[Authorize]` sẽ làm chết Live-update; mà hub chỉ ping 1 chuỗi ngày (không PII). Khoá trang `/scheduler` là đủ. **Follow-up:** forward token vào `HubConnection` nếu muốn bảo mật hub.
- **Login chung → actor vẫn "Empfang" (nhưng nay từ identity đã xác thực, không hardcode).** Tách thành **chặng B-2** bên dưới (3 hướng A/B/C, khuyến nghị staff-picker) — đọc mục đó trước khi nghi ngờ actor bị hở.
- **Set cookie qua endpoint minimal-API, không refactor render-mode toàn cục** (chốt Q: ít blast-radius) — không đụng booking wizard công khai.
- **Test = unit (chốt Q).** Gate 302→/login đã verify bằng smoke-test `curl` thủ công (chưa dựng `WebApplicationFactory`).

---

## 🎫 Chặng B-2 — Actor THẬT trong Aktivitätslog (ticket tương lai, chưa code)

**Triệu chứng quan sát được:** đã `IsAuthenticated = true` (login đúng passcode, gate `/scheduler` cho vào) nhưng mọi dòng Aktivitätslog vẫn hiện **"Empfang"**.

**Đây KHÔNG phải bug — plumbing chặng B chạy đúng.** Nguyên nhân là giá trị nhét vào claim lúc login *chính là* chuỗi đó:

```csharp
// FriseurBooking.LandingPage/Program.cs:142-143
// Login CHUNG: chưa mang tên thật -> claim Name = "Empfang" (RBAC sau này trả tên thợ vào đây).
var claims = new[] { new Claim(ClaimTypes.Name, "Empfang") };
```

Chuỗi thực thi khi lễ tân bấm Fertig/No-Show/kéo-thả:

1. `CircuitCurrentUser.IsAuthenticated` → **true** (cookie `SalonAuth` hợp lệ).
2. `DisplayName` → `FindFirst(ClaimTypes.Name)` → **"Empfang"** (lấy từ claim, **không** rơi vào nhánh fallback).
3. `ICurrentUser.ActorName` → `IsAuthenticated && DisplayName != null` → **"Empfang"**.

⚠️ Hai đường (claim thật vs fallback `ActorName`) cho **cùng một chuỗi** nên nhìn UI không phân biệt được — dễ tưởng actor chưa được nối. Đã verify wiring không hở: `AddCascadingAuthenticationState()` (`Program.cs:96`), `AddScoped<ICurrentUser, CircuitCurrentUser>()` (`:103`), và `SchedulerCoordinator` dùng `currentUser.ActorName` ở đủ **3** điểm ghi — reschedule (`:257`), đổi-status (`:402`), walk-in (`:540`).

> 🔎 Nhiễu phụ khi test tay: feed vẫn còn **seed mock** actor "Empfang" (`Components/Scheduler/ActivityLog.cs:77, 89`). 2 dòng đầu lúc mới mở trang là mock, không phải thao tác vừa rồi. Dọn seed nằm trong phạm vi chặng này.

### 3 hướng — chọn 1 trước khi code

| # | Hướng | Công sức | Phù hợp khi |
|---|---|---|---|
| A | **Ô "Tên nhân viên" trên `/login`** → nhét vào claim `Name` thay literal | ~15' , không migration | Mỗi người mở phiên trên máy riêng. **Nhược:** iPad quầy dùng chung → tên "dính" suốt 12h sliding cho mọi người. |
| B | **Staff-picker ở header `/scheduler`** ("ai đang trực") → lưu circuit/localStorage → nguồn của `ActorName` | ~1h, không migration | ✅ **Khuyến nghị**: khớp mô hình iPad chung của tiệm 3 người; đổi người trực không cần logout. |
| C | **RBAC `app_users(id, username, passhash, role, staffid?)`** (migration mới) + map user↔staff | migration + trang quản lý user | Khi cần log đích danh có kiểm soát, chủ xem báo cáo riêng, lọc "ca của tôi". |

Cả 3 hướng **không đổi interface `ICurrentUser`** — chỉ đổi cách nạp danh tính, đúng như chặng B đã dự trù.

### Phạm vi khi làm (giả định chốt hướng B)
- Nguồn actor: staff đang trực (chọn từ danh sách thợ thật trong DB) — `ICurrentUser.DisplayName` đọc từ đó, cookie/gate giữ nguyên.
- Persist qua reload (localStorage) + hiển thị người đang trực ở `SchedulerLayout` cạnh nút **Abmelden**.
- Fallback vẫn `"Empfang"` khi chưa chọn ai → không có đường nào ghi actor rỗng.
- Dọn seed mock trong `ActivityLog.cs` để feed chỉ còn dòng thật.

### Test chốt (khi code)
- Chọn thợ → kéo-thả/đổi status/walk-in ghi **đúng tên thợ** (không còn "Empfang").
- Chưa chọn ai → fallback `"Empfang"`, không rỗng/không null.
- Đổi người trực giữa phiên → dòng log sau đó mang tên **mới** (actor đọc tại thời điểm thao tác, không cache lúc dựng circuit).
- Reload trang → người đang trực còn nguyên.

---

## 🎫 Chặng C — Notify (thiết kế trước, code sau)

**Mục tiêu:** khách Online/Phone nhận **xác nhận** lúc đặt và **nhắc lịch** trước hẹn (giảm no-show) — độ tin cậy cao, không chặn luồng tạo ca.

### Kiến trúc đề xuất (Outbox + background sender — không gửi đồng bộ trong request)
- **Outbox pattern:** ghi bản ghi `notification_outbox(id, appointmentid, channel, recipient, template, payload, status, scheduledat, sentat, attempts)` **trong cùng tx tạo ca** → không mất thông báo nếu provider chết; không làm chậm booking.
- **Background sender:** `IHostedService`/scheduler (cân nhắc Hangfire như TODO gốc) quét outbox `Pending`/tới hạn → gọi provider → cập nhật `Sent`/`Failed` + retry backoff.
- **Provider adapter** `INotificationSender` (interface Domain/App) — cắm WhatsApp/SMS/Email tuỳ Q4; khoá API từ config.
- **2 loại message:** (a) `Confirmation` ngay sau `CreateBookingAsync` commit; (b) `Reminder` lên lịch `scheduledat = start − N giờ`.

### Consent & GDPR (bắt buộc trước khi bật)
- Chỉ gửi khi khách **opt-in** (thêm cờ consent lúc đặt online); template tiếng Đức có link huỷ/quản-lý; lưu bằng chứng consent.
- Walk-in: **không gửi** (Q5) — không thu số bắt buộc.

### Câu hỏi cần chốt trước code (Q4)
- Kênh chính: WhatsApp Business (đắt/verify) vs SMS (rẻ/phổ quát) vs Email (miễn phí/tỷ lệ mở thấp)?
- Provider cụ thể + ngân sách + số gửi đã verify?
- Khoảng nhắc (24h? 2h?) và có nhắc 2 lần không?

### Test chốt (khi code)
- Tạo ca Online → 1 bản ghi outbox `Confirmation` + 1 `Reminder` (đúng `scheduledat`); tạo Walk-in → **0** outbox.
- Sender: `Pending` tới hạn → gọi adapter (mock) → `Sent`; adapter lỗi → `Failed` + tăng `attempts`, không mất bản ghi.

---

## ✔️ Acceptance Criteria (toàn ticket)

1. **A (✅ đạt):** Lễ tân bấm Fertig/No-Show/Storno trên Inspector → status đổi thật, No-Show `+1 noshowcount` (miễn walk-in), ca Cancelled biến khỏi lưới, mọi máy tự cập nhật; ca đã chốt không kéo-thả/không hiện nút.
2. **B (✅ đạt):** Vào `/scheduler` khi chưa login → chuyển `/login`; đăng nhập đúng mới vào; mọi dòng ActivityLog lấy actor từ **identity đã xác thực** (không còn literal hardcode trong `SchedulerCoordinator`).
   - **B-2 (chưa đạt — ticket tương lai):** actor là **tên người thật**, không phải "Empfang" của login chung.
3. **C (khi bật):** ca Online/Phone opt-in nhận xác nhận + nhắc đúng hạn; walk-in không gửi; provider chết không làm hỏng tạo ca (outbox retry).
4. Toàn bộ test cũ + mới xanh; chặng A không migration; B/C migration (nếu có) là file mới, không sửa script cũ.

## 🔗 Liên quan

- **`Ticket-05-StatusLifecycle`** — thiết kế chi tiết chặng A (05A–05D).
- **`Ticket-08-ActivityLog-DragConfirm`** — `ActivityLogEntry`/`PushActivity`/`BroadcastAppointmentsChangedAsync` (actor gắn ở chặng B).
- **`Ticket-10-QuickWalkinBooking`** — mẫu optimistic+broadcast+log gần nhất (`CreateWalkinAsync`); walk-in ngoài luồng notify (Q5).
- **Salon Ops Gaps** (memory) — ticket này là hiện thực hoá 3 P0: auth / đổi status / thông báo.
