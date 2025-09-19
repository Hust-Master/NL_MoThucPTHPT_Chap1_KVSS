using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace KVSS_Server
{
    class Program
    {
        static void Main()
        {
            new KvServer().Start();
        }
    }

    public class KvServer
    {
        private readonly int port;
        private readonly Dictionary<string, string> store = new();
        private readonly DateTime startTime = DateTime.UtcNow;
        private TcpListener listener;

        public KvServer(int port = 5050)
        {
            this.port = port;
        }

        public void Start(CancellationToken cancellationToken = default)
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            Console.WriteLine($"[INFO] Server listening on 127.0.0.1:{port}");

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    if (listener.Pending())
                    {
                        var client = listener.AcceptTcpClient();
                        Console.WriteLine("[INFO] Client connected");

                        // Handle client trong thread riêng để không block server
                        Task.Run(() =>
                        {
                            try
                            {
                                HandleClient(client);
                            }
                            finally
                            {
                                client.Close();
                                Console.WriteLine("[INFO] Client disconnected");
                            }
                        });
                    }
                    else
                    {
                        Thread.Sleep(10); // Tránh busy waiting
                    }
                }
            }
            finally
            {
                listener?.Stop();
            }
        }

        private void HandleClient(TcpClient client)
        {
            using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
            using var writer = new StreamWriter(client.GetStream(), Encoding.UTF8) { NewLine = "\n", AutoFlush = true };

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var response = Process(line);
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] REQ: {line} => RESP: {response}");
                writer.WriteLine(response);

                if (line.StartsWith("KV/1.0 QUIT"))
                    break;
            }
        }

        private string Process(string line)
        {
            if (!line.StartsWith("KV/1.0")) return "426 UPGRADE_REQUIRED";

            var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return "400 BAD_REQUEST";

            var cmd = parts[1].ToUpperInvariant();

            switch (cmd)
            {
                case "PUT":
                    if (parts.Length < 3) return "400 BAD_REQUEST";
                    var kv = parts[2].Split(' ', 2);
                    if (kv.Length < 2) return "400 BAD_REQUEST";
                    var key = kv[0];
                    var val = kv[1];

                    if (store.ContainsKey(key))
                    {
                        store[key] = val;
                        return "200 OK";
                    }
                    else
                    {
                        store[key] = val;
                        return "201 CREATED";
                    }

                case "GET":
                    if (parts.Length < 3) return "400 BAD_REQUEST";
                    if (store.TryGetValue(parts[2], out var value))
                        return $"200 OK {value}";
                    else return "404 NOT_FOUND";

                case "DEL":
                    if (parts.Length < 3) return "400 BAD_REQUEST";
                    if (store.Remove(parts[2].Trim()))
                        return "204 NO_CONTENT";
                    else return "404 NOT_FOUND";

                case "STATS":
                    var uptime = DateTime.UtcNow - startTime;
                    return $"200 OK keys={store.Count} uptime={uptime:c}";

                case "QUIT":
                    return "200 OK";

                default:
                    return "400 BAD_REQUEST";
            }
        }
    }

}
