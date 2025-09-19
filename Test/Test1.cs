using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using KVSS_Server;

namespace Test
{
    [TestClass]
    public class KvServerTests
    {
        private const string HOST = "127.0.0.1";
        private static KvServer server;
        private static Task serverTask;
        private static int PORT = 5050;
        private static CancellationTokenSource cancellationTokenSource;

        [ClassInitialize]
        public static void ClassSetup(TestContext context)
        {
            // Tìm port available
            PORT = FindAvailablePort();

            // Khởi động server một lần cho tất cả tests
            cancellationTokenSource = new CancellationTokenSource();
            server = new KvServer(PORT);
            serverTask = Task.Run(() => server.Start(cancellationTokenSource.Token));

            // Đợi server khởi động
            Task.Delay(1000).Wait();
        }

        [ClassCleanup]
        public static void ClassCleanup()
        {
            // Dừng server sau khi tất cả tests hoàn thành
            try
            {
                cancellationTokenSource?.Cancel();
                serverTask?.Wait(2000);
            }
            catch { }
        }

        private static int FindAvailablePort()
        {
            using var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        // Helper method để gửi command và nhận response
        private string SendCommand(string command)
        {
            for (int retry = 0; retry < 3; retry++)
            {
                try
                {
                    using var client = new TcpClient();
                    client.Connect(HOST, PORT);

                    using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    using var writer = new StreamWriter(stream, Encoding.UTF8) { NewLine = "\n", AutoFlush = true };

                    writer.WriteLine(command);
                    return reader.ReadLine();
                }
                catch (SocketException) when (retry < 2)
                {
                    Thread.Sleep(100); // Đợi một chút trước khi thử lại
                }
            }
            throw new Exception("Cannot connect to server after 3 retries");
        }

        // Helper method để reset server state giữa các tests
        private void ResetServerState()
        {
            // Xóa tất cả keys bằng cách gọi một operation nội bộ
            // Vì server không có CLEAR command, chúng ta sẽ chấp nhận state sharing
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test01_PUT_NewKey_ShouldReturn201Created()
        {
            // Arrange
            string testKey = $"user1_{Guid.NewGuid():N}"; // Unique key để tránh conflict
            string command = $"KV/1.0 PUT {testKey} Alice";

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("201 CREATED", response);
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test02_PUT_ExistingKey_ShouldReturn200OK()
        {
            // Arrange
            string testKey = $"user2_{Guid.NewGuid():N}";
            SendCommand($"KV/1.0 PUT {testKey} Alice");
            string command = $"KV/1.0 PUT {testKey} Bob";

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("200 OK", response);
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test03_GET_ExistingKey_ShouldReturnValue()
        {
            // Arrange
            string testKey = $"user3_{Guid.NewGuid():N}";
            SendCommand($"KV/1.0 PUT {testKey} Alice");
            string command = $"KV/1.0 GET {testKey}";

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("200 OK Alice", response);
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test04_GET_NonExistingKey_ShouldReturn404NotFound()
        {
            // Arrange
            string nonExistentKey = $"nonexistent_{Guid.NewGuid():N}";
            string command = $"KV/1.0 GET {nonExistentKey}";

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("404 NOT_FOUND", response);
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test05_DEL_ExistingKey_ShouldReturn204NoContent()
        {
            // Arrange
            string testKey = $"user5_{Guid.NewGuid():N}";
            SendCommand($"KV/1.0 PUT {testKey} Alice");
            string command = $"KV/1.0 DEL {testKey}";

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("204 NO_CONTENT", response);
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test06_DEL_NonExistingKey_ShouldReturn404NotFound()
        {
            // Arrange
            string nonExistentKey = $"nonexistent_{Guid.NewGuid():N}";
            string command = $"KV/1.0 DEL {nonExistentKey}";

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("404 NOT_FOUND", response);
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test07_STATS_ShouldReturnServerStats()
        {
            // Arrange - Tạo một vài keys để test stats
            string testKey1 = $"stats_test1_{Guid.NewGuid():N}";
            string testKey2 = $"stats_test2_{Guid.NewGuid():N}";
            SendCommand($"KV/1.0 PUT {testKey1} Alice");
            SendCommand($"KV/1.0 PUT {testKey2} Bob");
            string command = "KV/1.0 STATS";

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.IsTrue(response.StartsWith("200 OK keys="));
            Assert.IsTrue(response.Contains("uptime="));
        }

        [TestMethod]
        [TestCategory("Valid Cases")]
        public void Test08_MultipleOperations_ShouldWorkInSequence()
        {
            // Test chuỗi operations thay vì QUIT (vì QUIT sẽ đóng server)
            // Arrange
            string testKey = $"sequence_{Guid.NewGuid():N}";

            // Act & Assert
            string putResponse = SendCommand($"KV/1.0 PUT {testKey} Alice");
            Assert.AreEqual("201 CREATED", putResponse);

            string getResponse = SendCommand($"KV/1.0 GET {testKey}");
            Assert.AreEqual("200 OK Alice", getResponse);

            string updateResponse = SendCommand($"KV/1.0 PUT {testKey} Bob");
            Assert.AreEqual("200 OK", updateResponse);

            string getUpdatedResponse = SendCommand($"KV/1.0 GET {testKey}");
            Assert.AreEqual("200 OK Bob", getUpdatedResponse);

            string delResponse = SendCommand($"KV/1.0 DEL {testKey}");
            Assert.AreEqual("204 NO_CONTENT", delResponse);

            string getDeletedResponse = SendCommand($"KV/1.0 GET {testKey}");
            Assert.AreEqual("404 NOT_FOUND", getDeletedResponse);
        }

        // === ERROR TEST CASES ===

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test09_MissingVersion_ShouldReturn426UpgradeRequired()
        {
            // Arrange
            string command = "PUT user1 Alice"; // Thiếu "KV/1.0"

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("426 UPGRADE_REQUIRED", response);
        }

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test10_InvalidVersion_ShouldReturn426UpgradeRequired()
        {
            // Arrange
            string command = "KV/2.0 PUT user1 Alice"; // Version sai

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("426 UPGRADE_REQUIRED", response);
        }

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test11_PUT_MissingKey_ShouldReturn400BadRequest()
        {
            // Arrange
            string command = "KV/1.0 PUT"; // Thiếu key và value

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("400 BAD_REQUEST", response);
        }

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test12_PUT_MissingValue_ShouldReturn400BadRequest()
        {
            // Arrange
            string command = "KV/1.0 PUT user1"; // Thiếu value

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("400 BAD_REQUEST", response);
        }

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test13_GET_MissingKey_ShouldReturn400BadRequest()
        {
            // Arrange
            string command = "KV/1.0 GET"; // Thiếu key

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("400 BAD_REQUEST", response);
        }

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test14_DEL_MissingKey_ShouldReturn400BadRequest()
        {
            // Arrange
            string command = "KV/1.0 DEL"; // Thiếu key

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("400 BAD_REQUEST", response);
        }

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test15_InvalidCommand_ShouldReturn400BadRequest()
        {
            // Arrange
            string command = "KV/1.0 INVALID"; // Command không hợp lệ

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("400 BAD_REQUEST", response);
        }

        [TestMethod]
        [TestCategory("Error Cases")]
        public void Test16_EmptyCommand_ShouldReturn400BadRequest()
        {
            // Arrange
            string command = "KV/1.0"; // Chỉ có version, thiếu command

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("400 BAD_REQUEST", response);
        }

        // === EDGE CASES ===

        [TestMethod]
        [TestCategory("Edge Cases")]
        public void Test17_PUT_ValueWithSpaces_ShouldWork()
        {
            // Arrange
            string testKey = $"spaces_{Guid.NewGuid():N}";
            string command = $"KV/1.0 PUT {testKey} Alice Bob Charlie"; // Value có nhiều từ

            // Act
            string putResponse = SendCommand(command);
            string getResponse = SendCommand($"KV/1.0 GET {testKey}");

            // Assert
            Assert.AreEqual("201 CREATED", putResponse);
            Assert.AreEqual("200 OK Alice Bob Charlie", getResponse);
        }

        [TestMethod]
        [TestCategory("Edge Cases")]
        public void Test18_CaseInsensitiveCommands_ShouldWork()
        {
            // Arrange
            string testKey = $"case_{Guid.NewGuid():N}";
            string command = $"KV/1.0 put {testKey} Alice"; // Command viết thường

            // Act
            string response = SendCommand(command);

            // Assert
            Assert.AreEqual("201 CREATED", response);
        }
    }
}