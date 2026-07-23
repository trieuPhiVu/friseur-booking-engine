# Ticket 09 — Engine đặt lịch PER-STAFF (thay pool gộp bằng lịch riêng từng thợ + năng lực)

> **Bối cảnh nghiệp vụ:** 25.07.2026, lễ tân test trên iPad. Thợ Hưng đang bận pha *Föhnen & Styling* 11:00–12:00 (và ca kế 12:00–13:30); thợ Mai bận *Föhnen & Styling* 10:30–12:00. Vậy mà slot **11:30 vẫn nhả "Available"** cho khách đặt. Điều tra ra Engine đánh giá slot theo **pool gộp ảo 3 thợ** (`TotalStaffOnShift=3`) trong khi tiệm chỉ seed **2 thợ thật**, và tệ hơn — **pha Service của ca mới chưa bao giờ soi tải thợ** (chỉ soi lane hóa chất/cắt, mà lane này không được pha Styling của ca cũ nạp vào). Kết quả: hai thân thợ đều kẹt mà Engine vẫn thấy "còn 1 suất pool ảo" → overbook.

## 🎯 Mục tiêu tổng

1. **Xóa mô hình pool gộp**, chuyển sang **timeline riêng cho từng thợ THẬT** — một ca chỉ hợp lệ khi có **≥1 thợ ĐÚNG NĂNG LỰC còn rảnh trọn khối active** (Service + Styling; pha Ủ/Waiting vẫn rảnh để lồng ca).
2. Sửa cả **luồng online** (`BookingService.GetAvailableSlots` / `CreateBooking`) lẫn **admin scheduler** (`AppointmentService.ReassignAndReschedule` + client preview).
3. Giữ pattern dự án: Domain thuần + `Result`, roster bơm vào qua context (no I/O trong Domain), transaction **Serializable** ở Application, **client mirror khớp 100% chân lý server**, **TDD** từng chặng.

## ✅ Chốt quyết định (phiên thiết kế)

| # | Quyết định | Ghi chú |
|---|---|---|
| Q1 | **Roster ĐỘNG** đọc từ bảng `staffs` (`IStaffRepository.GetActiveStaffAsync`). | Không hardcode số thợ. Loại thợ ảo Warteliste (`Guid.Empty`). |
| Q2 | **Fix cả online + admin.** | Online "available" = ∃ ≥1 thợ hợp vai rảnh. Admin = soi ĐÚNG cột thợ đích. |
| Q3 | **Map = Vai trò (năng lực) + StaffId.** | Ca cũ dựng timeline theo `staffid` thật; ca mới lọc ứng viên theo năng lực khớp cờ dịch vụ. |
| Q4 | **Pha Styling gán ĐÚNG thợ của ca.** | Thợ đó bận suốt Service + Styling; pha Ủ ở giữa RẢNH (giữ nesting 3-pha). |
| Q5 | **Năng lực thợ = 2 cột mới trên `staffs`:** `iscutting` / `ischemical` (BOOLEAN DEFAULT FALSE). | Migration `Scripts0008`; seed Hung=cắt, Mai=hóa chất. |
| Q6 | **Online `CreateBooking` AUTO-GÁN thợ** hợp vai ít tải nhất còn rảnh (thay `UnassignedStaffId`). | Warteliste chỉ còn cho walk-in/thủ công. Ca `Guid.Empty` tồn dư vẫn được tính chiếm 1 thân thợ hợp vai. |
| Q7 | **Retire lane cắt(=1) + lane hóa chất(`MaxParallelSlots`) + `TotalStaffOnShift`.** | Per-staff + năng lực đã bao trùm. `MaxParallelSlots` giữ ở DB/DTO nhưng Engine không đọc nữa. |

---

## 🧠 Mô hình domain mới

Thay 3 mảng gộp (`StaffTimeLine` / `ChemicalTimeLine` / `CuttingTimeLine`) bằng **1 timeline bận cho mỗi thợ, kèm cờ năng lực**:

```csharp
// Domain/Entities/DTOs/StaffCapability.cs — roster gọn bơm vào Engine (no I/O)
public record StaffCapability(Guid StaffId, bool IsCutting, bool IsChemical);

// Domain/Contexts/TimeLinesCtx.cs
public record StaffTimeline(Guid StaffId, bool IsCutting, bool IsChemical, int[] Busy); // int[20]
public record TimeLinesCtx(IReadOnlyList<StaffTimeline> Staff)
{
    public bool AnyBusy(int idx) => Staff.Any(s => s.Busy[idx] > 0); // dùng cho L7/L8
}
```

