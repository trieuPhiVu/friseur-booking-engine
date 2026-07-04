using FriseurBooking.Domain.Entities.DTOs;
using FriseurBooking.Domain.Services;
namespace FriseurBooking.Domain.Tests;

public class BookingTimelineBuilderTests
{
    [Fact]
    public void BuildTimelines_TichLuyTaiThucTe_PhaiVeBanDoRAMChinhXacTuyetDoi()
    {
        // ARRANGE: Giả lập 2 lịch hẹn cũ trong ngày
        var baseDate = DateTime.Today;
        
        var existingAppointments = new List<AppointmentTimeData>
        {
            // Ca 1: Ca Hóa Chất lúc 09:00 (Index 0)
            // Cắt/Vào thuốc: 60p (2 blocks) -> Ô 0, 1
            // Chờ thuốc ngấm: 30p (1 block) -> Ô 2 (Thợ rảnh)
            // Sấy tạo kiểu: 30p (1 block)  -> Ô 3
            new AppointmentTimeData(
                StartTime: baseDate.AddHours(9),               // 09:00 (Index 0)
                ServiceEnd: baseDate.AddHours(10),             // 10:00 (Index 2)
                WaitingEnd: baseDate.AddHours(10).AddMinutes(30), // 10:30 (Index 3)
                EndTime: baseDate.AddHours(11),                // 11:00 (Index 4)
                IsChemical: true,
                IsCutting: false
            ),

            // Ca 2: Ca Cắt Tóc trùng giờ lúc 09:30 (Index 1)
            // Cắt tóc: 30p (1 block) -> Ô 1
            // Không chờ: 0p
            // Sấy hoàn thiện: 30p (1 block) -> Ô 2
            new AppointmentTimeData(
                StartTime: baseDate.AddHours(9).AddMinutes(30), // 09:30 (Index 1)
                ServiceEnd: baseDate.AddHours(10),             // 10:00 (Index 2)
                WaitingEnd: baseDate.AddHours(10),             // 10:00 (Index 2)
                EndTime: baseDate.AddHours(10).AddMinutes(30), // 10:30 (Index 3)
                IsChemical: false,
                IsCutting: true
            )
        };

        // ACT: Băm danh sách thành bản đồ RAM
        var (staffTimeline, chemicalTimeline, cuttingTimeline) = 
            BookingEngine.BuildTimelines(existingAppointments);

        // ASSERT: 1. Kiểm tra mảng Cắt Tóc độc quyền (CuttingTimeLine)
        // Ca 2 cắt tóc lúc 09:30 (Index 1) -> Ô 1 phải ghi nhận tải = 1
        Assert.Equal(1, cuttingTimeline[1]);
        Assert.Equal(0, cuttingTimeline[0]); // Ô 0 không ai cắt

        // ASSERT: 2. Kiểm tra mảng Hóa Chất độc lập (ChemicalTimeLine)
        // Ca 1 làm hóa chất từ 09:00 - 10:00 (Index 0 và 1) -> Phải ghi nhận tải
        Assert.Equal(1, chemicalTimeline[0]);
        Assert.Equal(1, chemicalTimeline[1]);
        Assert.Equal(0, chemicalTimeline[2]); // Ô 2 là pha chờ, không tính tải hóa chất kĩ thuật

        // ASSERT: 3. Kiểm tra mảng Tải Tổng Hợp chí mạng (StaffTimeLine)
        // Ô 0: Chỉ có ca 1 làm kĩ thuật -> Tải = 1
        Assert.Equal(1, staffTimeline[0]);

        // Ô 1: Ca 1 làm kĩ thuật hóa chất ĐỒNG THỜI Ca 2 đang cắt tóc -> Tải cộng dồn = 2!
        Assert.Equal(2, staffTimeline[1]);

        // Ô 2: Ca 1 đang NGỒI CHỜ (thợ không làm) NHƯNG Ca 2 đang SẤY TÓC -> Tải tổng hợp = 1!
        Assert.Equal(1, staffTimeline[2]);

        // Ô 3: Ca 1 đang SẤY TÓC, Ca 2 đã về -> Tải tổng hợp = 1!
        Assert.Equal(1, staffTimeline[3]);

        // Ô 4 trở đi: Tiệm trống trơn -> Tải = 0
        Assert.Equal(0, staffTimeline[4]);
    }

    [Fact]
    public void BuildTimelines_CaHenTranBienNgay_PhaiTuVeAnToanKhongCrashLoiMang()
    {
        // ARRANGE: Một ca hẹn ma quái đặt sát giờ đóng cửa và kéo dài lố qua đêm
        var baseDate = DateTime.Today;
        var edgeAppointments = new List<AppointmentTimeData>
        {
            new AppointmentTimeData(
                StartTime: baseDate.AddHours(18), // Giả sử block gần cuối ngày (Index 18)
                ServiceEnd: baseDate.AddHours(19),
                WaitingEnd: baseDate.AddHours(19),
                EndTime: baseDate.AddHours(22),   // Kéo dài lố biên ngày (vượt quá 20 blocks của tiệm)
                IsChemical: false,
                IsCutting: true
            )
        };

        // ACT & ASSERT: Chạy thử xem có bị văng lỗi IndexOutOfRangeException không
        var exception = Record.Exception(() => BookingEngine.BuildTimelines(edgeAppointments));
        
        // Yêu cầu tối thượng: Không được crash ứng dụng!
        Assert.Null(exception);
    }
}