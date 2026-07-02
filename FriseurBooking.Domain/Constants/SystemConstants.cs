namespace FriseurBooking.Domain.Constants;

public static class SystemConstants
{
    public static class Staff
    {
        // Định nghĩa một Guid cố định chuẩn RFC 4122 cho Thợ Ảo
        public static readonly Guid UnassignedStaffId = Guid.Parse("00000000-0000-0000-0000-000000000000"); 
    }
}