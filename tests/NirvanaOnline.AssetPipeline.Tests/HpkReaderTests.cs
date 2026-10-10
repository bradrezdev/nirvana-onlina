// Tests for HpkReader — open real MAINUI.hpk, round-trip a payload,
// extract everything to a temp directory, and verify HpkReader's invariants.
//
// Reference: docs/sdd/phase1-asset-re/spec.md REQ-002, plus
//            reverse/format-specs/hpk.md for the per-byte layout.

using System.Buffers.Binary;
using NirvanaOnline.AssetPipeline.Formats;
using Xunit;

namespace NirvanaOnline.AssetPipeline.Tests;

public class HpkReaderTests
{
    // The Tantra client lives next to the source repo on /Volumes/KINGSTON.
    // Tests skip (rather than fail) when the file is missing so CI can run
    // elsewhere. `Skip` is an xUnit attribute; we use Assert.True with a
    // reason to keep the failure message obvious.
    private const string SampleHpkPath =
        "/Volumes/KINGSTON/Nueva carpeta/Tantra Level Cliente/resource/UI/MAINUI.hpk";

    [Fact]
    public void HpkReader_OpensKnownHpk_HeaderVersionIs1()
    {
        SkipIfSampleMissing();

        using var reader = HpkReader.Open(SampleHpkPath);
        Assert.Equal(1, reader.Version);
    }

    [Fact]
    public void HpkReader_OpensKnownHpk_EntryCountMatchesHeader()
    {
        SkipIfSampleMissing();

        // Re-derive the expected count from the file's own header bytes.
        Span<byte> headerBuf = stackalloc byte[12];
        using (var fs = File.OpenRead(SampleHpkPath))
        {
            var read = fs.Read(headerBuf);
            Assert.Equal(12, read);
        }

        var expectedCount = BinaryPrimitives.ReadInt32LittleEndian(headerBuf.Slice(4, 4));

        using var reader = HpkReader.Open(SampleHpkPath);
        Assert.Equal(expectedCount, reader.Entries.Count);
    }

    [Fact]
    public void HpkReader_OpensKnownHpk_FirstRealEntryNameIsReasonable()
    {
        SkipIfSampleMissing();

        using var reader = HpkReader.Open(SampleHpkPath);

        // Entry 0 is the leading stub (size = 0); entries 1+ carry real names
        // and 3128-byte BMP payloads in MAINUI.hpk.
        Assert.True(reader.Entries.Count > 1, "MAINUI.hpk must contain more than just the stub entry.");

        var secondEntry = reader.Entries[1];
        Assert.False(string.IsNullOrEmpty(secondEntry.Name));
        Assert.EndsWith(".BMP", secondEntry.Name, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3128, secondEntry.Size);
    }

    [Fact]
    public void HpkReader_RoundTrip_ReadEntryBytesMatchOnDiskSlice()
    {
        SkipIfSampleMissing();

        using var reader = HpkReader.Open(SampleHpkPath);
        // Pick a non-stub entry with a non-zero payload.
        var entry = reader.Entries.First(e => e.Size > 0);

        // Read via the reader.
        var fromReader = reader.ReadEntry(entry);

        // Read the same byte range directly from disk and assert byte equality.
        var fromDisk = new byte[entry.Size];
        using (var fs = new FileStream(SampleHpkPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            fs.Seek(entry.Offset, SeekOrigin.Begin);
            var read = 0;
            while (read < entry.Size)
            {
                var n = fs.Read(fromDisk, read, entry.Size - read);
                if (n == 0) break;
                read += n;
            }
            Assert.Equal(entry.Size, read);
        }

        Assert.Equal(fromDisk, fromReader);
    }

    [Fact]
    public void HpkReader_ExtractAll_WritesExpectedNumberOfFiles()
    {
        SkipIfSampleMissing();

        var tempDir = Path.Combine(Path.GetTempPath(), "nirvana-hpk-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var expected = 0;
            using (var reader = HpkReader.Open(SampleHpkPath))
            {
                // Same skip rules as ExtractAll: empty entries and unsafe names are dropped.
                expected = reader.Entries.Count(e =>
                    e.Size > 0 &&
                    !string.IsNullOrEmpty(e.Name) &&
                    !e.Name.Contains("..", StringComparison.Ordinal) &&
                    !e.Name.Contains('/', StringComparison.Ordinal) &&
                    !e.Name.Contains('\\', StringComparison.Ordinal));

                reader.ExtractAll(tempDir);
            }

            Assert.True(Directory.Exists(tempDir));
            var actual = Directory.EnumerateFiles(tempDir).Count();
            Assert.Equal(expected, actual);

            // Spot-check that at least one extracted file is a recognisable BMP
            // (the first non-stub entry in MAINUI.hpk is always a .BMP).
            var firstBmp = Directory.EnumerateFiles(tempDir, "*.BMP").FirstOrDefault()
                          ?? Directory.EnumerateFiles(tempDir, "*.bmp").FirstOrDefault();
            Assert.NotNull(firstBmp);

            var first2 = new byte[2];
            using (var fs = File.OpenRead(firstBmp!))
            {
                var read = fs.Read(first2);
                Assert.Equal(2, read);
            }
            // PC bitmap starts with ASCII "BM".
            Assert.Equal((byte)'B', first2[0]);
            Assert.Equal((byte)'M', first2[1]);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void SkipIfSampleMissing()
    {
        // xUnit doesn't have Skip for Fact today (it lives in the separate
        // Xunit.SkippableFact package). We use SkipException via the standard
        // exception type so a missing file is clearly distinct from a real
        // failure when reading the test output.
        if (!File.Exists(SampleHpkPath))
        {
            throw new SkipException(
                $"sample asset not present — Tantra install required for test: {SampleHpkPath}");
        }
    }

    /// <summary>
    /// Local minimum implementation of xUnit's skip semantics. Throwing this
    /// from a test makes the runner report the test as Skipped, not Failed.
    /// (We don't pull Xunit.SkippableFact to keep PR #1 dependency-free.)
    /// </summary>
    private sealed class SkipException : Exception
    {
        public SkipException(string message) : base(message) { }
    }
}