- `Busy[b] > 0` = **thân thợ kẹt** ở block b. Chỉ đánh dấu pha **Service + Styling**; pha **Ủ (Waiting) để RẢNH** → ca ngắn lồng vào pha Ủ của ca hóa chất (mô hình 3-pha giữ nguyên).
- `AppointmentTimeData` bổ sung trailing `Guid StaffId` để dồn tải vào đúng thân thợ.
- `BookingRequestCtx` bổ sung trailing `Guid? TargetStaffId = null` — **null = online** (tìm bất kỳ thợ hợp vai); **có giá trị = admin** kéo vào 1 cột cụ thể.

### Năng lực → ứng viên

```
Matches(staff, service) = (!service.IsCutting || staff.IsCutting) && (!service.IsChemical || staff.IsChemical)
```
Ca cắt → chỉ thợ `iscutting`; ca hóa chất → chỉ thợ `ischemical`; ca generic (gội/sấy đơn) → **mọi thợ**.

---

## ⚙️ Thuật toán (BookingEngine — thuần, stateless)

### `BuildTimelines(existing, roster)`
1. Seed mỗi thợ roster 1 `StaffTimeline` Busy rỗng.
2. Ca có `StaffId` trong roster → `Busy++` pha Service + Styling (`MarkBusy`).
3. Ca `Guid.Empty` / thợ đã nghỉ (không trong roster) → **materialize** lên 1 thân thợ hợp vai ít tải nhất còn rảnh; bí thì ép lên ít tải nhất (over-count phòng thủ, không bao giờ under-report).

### `ValidateSlot(i, ctx, timeline)` — thứ tự gác cổng
1. **L1 PastCutoff** — `i <= CutoffBlockIdx`.
2. **L2 AfterClosingTime** — `i + TotalBlocks > 20`.
3. **L3 GoldenHour** (chỉ SelfBooking) — ca ≥ 3.5h phải neo đầu ca sáng/chiều/sát giờ đóng.
4. **TẦNG PER-STAFF** (Hard Constraint, áp cả Admin):
   - Khối active = `{i .. i+ServiceBlocks-1} ∪ {stylingStart .. +StylingBlocks-1}` (bỏ pha Ủ).
   - **Online** (`TargetStaffId==null`): ∃ ứng viên hợp vai có `Busy==0` trọn khối active? Không → **`NoCapableStaffFree`**.
   - **Admin** (`TargetStaffId=X`): X phải (a) hợp vai → không thì **`StaffNotCapable`**; (b) rảnh trọn khối → không thì **`StaffColumnBusy`**.
5. **L7 CreatesDeadGap / L8 FarFutureBigGap** (chỉ SelfBooking) — quét lỗ hổng bằng `AnyBusy(idx)`.

### `SelectLeastLoadedFreeStaff(i, ctx, timeline)`
Auto-gán online: ứng viên hợp vai + rảnh trọn khối active, sắp `(Σ Busy asc, StaffId asc)` (deterministic), trả `Guid?` (null nếu không ai rảnh).

### Vì sao retire được lane cũ
- **Cắt "1 ghế":** chỉ Hung có `iscutting` → tối đa 1 cắt chiếm thân Hung tại một thời điểm (per-staff tự chặn).
- **Hóa chất song song:** thân thợ RẢNH trong pha Ủ → ca hóa chất thứ 2 lồng vào gap Ủ của ca 1 trên **cùng** timeline Mai. Concurrency hóa chất giờ bị chặn bởi **số thợ ischemical** (đúng thực tế), không phải số nguyên/dịch vụ. Muốn 2 ca hóa chất khởi động song song thật → cần thêm 1 thợ ischemical.

---

## 🔧 Touch points (đã triển khai)

