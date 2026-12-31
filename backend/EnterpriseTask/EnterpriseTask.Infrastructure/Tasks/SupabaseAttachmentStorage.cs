using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Text.Json;
using EnterpriseTask.Application.Tasks;
using Microsoft.Extensions.Configuration;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed class SupabaseAttachmentStorage(HttpClient http, IConfiguration config) : IAttachmentStorage
{
    public string Bucket => config["Supabase:StorageBucket"] ?? "task-attachments";
    private static readonly Regex KeyPattern = new(@"^(tasks|requests)/[0-9a-f]{32}/[0-9a-f]{32}/[0-9a-f]{32}$", RegexOptions.CultureInvariant);
    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var url = config["Supabase:Url"];
        var key = config["Supabase:ServiceRoleKey"];
        var bucket = Bucket;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var origin) || origin.Scheme != "https"
            || string.IsNullOrWhiteSpace(key) || !Regex.IsMatch(bucket, @"^[a-z0-9][a-z0-9-]{0,62}$"))
            throw new AttachmentStorageException();
        var request = new HttpRequestMessage(method, new Uri(origin, $"/storage/v1/{path.Replace("{bucket}", bucket)}"));
        request.Headers.Add("apikey", key);
        // Supabase's newer sb_secret keys are API keys, not bearer JWTs.
        if (!key.StartsWith("sb_secret_", StringComparison.Ordinal)) request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
        return request;
    }
    private static void ValidateKey(string key)
    {
        if (!KeyPattern.IsMatch(key)) throw new AttachmentStorageException();
    }
    public async Task PutAsync(string key, byte[] bytes, string contentType, CancellationToken token)
    {
        ValidateKey(key);
        await RequirePrivateBucket(token);
        using var request = Request(HttpMethod.Post, "object/{bucket}/" + key);
        request.Headers.Add("x-upsert", "false");
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = new(contentType);
        await SendAsync(request, token);
    }
    public async Task DeleteAsync(string key, CancellationToken token)
    {
        ValidateKey(key);
        using var request = Request(HttpMethod.Delete, "object/{bucket}");
        request.Content = JsonContent.Create(new { prefixes = new[] { key } });
        await SendAsync(request, token, allowMissing: true);
    }
    public async Task<byte[]> ReadAsync(string key, long maxBytes, CancellationToken token)
    {
        // ResponseHeadersRead ends HttpClient.Timeout coverage at the headers; bound the body too.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(http.Timeout == Timeout.InfiniteTimeSpan ? TimeSpan.FromSeconds(60) : http.Timeout);
        token = deadline.Token;
        ValidateKey(key);
        await RequirePrivateBucket(token);
        using var request = Request(HttpMethod.Get, "object/authenticated/{bucket}/" + key);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > maxBytes) throw new AttachmentStorageException();
            await using var input = await response.Content.ReadAsStreamAsync(token);
            using var output = new MemoryStream();
            var buffer = new byte[81920]; int n;
            while ((n = await input.ReadAsync(buffer, token)) > 0)
            {
                if (output.Length + n > maxBytes) throw new AttachmentStorageException();
                await output.WriteAsync(buffer.AsMemory(0, n), token);
            }
            return output.ToArray();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { throw new AttachmentStorageException(); }
    }
    private async Task RequirePrivateBucket(CancellationToken token)
    {
        using var request = Request(HttpMethod.Get, "bucket/{bucket}");
        try
        {
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode) throw new AttachmentStorageException();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (!json.RootElement.TryGetProperty("public", out var flag) || flag.ValueKind != JsonValueKind.False)
                throw new AttachmentStorageException();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or JsonException) { throw new AttachmentStorageException(); }
    }
    private async Task SendAsync(HttpRequestMessage request, CancellationToken token, bool allowMissing = false)
    {
        try
        {
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode && !(allowMissing && response.StatusCode == HttpStatusCode.NotFound))
                throw new AttachmentStorageException();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { throw new AttachmentStorageException(); }
    }
}
