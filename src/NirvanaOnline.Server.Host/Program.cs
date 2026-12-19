using NirvanaOnline.Local;
using System.Net;

var builder = WebApplication.CreateBuilder(args);
var portText = builder.Configuration["NIRVANA_PORT"] ?? "5080";
if (!int.TryParse(portText, out var port) || port is < 1024 or > 65535)
    throw new InvalidOperationException("NIRVANA_PORT must be between 1024 and 65535.");

builder.WebHost.ConfigureKestrel(server =>
{
    server.Listen(IPAddress.Loopback, port);
    server.Limits.MaxRequestBodySize = 4096;
});

var root = builder.Environment.ContentRootPath;
var worldPath = builder.Configuration["NIRVANA_WORLD"] ?? Path.Combine(root, "world.json");
var savePath = builder.Configuration["NIRVANA_SAVE"] ?? Path.Combine(root, "saves", "characters.json");
var game = new LocalWorld(worldPath, savePath);
var texturePath = builder.Configuration["NIRVANA_TEXTURES"] ?? Path.Combine(root, "textures-local");
var jinaPath = builder.Configuration["NIRVANA_JINA_TERRAIN"] ?? Path.Combine(texturePath, "TerrainTex.hpk");
var jina = JinaTerrain.Open(jinaPath);
var app = builder.Build();
app.Use(async (context, next) =>
{
    var host = context.Request.Host;
    if (host.Port != port || (host.Host != "127.0.0.1" && !host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
        var origin = context.Request.Headers.Origin;
        if ((origin.Count > 0 && (origin.Count != 1 || origin[0] != $"http://{host}")) ||
            context.Request.Headers["Sec-Fetch-Site"] == "cross-site")
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/world", () => game.Definition);
app.MapGet("/api/progression", () => new { Progression.Vocations, Progression.Weapons, Progression.StatCap });
app.MapGet("/api/terrain/{slot}", (string slot) => TerrainTextures.Read(texturePath, slot));
app.MapGet("/api/terrain/jina", () => Results.Json(new { available = jina.Available, error = jina.Error }));
app.MapGet("/api/terrain/jina/{section:int}", (int section) => jina.Read(section));
app.MapPost("/api/characters", (CreateCharacter request) => Reply(() => game.Create(request.Name, request.Vocation, request.Appearance, request.Weapon, request.Shield)));
app.MapGet("/api/state", (HttpContext ctx) => Reply(() => game.State(Token(ctx))));
app.MapPost("/api/actions", (HttpContext ctx, GameAction action) => Reply(() => game.Act(Token(ctx), action)));

app.Run();

static string Token(HttpContext ctx)
{
    var header = ctx.Request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : "";
}

static IResult Reply(Func<object> action)
{
    try { return Results.Json(action()); }
    catch (GameError ex) { return Results.Json(new { error = ex.Message }, statusCode: ex.Status); }
}

record CreateCharacter(string? Name, string? Vocation = null, Appearance? Appearance = null, string? Weapon = null, bool Shield = false);
