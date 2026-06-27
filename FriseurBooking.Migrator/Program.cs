using System.Reflection;
using DbUp;
using Microsoft.Extensions.Configuration;

namespace FriseurBooking.Migrator
{
    class Program
    {
        static int Main(string[] args)
        {
            // 1. Đọc Connection String từ file appsettings.json
            var configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .Build();

            var connectionString = configuration.GetConnectionString("PostgresConnection");

            if (string.IsNullOrEmpty(connectionString))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Lỗi: Không tìm thấy 'PostgresConnection' trong appsettings.json nha anh Bân!");
                Console.ResetColor();
                return -1;
            }

            Console.WriteLine("Đang kiểm tra và khởi tạo Database nếu chưa có...");
            // 2. Tự động tạo Database trống trên Docker nếu nó chưa tồn tại
            EnsureDatabase.For.PostgresqlDatabase(connectionString);

            // 3. Cấu hình DbUp để quét các file SQL nhúng (Embedded Resources)
            var upgrader = DeployChanges.To
                .PostgresqlDatabase(connectionString)
                .WithScriptsEmbeddedInAssembly(Assembly.GetExecutingAssembly()) // Quét toàn bộ file .sql trong dự án này
                .LogToConsole() // Bật log để nhìn thấy các file SQL chạy trên màn hình Console
                .Build();

            Console.WriteLine("Đang bắt đầu chạy các file Migration SQL...");
            // 4. Thực thi nâng cấp/cập nhật Database
            var result = upgrader.PerformUpgrade();

            // 5. Kiểm tra kết quả xem có lỗi cú pháp SQL nào không
            if (!result.Successful)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Toang rồi anh ơi! Lỗi Migration rồi:");
                Console.WriteLine(result.Error);
                Console.ResetColor();
                
                #if DEBUG
                Console.ReadLine(); // Giữ màn hình console lại để anh đọc lỗi khi dev
                #endif
                
                return -1;
            }

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("Mượt mà luôn! Cập nhật Database thành công rực rỡ.");
            Console.ResetColor();
            
            return 0;
        }
    }
}