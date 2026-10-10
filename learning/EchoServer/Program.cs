// EchoServer - Phase 0 mini-project #1
//
// A minimal TCP echo server that demonstrates:
//   - TcpListener / Socket (System.Net.Sockets) at a low level
//   - async/await for I/O
//   - Concurrent connection handling
//   - Proper resource disposal
//
// Run:    dotnet run --project learning/EchoServer
// Test:   nc localhost 9000  (then type anything and press Enter)

using System.Net;
using System.Net.Sockets;

const int Port = 9000;
var listener = new TcpListener(IPAddress.Loopback, Port);
listener.Start();
Console.WriteLine($"[EchoServer] listening on tcp://127.0.0.1:{Port}");
Console.WriteLine("[EchoServer] press Ctrl+C to stop");

var connectionCounter = 0;
var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    while (!cts.Token.IsCancellationRequested)
    {
        // AcceptTcpClientAsync blocks until a client connects.
        var client = await listener.AcceptTcpClientAsync(cts.Token);
        var id = Interlocked.Increment(ref connectionCounter);
        _ = HandleClientAsync(client, id, cts.Token);
    }
}
catch (OperationCanceledException)
{
    Console.WriteLine("[EchoServer] shutdown requested");
}
finally
{
    listener.Stop();
}

async Task HandleClientAsync(TcpClient client, int id, CancellationToken ct)
{
    Console.WriteLine($"[EchoServer] client #{id} connected from {client.Client.RemoteEndPoint}");

    // 4 KiB buffer is plenty for an echo server.
    var buffer = new byte[4096];

    try
    {
        await using var stream = client.GetStream();
        while (!ct.IsCancellationRequested)
        {
            int bytesRead = await stream.ReadAsync(buffer, ct);
            if (bytesRead == 0)
            {
                // Client closed the connection cleanly.
                break;
            }

            await stream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
            Console.WriteLine($"[EchoServer] client #{id} echoed {bytesRead} bytes");
        }
    }
    catch (IOException ex)
    {
        Console.WriteLine($"[EchoServer] client #{id} I/O error: {ex.Message}");
    }
    catch (OperationCanceledException)
    {
        // Expected on shutdown.
    }
    finally
    {
        client.Close();
        Console.WriteLine($"[EchoServer] client #{id} disconnected");
    }
}
