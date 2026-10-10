// DumpHeaderCommand - dumps the first 64 bytes of any file as hex+ASCII.
//
// Used as the reverse-engineering "starting point" command: when you find a new
// binary format on disk, run `dump-header <path>` to see the first 8 rows of
// the file before you commit to writing a dedicated parser.
//
// REQ-001 acceptance:
//   - dump-header <existing>        -> prints 64-byte hex+ASCII, exit 0
//   - dump-header <missing>         -> stderr "file not found", exit 1
//   - dump-header <shorter-than-64> -> prints whatever bytes exist, exit 0

namespace NirvanaOnline.AssetPipeline.Commands;

/// <summary>
/// Hand-rolled hex+ASCII dump of the first up-to-64 bytes of a file path.
/// No NuGet packages; just <c>Span&lt;byte&gt;</c> + <see cref="Stream"/>.
/// </summary>
public static class DumpHeaderCommand
{
    private const int DumpBytes = 64;
    private const int RowWidth = 8;

    /// <summary>
    /// Returns process exit code. 0 = printed successfully (including the
    /// &lt; 64 byte case). 1 = the path did not exist or no path was given.
    /// </summary>
    public static int Run(string[] args)
    {
        if (args.Length == 0 || string.IsNullOrEmpty(args[0]))
        {
            Console.Error.WriteLine("usage: dump-header <path>");
            return 1;
        }

        var path = args[0];
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"dump-header: file not found: {path}");
            return 1;
        }

        using var fs = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: DumpBytes,
            FileOptions.SequentialScan);

        var length = (int)Math.Min(DumpBytes, fs.Length);
        Span<byte> buf = stackalloc byte[length];
        var read = fs.Read(buf);
        if (read != length)
        {
            throw new EndOfStreamException(
                $"dump-header: expected {length} bytes from '{path}', got {read}.");
        }

        Console.WriteLine($"# dump-header: {path}  ({fs.Length} bytes total, {length} shown)");
        for (var rowStart = 0; rowStart < length; rowStart += RowWidth)
        {
            var rowLen = Math.Min(RowWidth, length - rowStart);
            DumpRow(buf, rowStart, rowLen);
        }
        return 0;
    }

    private static void DumpRow(ReadOnlySpan<byte> buf, int rowStart, int rowLen)
    {
        // Offset column: 8 hex digits.
        Console.Write($"{rowStart:x8}: ");

        // Hex columns: 2 chars per byte, space after each byte.
        for (var i = 0; i < RowWidth; i++)
        {
            if (i < rowLen)
            {
                Console.Write($"{buf[rowStart + i]:x2} ");
            }
            else
            {
                // Pad so the ASCII column lines up with full rows.
                Console.Write("   ");
            }
        }

        // ASCII column: printable bytes; everything else replaced with '.'.
        Console.Write(' ');
        for (var i = 0; i < rowLen; i++)
        {
            var b = buf[rowStart + i];
            var c = (b >= 0x20 && b < 0x7F) ? (char)b : '.';
            Console.Write(c);
        }

        Console.WriteLine();
    }
}
