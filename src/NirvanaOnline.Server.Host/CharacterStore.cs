using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NirvanaOnline.Local;

internal interface ICharacterStore
{
    Task<Character[]> Load();
    Task Save(Character character, IEnumerable<Character> all);
}

internal sealed class FileCharacterStore(string path) : ICharacterStore
{
    private readonly string savePath = Path.GetFullPath(path);

    public async Task<Character[]> Load() => File.Exists(savePath)
        ? JsonSerializer.Deserialize<Character[]>(await File.ReadAllTextAsync(savePath), WorldDefinition.Json)
            ?? throw new InvalidDataException("Invalid character save.")
        : [];

    public async Task Save(Character character, IEnumerable<Character> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
        var next = all.Where(p => p.Id != character.Id).Append(character).ToArray();
        var temp = savePath + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(next, WorldDefinition.Json));
            File.Move(temp, savePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}

internal sealed class SupabaseCharacterStore(HttpClient client, string secret) : ICharacterStore
{
    private sealed record Row(Guid Id, [property:JsonPropertyName("owner_id")] Guid Owner, Character Data);

    private HttpRequestMessage Request(HttpMethod method, string query)
    {
        var request = new HttpRequestMessage(method, "rest/v1/nirvana_characters?" + query);
        request.Headers.Add("apikey", secret);
        return request;
    }

    private sealed record TechniqueRow(WeaponTechnique Definition);

    public async Task<TechniqueBook> LoadTechniques()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,"rest/v1/nirvana_weapon_techniques?select=definition&order=display_order&limit=100");
        request.Headers.Add("apikey",secret);
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var entries = await response.Content.ReadFromJsonAsync<TechniqueRow[]>(WorldDefinition.Json)
            ?? throw new InvalidDataException("No weapon techniques in Supabase.");
        return new(entries.Select(entry=>entry.Definition).ToArray());
    }

    public async Task<Character[]> Load()
    {
        var results = new List<Character>();
        // The hosted alpha intentionally keeps a single, bounded world.
        for (var offset = 0; ; offset += 100)
        {
            using var request = Request(HttpMethod.Get, $"select=id,owner_id,data&order=id&limit=100&offset={offset}");
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var rows = await response.Content.ReadFromJsonAsync<Row[]>(WorldDefinition.Json)
                ?? throw new InvalidDataException("Invalid Nirvana character rows.");
            if (rows.Any(row => row.Id != row.Data.Id || row.Owner != row.Data.Owner))
                throw new InvalidDataException("Nirvana character ownership did not match the snapshot.");
            results.AddRange(rows.Select(row => row.Data));
            if (rows.Length < 100) return results.ToArray();
            if (results.Count > LocalWorld.HostedLimit)
                throw new InvalidDataException("This hosted preview exceeded its character capacity.");
        }
    }

    public async Task Save(Character character, IEnumerable<Character> all)
    {
        using var request = Request(HttpMethod.Post, "on_conflict=id");
        request.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
        request.Content = JsonContent.Create(new Row(character.Id, character.Owner
            ?? throw new InvalidOperationException("Hosted characters must have an owner."), character), options: WorldDefinition.Json);
        try
        {
            using var response = await client.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Conflict)
                throw new GameError("El nombre del personaje ya está en uso.", 409);
            if (!response.IsSuccessStatusCode)
                throw new GameError("No se pudo guardar. Vuelve a intentarlo.", 503);
        }
        catch (HttpRequestException) { throw new GameError("No se pudo guardar. Vuelve a intentarlo.", 503); }
        catch (TaskCanceledException) { throw new GameError("No se pudo guardar. Vuelve a intentarlo.", 503); }
    }
}
