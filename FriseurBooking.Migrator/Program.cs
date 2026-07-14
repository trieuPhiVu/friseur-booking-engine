using System.Net.Sockets;
using System.Reflection;
using DbUp;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace FriseurBooking.Migrator
{
    class Program
    {
        static int Main(string[] args)
        {
            // 1. Đọc cấu hình thông minh:
            //    - Đọc appsettings.json làm nền.
            //    - Đọc appsettings.Development.json nếu đang chạy ở máy local (giúp lấy mật khẩu DB local của anh Bân).
            //    - Cuối cùng, biến môi trường (Docker Compose / Render) đè lên trên cùng để làm cấu hình chạy thật.

            // Mặc định là Production nếu không cấu hình môi trường dưới local
            // 1. Tự động nhận diện môi trường thông minh
            #if DEBUG
                var environment = "Development"; // Chạy dưới máy local (F5 hoặc dotnet run mặc định) luôn là Development
            #else
                var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production"; // Chạy trong Docker / Render
            #endif

            var configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddJsonFile($"appsettings.{environment}.json", optional: false, reloadOnChange: false) 
                .AddEnvironmentVariables()
                .Build();

            var connectionString = configuration.GetConnectionString("PostgresConnection");
            // Dòng này trong code của anh sẽ in ra chuỗi kết nối thực tế mà App đang cầm găm trong tay
            Console.WriteLine($"[INFO] Connection target => {MaskPassword(connectionString)}");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine(
                    "Lỗi: Không tìm thấy 'PostgresConnection'. Hãy set ConnectionStrings__PostgresConnection hoặc appsettings.json.");
                Console.ResetColor();
                return -1;
            }

            // Log ra chuỗi kết nối (đã che mật khẩu) để biết CHẮC CHẮN đang trỏ vào host nào.
            Console.WriteLine($"[INFO] Connection target => {MaskPassword(connectionString)}");

            // 2. Chờ PostgreSQL sẵn sàng (retry) để tránh sập khi DB khởi động chậm hơn Migrator.
            if (!WaitForDatabase(connectionString, maxAttempts: 12, delaySeconds: 5))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Toang! Hết số lần thử mà PostgreSQL vẫn chưa sẵn sàng. Dừng Migrator.");
                Console.ResetColor();
                return -1;
            }

            Console.WriteLine("Đang kiểm tra và khởi tạo Database nếu chưa có...");
            // 3. Tự động tạo Database trống nếu chưa tồn tại
            EnsureDatabase.For.PostgresqlDatabase(connectionString);

            // 4. Cấu hình DbUp để quét các file SQL nhúng (Embedded Resources)
            var upgrader = DeployChanges.To
                .PostgresqlDatabase(connectionString)
                .WithScriptsEmbeddedInAssembly(Assembly.GetExecutingAssembly())
                .LogToConsole()
                .Build();

            Console.WriteLine("Đang bắt đầu chạy các file Migration SQL...");
            // 5. Thực thi nâng cấp/cập nhật Database
            var result = upgrader.PerformUpgrade();

            // 6. Kiểm tra kết quả
            if (!result.Successful)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Toang rồi anh ơi! Lỗi Migration rồi:");
                Console.WriteLine(result.Error);
                Console.ResetColor();

#if DEBUG
                Console.ReadLine();
#endif

                return -1;
            }

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("Mượt mà luôn! Cập nhật Database thành công rực rỡ.");
            Console.ResetColor();

            return 0;
        }

        /// <summary>
        /// Thử mở kết nối tới PostgreSQL nhiều lần cho tới khi server sẵn sàng.
        /// Kết nối vào database hệ thống "postgres" vì DB đích có thể chưa được tạo.
        /// </summary>
        static bool WaitForDatabase(string connectionString, int maxAttempts, int delaySeconds)
        {
            // Đổi target sang DB "postgres" (luôn tồn tại) và đặt timeout ngắn cho mỗi lần thử.
            var probeConnStr = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = "postgres",
                Timeout = 5
            }.ConnectionString;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    using var connection = new NpgsqlConnection(probeConnStr);
                    connection.Open();
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"[INFO] PostgreSQL đã sẵn sàng (thử lần {attempt}/{maxAttempts}).");
                    Console.ResetColor();
                    return true;
                }
                catch (Exception ex) when (ex is NpgsqlException || ex is SocketException || ex is TimeoutException)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine(
                        $"[WARN] Lần {attempt}/{maxAttempts}: DB chưa sẵn sàng ({ex.Message}). Chờ {delaySeconds}s rồi thử lại...");
                    Console.ResetColor();

                    if (attempt < maxAttempts)
                        Thread.Sleep(TimeSpan.FromSeconds(delaySeconds));
                }
            }

            return false;
        }

        /// <summary>Che mật khẩu trong chuỗi kết nối trước khi in ra log.</summary>
        static string MaskPassword(string connectionString)
        {
            try
            {
                var builder = new NpgsqlConnectionStringBuilder(connectionString);
                if (!string.IsNullOrEmpty(builder.Password))
                    builder.Password = "******";
                return builder.ConnectionString;
            }
            catch
            {
                return "(không đọc được connection string)";
            }
        }
    }
}