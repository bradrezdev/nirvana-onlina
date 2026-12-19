using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Caching.Memory;

namespace NirvanaOnline.Local;

internal sealed class HostedAuth(HttpClient client, string publishable, string origin) : IDisposable
{
    private const string Cookie = "__Secure-nirvana";
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = LocalWorld.HostedLimit * 4 });
    private sealed record User(Guid Id);
    private sealed record Session([property:JsonPropertyName("access_token")] string? Access,
        [property:JsonPropertyName("expires_in")] int Expires, User? User);

    private HttpRequestMessage Request(string path, HttpMethod method, string? token = null)
    {
        var request = new HttpRequestMessage(method, "auth/v1/" + path);
        request.Headers.Add("apikey", publishable);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static CookieOptions Options(int lifetime) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/api",
        MaxAge = TimeSpan.FromSeconds(lifetime)
    };

    public async Task<object> SignIn(HttpContext ctx, Credentials input, bool signUp)
    {
        var email = input.Email?.Trim();
        var password = input.Password;
        if (email is null || email.Length > 254 || !new EmailAddressAttribute().IsValid(email) ||
            password is null || password.Length < (signUp ? 10 : 1) || password.Length > 72)
            throw new GameError(signUp ? "Usa un correo válido y una contraseña de 10 a 72 caracteres." : "Revisa tu correo y contraseña.");
        var path = signUp ? "signup?redirect_to=" + Uri.EscapeDataString(origin)
            : "token?grant_type=password";
        using var request = Request(path, HttpMethod.Post);
        request.Content = JsonContent.Create(new { email, password });
        using var response = await client.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new GameError("Espera antes de volver a intentarlo.", 429);
        if (!response.IsSuccessStatusCode)
            throw new GameError(signUp ? "No se pudo crear la cuenta. Revisa tus datos e inténtalo de nuevo."
                : "No se pudo iniciar sesión. Revisa tus datos y confirma tu correo.", 401);
        var session = await response.Content.ReadFromJsonAsync<Session>();
        if (session?.Access is not { Length: > 0 } access)
            return new { authenticated = false, message = "Revisa tu correo para confirmar la cuenta y después inicia sesión." };
        ctx.Response.Cookies.Append(Cookie, access, Options(Math.Clamp(session.Expires - 5, 30, 3600)));
        return new { authenticated = true };
    }

    public async Task<Guid> Owner(HttpContext ctx)
    {
        var token = ctx.Request.Cookies[Cookie];
        if (token is null || token.Length is < 20 or > 3900 || token.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '_' and not '-'))
            throw new GameError("Inicia sesión para continuar.", 401);
        if (cache.TryGetValue(token, out Guid cached)) return cached;
        using var request = Request("user", HttpMethod.Get, token);
        using var response = await client.SendAsync(request);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            ctx.Response.Cookies.Delete(Cookie, Options(0));
            throw new GameError("Tu sesión terminó. Vuelve a iniciar sesión.", 401);
        }
        if (!response.IsSuccessStatusCode) throw new GameError("No se pudo validar tu sesión.", 503);
        var user = await response.Content.ReadFromJsonAsync<User>();
        if (user is null || user.Id == Guid.Empty) throw new GameError("Inicia sesión para continuar.", 401);
        cache.Set(token, user.Id, new MemoryCacheEntryOptions
            { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(20), Size = 1 });
        return user.Id;
    }

    public async Task<object> SignOut(HttpContext ctx)
    {
        var token = ctx.Request.Cookies[Cookie];
        ctx.Response.Cookies.Delete(Cookie, Options(0));
        if (!string.IsNullOrEmpty(token))
        {
            cache.Remove(token);
            using var request = Request("logout?scope=local", HttpMethod.Post, token);
            using var response = await client.SendAsync(request);
        }
        return new { authenticated = false };
    }

    public void Dispose() => cache.Dispose();
}

internal sealed record Credentials(string? Email, string? Password);
