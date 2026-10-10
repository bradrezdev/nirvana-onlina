// TccVisualizer - writes a PNG visualisation of the first N bytes of a .tcc
// data area as a square greyscale image. NOT a real heightmap render; the
// .tcc data area is a sparse array of (index, value) pairs and its actual
// geometry layout is unknown until Phase 3 Ghidra RE. This is only useful as
// a "this file has data here" sanity check.

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace NirvanaOnline.AssetPipeline.Formats;

public static class TccVisualizer
{
    /// <summary>
    /// Renders the first <paramref name="previewByteCount"/> bytes of the .tcc data
    /// area as a square greyscale PNG.
    /// </summary>
    public static void WritePreviewPng(TccReader reader, string outPath, int previewByteCount = 65536)
    {
        if (reader is null) throw new ArgumentNullException(nameof(reader));
        if (string.IsNullOrEmpty(outPath)) throw new ArgumentException("path required", nameof(outPath));

        var bytes = reader.ReadFirstBytes(previewByteCount);
        var side = (int)Math.Ceiling(Math.Sqrt(bytes.Length));
        if (side < 1) side = 1;

        using var image = new Image<L8>(side, side);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < side; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < side; x++)
                {
                    var idx = y * side + x;
                    row[x] = new L8(idx < bytes.Length ? bytes[idx] : (byte)0);
                }
            }
        });

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        image.SaveAsPng(outPath);
    }
}
