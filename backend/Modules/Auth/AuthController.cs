using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace TecNM.Api.Modules.Auth;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    AuthService authService,
    ILoginControlClient loginControlClient,
    LoginControlOptions loginControlOptions) : ControllerBase
{
    private const string CorrelationCookieName = "module_state";
    private const string SsoCookiePath = "/auth/remote-login";

    [AllowAnonymous]
    [HttpGet("/auth/remote-login")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RemoteLogin(
        [FromQuery] string? ticket,
        [FromQuery] string? code,
        [FromQuery] string? state,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";

        if (!loginControlOptions.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "El inicio de sesión institucional (TecNM_LoginControl) no está configurado."
            });
        }

        // Llegada 1: ticket preliminar -> crear cookie de correlación y redirigir a LoginControl
        if (!string.IsNullOrEmpty(ticket) && string.IsNullOrEmpty(code) && string.IsNullOrEmpty(state))
        {
            if (!IsHex64(ticket))
                return Redirect("/login?error=invalid_request");

            var generatedState = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            Response.Cookies.Append(
                CorrelationCookieName,
                generatedState,
                CreateCorrelationCookieOptions());

            var authorizeUrl = QueryHelpers.AddQueryString(
                loginControlOptions.AuthorizeUrl,
                new Dictionary<string, string?>
                {
                    ["ticket"] = ticket,
                    ["state"] = generatedState
                });

            return Redirect(authorizeUrl);
        }

        // Llegada 2: code + state -> verificar state en tiempo constante y canjear backend-a-backend
        if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(state) && string.IsNullOrEmpty(ticket))
        {
            var expectedState = Request.Cookies[CorrelationCookieName];
            Response.Cookies.Delete(CorrelationCookieName, CreateDeleteCorrelationCookieOptions());

            if (string.IsNullOrEmpty(expectedState)
                || !IsHex64(code)
                || !IsValidState(state)
                || expectedState.Length != state.Length
                || !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(expectedState),
                    Encoding.UTF8.GetBytes(state)))
            {
                return Redirect("/login?error=invalid_state");
            }

            var exchange = await loginControlClient.ExchangeAsync(code, cancellationToken);
            if (!exchange.Success || exchange.User is null || exchange.Session is null)
                return Redirect($"/login?error={Uri.EscapeDataString(exchange.ErrorCode ?? "exchange_failed")}");

            var signIn = await authService.SignInFromLoginControlAsync(exchange.User, exchange.Session, cancellationToken);
            if (signIn.Session is null)
                return Redirect($"/login?error={Uri.EscapeDataString(signIn.ErrorCode ?? "unauthorized")}");

            Response.Cookies.Append(
                "auth_token",
                signIn.Session.Token,
                CreateCookieOptions(signIn.Session.ExpiresAt, httpOnly: true));
            Response.Cookies.Append(
                "session_exp",
                signIn.Session.ExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                CreateCookieOptions(signIn.Session.ExpiresAt, httpOnly: false));

            var destination = string.Equals(signIn.Session.User.Role, AuthService.DefaultRole, StringComparison.Ordinal)
                ? "/pending-role"
                : "/";
            return Redirect(destination);
        }

        Response.Cookies.Delete(CorrelationCookieName, CreateDeleteCorrelationCookieOptions());
        return Redirect("/login?error=invalid_request");
    }

    [Authorize]
    [HttpGet("me")]
    public ActionResult<UserResponse> Me()
    {
        var user = authService.GetCurrentUser(User);
        return user is null ? Unauthorized() : Ok(user);
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        Response.Cookies.Delete("auth_token", CreateDeleteCookieOptions(httpOnly: true));
        Response.Cookies.Delete("session_exp", CreateDeleteCookieOptions(httpOnly: false));
        return NoContent();
    }

    private bool IsSecureRequest() =>
        Request.IsHttps || string.Equals(Request.Headers["X-Forwarded-Proto"], "https", StringComparison.OrdinalIgnoreCase);

    private CookieOptions CreateCorrelationCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = IsSecureRequest(),
        SameSite = SameSiteMode.Lax,
        Path = SsoCookiePath,
        MaxAge = TimeSpan.FromSeconds(120),
        IsEssential = true
    };

    private CookieOptions CreateDeleteCorrelationCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = IsSecureRequest(),
        SameSite = SameSiteMode.Lax,
        Path = SsoCookiePath,
        IsEssential = true
    };

    private CookieOptions CreateCookieOptions(DateTimeOffset expiresAt, bool httpOnly) => new()
    {
        HttpOnly = httpOnly,
        Secure = IsSecureRequest(),
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expiresAt,
        IsEssential = true
    };

    private CookieOptions CreateDeleteCookieOptions(bool httpOnly) => new()
    {
        HttpOnly = httpOnly,
        Secure = IsSecureRequest(),
        SameSite = SameSiteMode.Lax,
        Path = "/",
        IsEssential = true
    };

    private static bool IsHex64(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);

    private static bool IsValidState(string value) =>
        value.Length is >= 32 and <= 128 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
