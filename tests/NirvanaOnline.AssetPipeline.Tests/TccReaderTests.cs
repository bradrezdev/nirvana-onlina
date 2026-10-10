// Tests for TccReader + TccVisualizer.

using System.IO;
using NirvanaOnline.AssetPipeline.Formats;
using SixLabors.ImageSharp;
using Xunit;

namespace NirvanaOnline.AssetPipeline.Tests;

public class TccReaderTests
{
    private const string SampleTccPath = "/Volumes/KINGSTON/Nueva carpeta/Tantra Level Cliente/resource/map/Jina1st/MAP_Jina1st.tcc";

    [Fact]
    public void TccReader_OpensKnownTcc_HeaderHasExpectedMagic()
    {
        if (!File.Exists(SampleTccPath))
        {
            return; // sample asset not present
        }

        using var reader = TccReader.Open(SampleTccPath);

        Assert.Equal("TANTRA_MAP", reader.Header.Magic);
        Assert.Equal("1.3", reader.Header.Version);
        Assert.Equal(64, reader.DataAreaOffset);
    }

    [Fact]
    public void TccReader_BuildTimestamp_IsFrom2004()
    {
        if (!File.Exists(SampleTccPath))
        {
            return; // sample asset not present
        }

        using var reader = TccReader.Open(SampleTccPath);

        // All current Tantra map .tcc files were built 2004-04-27 according to the
        // agent's exploration; we just check the year as a basic sanity check.
        Assert.Contains("2004", reader.Header.BuildTimestamp);
    }

    [Fact]
    public void TccVisualizer_WritesPng_ThatOpensAsImage()
    {
        if (!File.Exists(SampleTccPath))
        {
            return; // sample asset not present
        }

        var outPath = Path.Combine(Path.GetTempPath(), "nirvana-tcc-test-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            using (var reader = TccReader.Open(SampleTccPath))
            {
                TccVisualizer.WritePreviewPng(reader, outPath, previewByteCount: 4096);
            }
            Assert.True(File.Exists(outPath));
            using var image = Image.Load(outPath);
            Assert.True(image.Width > 0);
            Assert.True(image.Height > 0);
        }
        finally
        {
            if (File.Exists(outPath)) File.Delete(outPath);
        }
    }
}
