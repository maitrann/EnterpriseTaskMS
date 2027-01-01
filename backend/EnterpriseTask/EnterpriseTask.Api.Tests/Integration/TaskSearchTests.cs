using System.Net;
using System.Text;
using System.Text.Json;
using EnterpriseTask.Domain.Common;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P3-11: search without marks in every list, and similar titles only among work the reader may open.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskSearchTests(PostgresFixture postgres)
{
    private static async Task<JsonElement> GetAsync(HttpClient client, string path) => JsonDocument.Parse(await client.GetStringAsync(path)).RootElement.Clone();
    private static string[] Titles(JsonElement list, string name = "title") => list.EnumerateArray().Select(item => item.GetProperty(name).GetString()!).Order(StringComparer.Ordinal).ToArray();
    private static async Task<string[]> SearchAsync(HttpClient client, string text) => Titles((await GetAsync(client, "/api/tasks?search=" + Uri.EscapeDataString(text))).GetProperty("items"));
    private static async Task<string[]> SimilarAsync(HttpClient client, string text, string mode) => Titles(await GetAsync(client, $"/api/tasks/similar?mode={mode}&text={Uri.EscapeDataString(text)}"));

    private async Task<TestDatabase> PrepareAsync()
    {
        var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"""
            SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false);
            INSERT INTO tasks(code,title,description,department_id,status_id,priority_id,created_by,reporter_id,is_confidential)
            SELECT v.code,v.title,v.description,d.id,v.status,2,'{TestDatabase.Admin}','{TestDatabase.Admin}',v.secret
            FROM departments d, (VALUES ('S-1','Báo cáo bán hàng quý BỐN','Gửi Giám đốc',3,FALSE),('S-2','Sửa bàn họp','Chân bàn lung lay',3,FALSE),
              ('S-3','Khảo sát lương thưởng nhân sự','Việc mật',3,TRUE),('S-4','Kiểm kê thiết bị văn phòng',NULL,6,FALSE)) v(code,title,description,status,secret) WHERE d.code='IT';
            """);
        return db;
    }

    [PostgresFact]
    public async Task SqlAndCodeFoldEveryVietnameseLetterAlike()
    {
        await using var db = await PrepareAsync();
        var letters = TextFold.Marked + TextFold.Marked.ToUpperInvariant() + "aZ09%_";
        await db.ExecuteAsync($"INSERT INTO tasks(code,title,created_by) VALUES ('FOLD','{letters}','{TestDatabase.Admin}');");
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        Assert.Equal([letters], await SearchAsync(admin, TextFold.Fold(letters)));
        Assert.Equal([letters], await SearchAsync(admin, letters.ToLowerInvariant()));
    }

    [PostgresFact]
    public async Task WordsWithoutMarksMatchAny_WordsWithMarksMatchThemOnly()
    {
        await using var db = await PrepareAsync();
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");

        Assert.Equal(["Báo cáo bán hàng quý BỐN"], await SearchAsync(admin, "bao cao"));
        Assert.Equal(["Báo cáo bán hàng quý BỐN"], await SearchAsync(admin, "bốn HÀNG"));           // any order
        Assert.Equal(["Báo cáo bán hàng quý BỐN"], await SearchAsync(admin, "s-1 giam doc"));       // across code and description
        Assert.Equal(["Báo cáo bán hàng quý BỐN"], await SearchAsync(admin, "báo cáo".Normalize(NormalizationForm.FormD)));
        Assert.Equal(["Báo cáo bán hàng quý BỐN", "Sửa bàn họp"], await SearchAsync(admin, "ban"));
        Assert.Equal(["Sửa bàn họp"], await SearchAsync(admin, "bàn"));
        Assert.Equal(["Sửa bàn họp"], await SearchAsync(admin, "ban họp"));
        Assert.Empty(await SearchAsync(admin, "bao % cao"));                                          // a wildcard is a letter like any other

        // The other lists use the same rule.
        Assert.Equal(["Dự án Nhân sự"], Titles((await GetAsync(admin, "/api/projects?search=du+an+nhan")).GetProperty("items"), "name"));
        Assert.Equal(["Nhân Viên Hai", "Nhân Viên Một"], Titles((await GetAsync(admin, "/api/users?search=nhan+vien")).GetProperty("items"), "fullName"));
        Assert.Contains("Nhân Viên Một", await admin.GetStringAsync($"/api/tasks/{RoleWalkthroughTests.ItTask}/comments/mention-candidates?search=mot&isInternal=false"));
    }

    [PostgresFact]
    public async Task SimilarTitles_NeverNameHiddenWork()
    {
        await using var db = await PrepareAsync();
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");

        Assert.Equal(["Báo cáo bán hàng quý BỐN"], await SimilarAsync(manager, "bao cao ban hang quy bon", "duplicate"));
        Assert.Equal(["Báo cáo bán hàng quý BỐN"], await SimilarAsync(manager, "bao cso ban hang", "typing"));
        // Closed work is no duplicate, but may be what somebody looks for.
        Assert.Empty(await SimilarAsync(manager, "Kiểm kê thiết bị văn phòng", "duplicate"));
        Assert.Equal(["Kiểm kê thiết bị văn phòng"], await SimilarAsync(manager, "kiem ke thiet bi van phogn", "typing"));
        foreach (var mode in new[] { "duplicate", "typing" })
        {
            Assert.Equal(["Khảo sát lương thưởng nhân sự"], await SimilarAsync(admin, "Khảo sát lương thưởng nhân sự", mode));
            Assert.Empty(await SimilarAsync(manager, "Khảo sát lương thưởng nhân sự", mode));
        }
        foreach (var query in new[] { "", "?text=a", "?text=bao&mode=all" })
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/tasks/similar" + query)).StatusCode);
    }
}
