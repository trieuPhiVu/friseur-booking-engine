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
            // 1. Đọc cấu hình: appsettings.json làm nền, biến môi trường (Docker Compose) đè lên trên.
            //    Vì AddEnvironmentVariables() được gọi SAU cùng nên nó luôn thắng giá trị trong json.
            //    optional: true => trong container có thể chạy hoàn toàn bằng biến môi trường mà không cần file json.
            var configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddEnvironmentVariables()
                .Build();

            var connectionString = configuration.GetConnectionString("PostgresConnection");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Lỗi: Không tìm thấy 'PostgresConnection'. Hãy set ConnectionStrings__PostgresConnection hoặc appsettings.json.");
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
                    Console.WriteLine($"[WARN] Lần {attempt}/{maxAttempts}: DB chưa sẵn sàng ({ex.Message}). Chờ {delaySeconds}s rồi thử lại...");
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
