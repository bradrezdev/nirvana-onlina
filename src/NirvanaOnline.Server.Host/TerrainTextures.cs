namespace NirvanaOnline.Local;

internal static class TerrainTextures
{
    private static readonly (string Extension, string Mime)[] Formats =
    [
        (".png", "image/png"), (".webp", "image/webp"), (".jpg", "image/jpeg"),
        (".jpeg", "image/jpeg"), (".dds", "application/octet-stream")
    ];

    internal static IResult Read(string directory, string slot)
    {
        if (slot is not ("grass" or "path" or "rock" or "water"))
            return Results.NotFound();

        foreach (var (extension, mime) in Formats)
        {
            var file = new FileInfo(Path.Combine(directory, slot + extension));
            if (!file.Exists) continue;
            try
            {
                var stream = file.OpenRead();
                if (stream.Length is <= 0 or > 8 * 1024 * 1024)
                {
                    stream.Dispose();
                    return Results.Problem("Texture must be between 1 byte and 8 MiB.", statusCode: 422);
                }
                return Results.File(stream, mime);
            }
            catch (IOException)
            {
                return Results.Problem("Could not read the local terrain texture.", statusCode: 422);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Problem("Could not read the local terrain texture.", statusCode: 422);
            }
        }
        return Results.NoContent();
    }
}
