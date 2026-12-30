using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Application.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace EnterpriseTask.Api.Tests.Integration;

public sealed class ApiFactory(TestDatabase database, IAttachmentStorage? attachmentStorage = null, bool realtime = false, bool reminders = false, IIdentityProvider? identity = null) : WebApplicationFactory<Program>
{
    private const string Secret = "integration-only-signing-key-at-least-32-bytes-long";
    private const string Issuer = "EtmsIntegration";
    private const string Audience = "EtmsIntegrationClients";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        if (attachmentStorage is not null) builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAttachmentStorage>();
            services.AddSingleton(attachmentStorage);
        });
        if (identity is not null) builder.ConfigureServices(services =>
        {
            services.RemoveAll<IIdentityProvider>();
            services.AddSingleton(identity);
        });
        // Host settings are available when minimal Program reads configuration. Repeat
        // in app configuration so the real DI services see the same isolated values.
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
            ["Jwt:Secret"] = Secret, ["Jwt:Issuer"] = Issuer, ["Jwt:Audience"] = Audience,
            ["Supabase:Url"] = "", ["Supabase:AnonKey"] = "",
            ["Auth:AllowProfilePasswordBypass"] = "false",
            // P2-04: the LISTEN connection is opened only by tests that exercise realtime delivery.
            ["Notifications:Realtime:Enabled"] = realtime ? "true" : "false",
            // P3-01: only the worker test runs the background scan, at any hour.
            ["Notifications:Reminders:Enabled"] = reminders ? "true" : "false",
            ["Notifications:Reminders:StartHour"] = "0",
            // P3-06: tests call the round themselves, for the day they need.
            ["Tasks:Recurring:Enabled"] = "false"
        };
        foreach (var pair in settings) builder.UseSetting(pair.Key, pair.Value);
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
    }

    public HttpClient CreateApiClient(Guid? user = null, string role = "employee", long departmentId = 1)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        if (user is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(user.Value, role, departmentId));
        return client;
    }

    internal static string Token(Guid id, string role, long departmentId = 1)
    {
        var token = new JwtSecurityToken(Issuer, Audience,
            [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Name, id.ToString()),
             new Claim(ClaimTypes.Role, role), new Claim("department_id", departmentId.ToString())],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
