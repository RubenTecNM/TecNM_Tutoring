using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TecNM.Api.Modules.Auth;

public sealed record LoginControlOptions(
    bool IsConfigured,
    string AuthorizeUrl,
    string ExchangeUrl,
    string ValidateSessionUrl,
    string PortalUrl,
    Guid ModuleId,
    string ApiKey,
    bool AllowInvalidServerCertificate)
{
    public const string SectionName = "LoginControl";

    public static LoginControlOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var authorizeUrl = section["AuthorizeUrl"]?.Trim() ?? "";
        var exchangeUrl = section["ExchangeUrl"]?.Trim() ?? "";
        var validateUrl = section["ValidateSessionUrl"]?.Trim() ?? "";
        var portalUrl = section["PortalUrl"]?.Trim() ?? "";
        var apiKey = section["ApiKey"]?.Trim() ?? "";
        var allowInvalid = section.GetValue<bool>("AllowInvalidServerCertificate");
        var hasModuleId = Guid.TryParse(section["ModuleId"], out var moduleId) && moduleId != Guid.Empty;

        var isConfigured =
            !string.IsNullOrWhiteSpace(authorizeUrl)
            && !string.IsNullOrWhiteSpace(exchangeUrl)
            && hasModuleId
            && !string.IsNullOrWhiteSpace(apiKey);

        return new LoginControlOptions(
            isConfigured,
            authorizeUrl,
            exchangeUrl,
            validateUrl,
            portalUrl,
            moduleId,
            apiKey,
            allowInvalid);
    }
}

public sealed record LoginControlUser(
    Guid Id,
    string FirstNames,
    string PaternalLastName,
    string? MaternalLastName,
    string? GoogleEmail,
    string? MicrosoftEmail);

public sealed record LoginControlSession(
    Guid Id,
    DateTimeOffset ExpiresAt);

public sealed record LoginControlExchangeResult(
    bool Success,
    int StatusCode,
    LoginControlUser? User,
    LoginControlSession? Session,
    string? ErrorCode);

public interface ILoginControlClient
{
    Task<LoginControlExchangeResult> ExchangeAsync(string code, CancellationToken cancellationToken);
    Task<bool> ValidateSessionAsync(Guid userId, Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}

public sealed class LoginControlClient(
    HttpClient httpClient,
    LoginControlOptions options,
    ILogger<LoginControlClient> logger) : ILoginControlClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed record ExchangeEnvelope(LoginControlUser? User, LoginControlSession? Session);

    public async Task<LoginControlExchangeResult> ExchangeAsync(string code, CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
            return new(false, StatusCodes.Status503ServiceUnavailable, null, null, "service_unavailable");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.ExchangeUrl)
            {
                Content = JsonContent.Create(new { moduleId = options.ModuleId, code })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await httpClient.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                var errorCode = status switch
                {
                    401 => "invalid_module_credentials",
                    403 => "module_forbidden",
                    409 => "conflict",
                    _ => "invalid_code"
                };
                return new(false, status, null, null, errorCode);
            }

            var envelope = await response.Content.ReadFromJsonAsync<ExchangeEnvelope>(JsonOptions, cancellationToken);
            if (envelope?.User is null
                || envelope.User.Id == Guid.Empty
                || envelope.Session is null
                || envelope.Session.Id == Guid.Empty
                || envelope.Session.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                return new(false, StatusCodes.Status502BadGateway, null, null, "exchange_failed");
            }

            return new(true, status, envelope.User, envelope.Session, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Tiempo de espera agotado al canjear código con TecNM_LoginControl.");
            return new(false, StatusCodes.Status504GatewayTimeout, null, null, "exchange_timeout");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Error de red al conectar con TecNM_LoginControl.");
            return new(false, StatusCodes.Status502BadGateway, null, null, "exchange_failed");
        }
    }

    public async Task<bool> ValidateSessionAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured
            || string.IsNullOrWhiteSpace(options.ValidateSessionUrl)
            || userId == Guid.Empty
            || sessionId == Guid.Empty
            || expiresAt <= DateTimeOffset.UtcNow)
        {
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.ValidateSessionUrl)
            {
                Content = JsonContent.Create(new
                {
                    moduleId = options.ModuleId,
                    userId,
                    sessionId,
                    expiresAt
                })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

            using var response = await httpClient.SendAsync(request, cancellationToken);
            return response.StatusCode == HttpStatusCode.NoContent;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            logger.LogWarning(ex, "Error validando sesión central en TecNM_LoginControl.");
            return false;
        }
    }
}
