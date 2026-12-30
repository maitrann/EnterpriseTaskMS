using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseTask.Application.Users;
using Microsoft.Extensions.Configuration;

namespace EnterpriseTask.Infrastructure.Auth;

public sealed class SupabaseIdentityProvider(HttpClient http, IConfiguration configuration) : IIdentityProvider
{
    // The administrator key stays on the server and goes only to the configured Supabase address.
    private HttpRequestMessage? Request(HttpMethod method, string path, string keyName, object? body = null)
    {
        string? url = configuration["Supabase:Url"], key = configuration[keyName];
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key)) return null;
        var request = new HttpRequestMessage(method, $"{url.TrimEnd('/')}/auth/v1/{path}");
        request.Headers.TryAddWithoutValidation("apikey", key);
        // Supabase's newer sb_secret keys are API keys, not bearer JWTs.
        if (!key.StartsWith("sb_secret_", StringComparison.Ordinal)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    public async Task<Guid?> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, "token?grant_type=password", "Supabase:AnonKey", new { email, password });
        if (request is null) return null;
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.TryGetProperty("user", out var user) && user.TryGetProperty("id", out var id) && Guid.TryParse(id.GetString(), out var userId) ? userId : null;
    }

    public async Task<(IdentityOutcome Outcome, Guid Id)> CreateAsync(string email, string password, string fullName, CancellationToken cancellationToken)
    {
        // The administrator vouches for the address: the application sends no confirmation mail.
        var (outcome, body) = await SendAsync(HttpMethod.Post, "admin/users", new { email, password, email_confirm = true, user_metadata = new { full_name = fullName } }, cancellationToken);
        if (outcome != IdentityOutcome.Done) return (outcome, Guid.Empty);
        using var document = JsonDocument.Parse(body);
        return (outcome, document.RootElement.GetProperty("id").GetGuid());
    }

    public async Task<IdentityOutcome> SetPasswordAsync(Guid userId, string password, CancellationToken cancellationToken)
        => (await SendAsync(HttpMethod.Put, $"admin/users/{userId}", new { password }, cancellationToken)).Outcome;

    public Task DeleteAsync(Guid userId, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Delete, $"admin/users/{userId}", null, cancellationToken);

    private async Task<(IdentityOutcome Outcome, string Body)> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = Request(method, path, "Supabase:ServiceRoleKey", body);
        if (request is null) return (IdentityOutcome.Unavailable, "");
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.IsSuccessStatusCode) return (IdentityOutcome.Done, text);
            if ((int)response.StatusCode is not (400 or 422)) return (IdentityOutcome.Unavailable, "");
            return (text.Contains("email_exists") || text.Contains("already been registered") ? IdentityOutcome.EmailTaken : IdentityOutcome.PasswordRefused, "");
        }
        catch (Exception exception) when (exception is HttpRequestException || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return (IdentityOutcome.Unavailable, "");
        }
    }
}
