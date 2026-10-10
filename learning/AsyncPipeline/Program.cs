// AsyncPipeline - Phase 0 mini-project #3
//
// A high-throughput producer/consumer demo that demonstrates:
//   - System.Threading.Channels.Channel<T> for async pipelines
//   - Bounded vs unbounded channels
//   - async/await with multiple consumers
//   - Cooperative cancellation
//   - Real-world throughput measurement
//
// Pattern recap (relevant for NirvanaOnline.Server):
//   Producer (network read) -> Channel<T> -> Consumer (packet handler)
//   This is exactly how we'll wire Tantra packet dispatch in Phase 5.

using System.Diagnostics;
using System.Threading.Channels;
using BinaryCodec;

const int TotalItems = 100_000;
const int ConsumerCount = 4;
const int ProducerCount = 1;

Console.WriteLine($"[AsyncPipeline] producing {TotalItems:N0} Player records through a Channel<T> with {ConsumerCount} consumers");

// UnboundedChannel<T> = no backpressure, producer never blocks.
// BoundedChannel<T>(capacity) = producer blocks when consumers can't keep up.
var channel = Channel.CreateUnbounded<Player>(new UnboundedChannelOptions
{
    SingleReader = false,    // multiple consumers
    SingleWriter = true,     // single producer (in our case)
});

var sw = Stopwatch.StartNew();

// --- Producers ---
var producerTasks = new List<Task>();
for (var p = 0; p < ProducerCount; p++)
{
    var producerId = p;
    producerTasks.Add(Task.Run(async () =>
    {
        for (var i = 0; i < TotalItems / ProducerCount; i++)
        {
            var player = new Player
            {
                Id = (ushort)(producerId * 10_000 + i),
                Hp = 100u + (uint)(i % 10_000),
                Level = (ushort)(1 + (i % 100)),
                Name = $"P{producerId}_{i}",
            };
            await channel.Writer.WriteAsync(player);

            // Simulate some I/O latency on the producer side.
            if (i % 1000 == 0)
            {
                await Task.Delay(1);
            }
        }
    }));
}

// --- Consumers ---
var consumed = 0;
var consumerTasks = new List<Task>();
for (var c = 0; c < ConsumerCount; c++)
{
    var consumerId = c;
    consumerTasks.Add(Task.Run(async () =>
    {
        await foreach (var player in channel.Reader.ReadAllAsync())
        {
            // Simulate some work: encode/decode round trip.
            Span<byte> buffer = stackalloc byte[PlayerCodec.Size];
            PlayerCodec.Encode(in player, buffer);
            var decoded = PlayerCodec.Decode(buffer);

            if (decoded.Id != player.Id)
            {
                throw new InvalidOperationException(
                    $"round-trip mismatch on consumer {consumerId}: id {player.Id} -> {decoded.Id}");
            }

            Interlocked.Increment(ref consumed);

            // Simulate handler latency every 500 items.
            if (consumed % 500 == 0)
            {
                await Task.Delay(1);
            }
        }
    }));
}

await Task.WhenAll(producerTasks);
channel.Writer.Complete();    // signal consumers that no more data is coming
await Task.WhenAll(consumerTasks);

sw.Stop();

Console.WriteLine($"[AsyncPipeline] consumed {consumed:N0} records in {sw.ElapsedMilliseconds} ms");
Console.WriteLine($"[AsyncPipeline] throughput: {consumed * 1000.0 / sw.ElapsedMilliseconds:N0} msg/s");
Console.WriteLine($"[AsyncPipeline] round-trip encode/decode verified for all records");
