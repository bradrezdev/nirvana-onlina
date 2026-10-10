// Tests for TmbReader - the .tmb mesh bundle format.
//
// NOTE: The .tmb is not a clean PAK like .hpk. The header has version (1) and
// entry count, but the offset/size fields inside the 40-byte entry table are not
// reliable for every sample (small files have degenerate zeros; large files
// have sub-headers after the entry table). The tests assert what we can rely
// on cross-sample: header version, entry count, and a non-empty first name.

using NirvanaOnline.AssetPipeline.Formats;
using Xunit;

namespace NirvanaOnline.AssetPipeline.Tests;

public class TmbReaderTests
{
    private const string SmallTmbPath = "/Volumes/KINGSTON/Nueva carpeta/Tantra Level Cliente/resource/object/PC/Mesh/PC_Asura_Basic.tmb";
    private const string LargeTmbPath = "/Volumes/KINGSTON/Nueva carpeta/Tantra Level Cliente/resource/object/PC/Mesh/PC_ASU_CostumeA.tmb";

    [Fact]
    public void TmbReader_SmallFile_HeaderIsVersion1WithTwoEntries()
    {
        if (!File.Exists(SmallTmbPath))
        {
            return; // sample asset not present
        }

        using var reader = TmbReader.Open(SmallTmbPath);

        Assert.Equal(1, reader.Version);
        Assert.Equal(2, reader.Entries.Count);
    }

    [Fact]
    public void TmbReader_FirstSubMeshName_IsNonEmptyAscii()
    {
        if (!File.Exists(SmallTmbPath) && !File.Exists(LargeTmbPath))
        {
            return; // sample assets not present
        }

        // Try the small file first; fall back to large if the small one is missing.
        var path = File.Exists(SmallTmbPath) ? SmallTmbPath : LargeTmbPath;
        using var reader = TmbReader.Open(path);

        Assert.True(reader.Entries.Count > 0);
        var firstName = reader.Entries[0].Name;
        Assert.False(string.IsNullOrEmpty(firstName));
        Assert.True(firstName.Length >= 3);
        Assert.True(firstName.All(c => c >= 0x20 && c < 0x7F), $"first name is not pure ASCII: {firstName}");
    }
}

