using NirvanaOnline.Local;
using System.Net;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var portText = config["NIRVANA_PORT"] ?? config["PORT"] ?? "5080";
if (!int.TryParse(portText, out var port) || port is < 1024 or > 65535)
    throw new InvalidOperationException("NIRVANA_PORT must be between 1024 and 65535.");

var cloud = config["NIRVANA_HOSTED"] == "true";
var origin = cloud ? HttpsOrigin(config["NIRVANA_PUBLIC_ORIGIN"], "NIRVANA_PUBLIC_ORIGIN") : null;
var backend = cloud ? HttpsOrigin(config["NIRVANA_BACKEND_ORIGIN"], "NIRVANA_BACKEND_ORIGIN") : null;
builder.WebHost.ConfigureKestrel(server =>
{
    server.Listen(cloud ? IPAddress.Any : IPAddress.Loopback, port);
    server.Limits.MaxRequestBodySize = 4096;
});

var root = builder.Environment.ContentRootPath;
var worldPath = config["NIRVANA_WORLD"] ?? Path.Combine(root, "world.json");
var savePath = config["NIRVANA_SAVE"] ?? Path.Combine(root, "saves", "characters.json");
ICharacterStore store = new FileCharacterStore(savePath);
var techniques = TechniqueBook.FromFile(Path.Combine(root,"weapon-techniques.json"));
HostedAuth? auth = null;
using var supabase = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
{
    Timeout = TimeSpan.FromSeconds(4)
};
if (cloud)
{
    var project = HttpsOrigin(config["NIRVANA_SUPABASE_URL"], "NIRVANA_SUPABASE_URL");
    if (!Regex.IsMatch(project.Host, @"\A[a-z0-9]{20}\.supabase\.co\z"))
        throw new InvalidOperationException("Expected a Supabase project URL.");
    var key = config["NIRVANA_SUPABASE_PUBLISHABLE_KEY"];
    var secret = config["NIRVANA_SUPABASE_SECRET_KEY"];
    if (key?.StartsWith("sb_publishable_", StringComparison.Ordinal) != true ||
        secret?.StartsWith("sb_secret_", StringComparison.Ordinal) != true)
        throw new InvalidOperationException("Configure both modern Supabase API keys on the server.");
    supabase.BaseAddress = project;
    auth = new HostedAuth(supabase, key, origin!.GetLeftPart(UriPartial.Authority));
    var hostedStore = new SupabaseCharacterStore(supabase, secret);
    techniques = await hostedStore.LoadTechniques();
    store = hostedStore;
}
var game = new LocalWorld(worldPath, store, await store.Load(), techniques);
var texturePath = config["NIRVANA_TEXTURES"] ?? Path.Combine(root, "textures-local");
var jinaPath = config["NIRVANA_JINA_TERRAIN"] ?? Path.Combine(texturePath, "TerrainTex.hpk");
var jina = JinaTerrain.Open(jinaPath);
var app = builder.Build();
if (auth is not null) app.Lifetime.ApplicationStopped.Register(auth.Dispose);

app.Use(async (context, next) =>
{
    var host = context.Request.Host;
    if (context.Request.Path == "/healthz" && HttpMethods.IsGet(context.Request.Method))
    {
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync("ok");
        return;
    }
    var expectedOrigin = cloud ? origin!.GetLeftPart(UriPartial.Authority) : $"http://{host}";
    var validHost = cloud
        ? host.Value.Equals(origin!.Authority, StringComparison.OrdinalIgnoreCase) ||
          host.Value.Equals(backend!.Authority, StringComparison.OrdinalIgnoreCase)
        : host.Port == port && (host.Host == "127.0.0.1" || host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));
    if (!validHost || (cloud && !context.Request.Path.StartsWithSegments("/api") &&
        !host.Value.Equals(origin!.Authority, StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
        var requestOrigin = context.Request.Headers.Origin;
        if ((requestOrigin.Count > 0 && (requestOrigin.Count != 1 || requestOrigin[0] != expectedOrigin)) ||
            (cloud && !HttpMethods.IsGet(context.Request.Method) && requestOrigin.Count != 1) ||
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
app.MapGet("/api/progression", () => new { Progression.Vocations, Progression.Weapons, Progression.StatCap, Techniques = techniques.All, TechniqueBook.Traditions });
app.MapGet("/api/mode", () => new { hosted = cloud });
app.MapGet("/api/terrain/{slot}", (string slot) => TerrainTextures.Read(texturePath, slot));
app.MapGet("/api/terrain/jina", () => Results.Json(new { available = jina.Available, error = jina.Error }));
app.MapGet("/api/terrain/jina/{section:int}", (int section) => jina.Read(section));
app.MapPost("/api/characters", (HttpContext ctx, CreateCharacter request) => Reply(async () =>
    await game.Create(request.Name, request.Vocation, request.Appearance, request.Weapon, request.Shield, await Owner(ctx), request.Tradition, request.Technique)));
app.MapGet("/api/state", (Func<HttpContext, Task<IResult>>)(ctx => Reply(async () => await game.State(Token(ctx), await Owner(ctx)))));
app.MapPost("/api/actions", (HttpContext ctx, GameAction action) => Reply(async () => await game.Act(Token(ctx), action, await Owner(ctx))));
if (auth is not null)
{
    app.MapPost("/api/account/login", (HttpContext ctx, Credentials credentials) => Reply(() => auth.SignIn(ctx, credentials, false)));
    app.MapPost("/api/account/signup", (HttpContext ctx, Credentials credentials) => Reply(() => auth.SignIn(ctx, credentials, true)));
    app.MapPost("/api/account/logout", (Func<HttpContext, Task<IResult>>)(ctx => Reply(() => auth.SignOut(ctx))));
    app.MapGet("/api/account/characters", (Func<HttpContext, Task<IResult>>)(ctx => Reply(async () => await game.Profiles(await auth.Owner(ctx)))));
}

await app.RunAsync();

async Task<Guid?> Owner(HttpContext ctx) => auth is null ? null : await auth.Owner(ctx);

static Uri HttpsOrigin(string? value, string name)
{
    if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme != "https" ||
        !url.IsDefaultPort || url.UserInfo.Length > 0 || url.AbsolutePath != "/" ||
        url.Query.Length > 0 || url.Fragment.Length > 0)
        throw new InvalidOperationException($"{name} must be a bare HTTPS origin.");
    return url;
}

static string Token(HttpContext ctx)
{
    var header = ctx.Request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : "";
}

static async Task<IResult> Reply(Func<Task<object>> action)
{
    try { return Results.Json(await action()); }
    catch (GameError ex) { return Results.Json(new { error = ex.Message }, statusCode: ex.Status); }
    catch (HttpRequestException) { return Results.Json(new { error = "Servicio temporalmente no disponible." }, statusCode: 503); }
    catch (TaskCanceledException) { return Results.Json(new { error = "Servicio temporalmente no disponible." }, statusCode: 503); }
}

record CreateCharacter(string? Name, string? Vocation = null, Appearance? Appearance = null, string? Weapon = null, bool Shield = false, string? Tradition = null, string? Technique = null);
