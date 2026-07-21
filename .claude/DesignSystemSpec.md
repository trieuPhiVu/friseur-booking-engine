Claude ơi, tôi đã cùng Bân rà soát lại BẢNG MÀU. Để tránh UI bị chói mắt và lẫn lộn màu sắc (chợ trời), ông hãy áp dụng BỘ QUY TẮC MÀU TIẾT CHẾ (COLOR RESTRAINT) đã chuẩn hóa này:

================================================================
🎨 1. BẢNG MÀU CHUẨN ĐỒNG NHẤT (SCIENTIFIC COLOR SYSTEM)
================================================================
- Nền Canvas chính: `bg-slate-100` (#F1F5F9)
- Nền Cột Thợ: `bg-slate-50/70` (#F8FAFC) | Viền cột: `border-slate-200/80`
- Nền Thẻ Ca Hẹn (Mọi ca chưa xong): THỐNG NHẤT `bg-white` (#FFFFFF) | Viền: `border-slate-200` | Shadow: `shadow-sm hover:shadow-md`

🏷️ Accent Border (Mép trái 4px - Phân loại Dịch vụ):
- Ca Cắt / Tạo kiểu: `border-l-blue-600` (#2563EB)
- Ca Hóa chất (Nhuộm/Tẩy): `border-l-purple-600` (#9333EA)
- Ca Dưỡng / Sấy / Gội: `border-l-teal-500` (#14B8A6) -> (Tránh dùng Emerald trùng với Done)

⚡ Phase & State Colors (3 Pha & Trạng thái - Tiết chế):
- Active Phase (Bận tay): `bg-purple-50/60 text-purple-950 font-medium` (Nền tím siêu nhạt, chữ rõ)
- Waiting Phase (Pha Ủ): `bg-slate-100/90 text-slate-600 border border-dashed border-slate-300` (Nền xám dịu + icon ⏳)
- Ca Lồng (IsNested): Thụt lề `mx-1.5`, `bg-amber-50/90 border-2 border-dashed border-amber-400 text-amber-950 shadow-md` -> (Nổi bật $100\%$ trên nền Pha Ủ xám)
- Ca Hoàn thành (Done/Fertig): Cho CHÌM XUỐNG `bg-slate-50/80 opacity-60 border-slate-200` + Chip nhỏ `✓ Fertig` (`bg-slate-200 text-slate-700`)
- Ca Bùng (No-Show): `bg-rose-50/80 border-rose-300 opacity-70` + Chip `🚫 No-Show` (`bg-rose-100 text-rose-800`)
- Conflict (Trùng bận tay): Viền đỏ `border-2 border-rose-500 bg-rose-50/40`

================================================================
🔤 2. TYPOGRAPHY & ETAINED SPACING (GIỮ NGUYÊN)
================================================================
- Font chữ: System UI / Inter (`font-sans`), Giờ giấc: `font-mono`
- Tên khách: `font-bold text-slate-800 text-xs truncate`
- Mốc giờ: `font-mono font-medium text-[11px] text-slate-500`
- Min-height thẻ: `min-h-[44px]` (Chuẩn cảm ứng iPad)
- Z-Index: Grid `z-0` -> Base Card `z-10` -> Nested Card `z-20` -> Drag Ghost `z-30` -> Sticky Header `z-40` -> Modal `z-50`

================================================================
📱 3. TOUCH TARGET, SPACING & INTERACTION (QUY TẮC ĐIỂM CHẠM)
================================================================
- Thẻ Ca Hẹn (Card): `min-h-[44px]` (Đảm bảo ngón tay bấm trên iPad không bị trượt).
- Khoảng cách nội bộ: `p-2.5` (Laptop) | `p-1.5` (iPad/Tablet).
- Header Cột Thợ (Slack Style): Avatar 32x32px + Name `font-bold text-sm` + Dot `w-2.5 h-2.5 rounded-full` (Green: Online, Red: Busy) + Capacity Progress Bar `h-1.5 rounded-full bg-slate-200`.
- Micro-interactions: `active:scale-[0.98] transition-transform duration-75` + `cursor-pointer`.
- Mốc giờ hiện tại (Now Indicator): Đường kẻ đỏ mỏng `h-0.5 bg-rose-500 z-30` đánh dấu thời gian thực.

================================================================
🏗️ 4. QUY TẮC PHÂN TẦNG Z-INDEX (ELEVATION)
================================================================
- Canvas Lưới: `z-0`
- Base Appointment Card: `z-10`
- Nested Card (Ca lồng pha Ủ): `z-20` (Nổi trên ca mẹ để nhận click chuột/chạm)
- Ghost Drag Preview (Bóng ma): `z-30 opacity-70`
- Sticky Header Cột Thợ: `z-40` (Ghim cố định ở đỉnh khi cuộn)
- Detail Modal Popup: `z-50`

Cài đặt bổ sung vào `app.css` hoặc `tailwind.config.js` nếu cần thiết, sau đó Refactor `SchedulerGrid.razor`, `SchedulerBlock.razor` và `AppointmentDetailPopup.razor` theo đúng bộ Spec toàn diện này!