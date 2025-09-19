using System.Net.Sockets;
using System.Text;

namespace KVSS_Client
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            var host = "127.0.0.1";
            var port = 5050;
            if (args.Length >= 1) host = args[0];
            if (args.Length >= 2) int.TryParse(args[1], out port);

            try
            { 
                using var client = new TcpClient();
                await client.ConnectAsync(host, port);
                Console.WriteLine($"Connected to {host}:{port}");

                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true) { NewLine = "\n", AutoFlush = true };

                // Print small help
                Console.WriteLine("Type commands using protocol. Example: KV/1.0 PUT key value");
                Console.WriteLine("Type QUIT to close the connection (or send KV/1.0 QUIT)");

                while (true)
                {
                    Console.Write("> ");
                    var line = Console.ReadLine();
                    if (line == null) break;

                    // allow a shorthand: if user types commands without version prefix, prepend it
                    if (!line.StartsWith("KV/1.0")) line = "KV/1.0 " + line;

                    await writer.WriteLineAsync(line);

                    // read response line
                    var resp = await reader.ReadLineAsync();
                    if (resp == null) break;
                    Console.WriteLine(resp);

                    // if user requested quit, break
                    if (line.ToUpperInvariant().Contains(" QUIT")) break;
                }

                client.Close();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error: " + ex.Message);
            }
        }
    }
}