| Tầng | File | Thay đổi |
|---|---|---|
| Migrator | `Scripts/Scripts0008_Add_Staff_Capabilities.sql` (MỚI) | `ALTER TABLE staffs ADD iscutting/ischemical`; seed Hung=cắt, Mai=hóa chất. |
| Domain | `Entities/DTOs/AppointmentTimeData.cs` | +`Guid StaffId`. |
| Domain | `Entities/DTOs/StaffCapability.cs` (MỚI) | roster record. |
| Domain | `Entities/DTOs/StaffDto.cs` | +`IsCutting` / `IsChemical`. |
| Domain | `Contexts/TimeLinesCtx.cs` | viết lại per-staff + `AnyBusy`. |
| Domain | `Contexts/BookingRequestCtx.cs` | +`TargetStaffId`. |
| Domain | `Services/BookingEngine.cs` | `BuildTimelines(existing,roster)`; tầng per-staff thay L4/5/6; L7/L8 dùng `AnyBusy`; +`SelectLeastLoadedFreeStaff`; `IsBodyFree` **public** (client tái dùng). |
| Domain | `Enums/ValidationReason.cs` | gỡ `CuttingLaneFull`/`ChemicalLaneFull`/`StaffPoolFull`; +`NoCapableStaffFree`/`StaffNotCapable`; `StaffColumnBusy` nay cả server. |
| Domain | `Errors/Error.cs`, `Constants/SalonConfigConstants.cs` | map error mới; **bỏ** `TotalStaffOnShift`. |
| Infrastructure | `AppointmentRepository.GetExistingAppointmentsAsync` | +`a.staffid`. |
| Infrastructure | `StaffRepository.GetActiveStaffAsync` | +`iscutting`/`ischemical`. |
| Application | `BookingService` | inject `IStaffRepository`; roster ở cả 2 luồng; **auto-gán** trong `CreateBookingAsync`. |
| Application | `AppointmentService.ReassignAndRescheduleAsync` | inject `IStaffRepository`; `TargetStaffId` → server soi năng lực + va chạm thân. |
| LandingPage | `States/SchedulerState.BuildSalonLoad` | per-staff + roster từ `AllStaff`. |
| LandingPage | `Components/Scheduler/SchedulerCoordinator` | `SalonCapacityAllows`+`IsSlotFree` → **`TargetStaffAllows`** (năng lực cột đích + `BookingEngine.IsBodyFree` trên `_salonLoad`). |
| LandingPage | `SchedulerVisuals` (nhãn reason), `TagesOverview`/`DispatchInbox`/`SchedulerPage` (`StaffCount` thay `TotalStaffOnShift` cho Auslastung). | |

**Client ↔ Server parity:** `_salonLoad` dựng từ CHÍNH `BookingEngine.BuildTimelines` (kèm materialize ca Warteliste) → preview kéo-thả khớp 100% kết quả `ValidateSlot` targeted của server.

---

## ⚠️ Concurrency (gap CÓ SẴN, chưa vá)

`GetExistingAppointmentsAsync` đọc pool trên **connection riêng, KHÔNG nằm trong tx Serializable** → 2 ca online đồng thời có thể auto-gán trùng 1 thợ rảnh. Chốt cuối vẫn có `INSERT` trong tx Serializable + `catch(40001) → ConcurrentCollision`. **Đừng** giả định Serializable một mình chặn được trùng thân. **Follow-up:** đưa read pool vào connection của tx, hoặc thêm DB guard `(staffid, time-range)`.

---

## 🧪 Test & Verification

- **Domain.Tests (72 xanh)** — gồm regression `ValidateSlot_HaiThoDeuBanLuc1130` (2 thợ bận 11:30 → `NoCapableStaffFree`; đối chứng 12:00 → `Valid`); lọc năng lực; nesting pha Ủ 1 thợ hóa chất; auto-gán; admin targeted (`StaffNotCapable` / `StaffColumnBusy`); materialize ca Warteliste.
- **FriseurBooking.Tests (187 xanh)** — flow online/create (auto-gán thợ thật thay Warteliste), reassign per-staff, thứ tự ưu tiên reason, nhãn `SchedulerVisuals`.
- **Verify tay:**
  1. `dotnet run --project FriseurBooking.Migrator` → xác nhận 2 cột + seed.
  2. Mở app, tái hiện 25.07.2026 (Hung 11:00–12:00 + Mai 10:30–12:00) → **11:30 phải NOT available** (online lẫn admin).
  3. Đặt online → ca có `staffid` = thợ thật (không `Guid.Empty`); admin kéo lên cột bận bị chặn server-side.

## 📌 Trạng thái

Build 2 host + **259/259 test xanh**. **CHƯA** chạy migration trên DB thật / **CHƯA** test tay UI / **CHƯA** commit. Plan gốc: `~/.claude/plans/synchronous-brewing-pudding.md`.
