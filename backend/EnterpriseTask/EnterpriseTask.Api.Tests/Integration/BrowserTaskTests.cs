using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Playwright;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

public sealed class BrowserFactAttribute : FactAttribute
{
    public BrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("ETMS_TEST_BROWSER") != "1") Skip="Run scripts/Test-Integration.ps1 -Browser.";
    }
}

[Collection(PostgresCollection.Name)]
[Trait("Category","Browser")]
public sealed class BrowserTaskTests(PostgresFixture postgres)
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int,System.Collections.Concurrent.ConcurrentQueue<string>> Logs=new();
    [BrowserFact]
    public async Task BrowserCreatesEditsReloadsDuplicatesDragsAndArchivesAgainstRealApiAndDatabase()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync(TestDatabase.ReadMigration("0008_secure_task_attachments.sql"));
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root is not null && !Directory.Exists(Path.Combine(root.FullName,"enterprise-task-ms"))) root=root.Parent;
        Assert.NotNull(root);
        var apiOrigin=$"http://127.0.0.1:{FreePort()}";
        var frontOrigin=$"http://127.0.0.1:{FreePort()}";
        using var api=Start("dotnet",root!.FullName,
            [typeof(EnterpriseTask.Api.Controllers.TasksController).Assembly.Location,"--urls",apiOrigin],
            new(){["ASPNETCORE_ENVIRONMENT"]="Testing",["ConnectionStrings__DefaultConnection"]=db.ConnectionString,
                ["Jwt__Secret"]="integration-only-signing-key-at-least-32-bytes-long",["Jwt__Issuer"]="EtmsIntegration",["Jwt__Audience"]="EtmsIntegrationClients",
                ["Supabase__Url"]="",["Supabase__AnonKey"]="",["Auth__AllowProfilePasswordBypass"]="false",["Notifications__Reminders__Enabled"]="false"});
        using var front=Start("node",Path.Combine(root.FullName,"enterprise-task-ms"),
            ["node_modules/@angular/cli/bin/ng.js","serve","--host","127.0.0.1","--port",new Uri(frontOrigin).Port.ToString()],[]);
        IPage? page=null;
        try
        {
            await ReadyAsync(apiOrigin+"/api/auth/me",api);await ReadyAsync(frontOrigin,front);
            using var playwright=await Playwright.CreateAsync();
            await using var browser=await playwright.Chromium.LaunchAsync(new(){Channel="msedge",Headless=true});
            page=await browser.NewPageAsync(new(){ViewportSize=new(){Width=1440,Height=1080}});
            page.SetDefaultTimeout(30000);
            Assertions.SetDefaultExpectTimeout(15000); // a cold dev server or a slow CI runner can need more than 5 s
            var errors=new List<string>();page.PageError+=(_,error)=>errors.Add(error);
            var user=JsonSerializer.Serialize(new{id=TestDatabase.Admin,username="integration-admin",email="admin@test.invalid",role="admin",departmentId=1,createdAt="2026-10-21T00:00:00Z"});
            await page.AddInitScriptAsync($"localStorage.setItem('etms-auth-token',{JsonSerializer.Serialize(ApiFactory.Token(TestDatabase.Admin,"admin"))});localStorage.setItem('etms-auth-user',{JsonSerializer.Serialize(user)});");
            // Transparent test proxy: forwards every business request to real Kestrel.
            // Only local transport/CORS is adapted; no API/DB responses are mocked.
            async Task ProxyAsync(IRoute route)
            {
                var headers=new Dictionary<string,string>{{"access-control-allow-origin",frontOrigin},{"access-control-allow-headers","authorization,content-type"},{"access-control-allow-methods","GET,POST,PUT,DELETE,OPTIONS"}};
                if(route.Request.Method=="OPTIONS") {await route.FulfillAsync(new(){Status=204,Headers=headers});return;}
                var response=await route.FetchAsync(new(){Url=route.Request.Url.Replace("https://localhost:7154",apiOrigin)});
                var combined=response.Headers.ToDictionary(p=>p.Key,p=>p.Value);foreach(var pair in headers)combined[pair.Key]=pair.Value;
                await route.FulfillAsync(new(){Response=response,Headers=combined});
            }
            await page.RouteAsync("https://localhost:7154/api/**",ProxyAsync);
            var loaded = page.WaitForResponseAsync(r => r.Url.EndsWith("/tasks/form-options") && r.Status == 200);
            await page.GotoAsync(frontOrigin+"/tasks");
            await loaded;
            await page.GetByRole(AriaRole.Button,new(){Name="Tạo công việc",Exact=true}).ClickAsync();
            var modal=page.Locator("app-task-create-modal");
            await modal.Locator("#task-title").FillAsync("E2E công việc có dấu");
            await modal.Locator(".field-stack").Filter(new(){HasText="Loại công việc"}).First.GetByRole(AriaRole.Combobox).ClickAsync();
            await page.Locator("[role='option']").Last.ClickAsync();
            await modal.Locator("input[type='date']").Nth(1).FillAsync("2026-12-31");
            var assigneeField=modal.Locator(".field-stack").Filter(new(){HasText="Người xử lý chính"}).First;
            await assigneeField.GetByRole(AriaRole.Combobox).ClickAsync();
            await page.Locator("[role='option']").Filter(new(){HasText="Người dùng kiểm thử"}).First.ClickAsync();
            var creating=page.WaitForResponseAsync(r=>r.Request.Method=="POST" && r.Url.EndsWith("/api/tasks"));
            await modal.GetByRole(AriaRole.Button,new(){Name="Tạo công việc",Exact=true}).ClickAsync();
            var createdResponse=await creating;
            Assert.True(createdResponse.Status==201,$"Create task returned {createdResponse.Status}: {await createdResponse.TextAsync()}");
            await Assertions.Expect(modal).ToHaveCountAsync(0);
            await Assertions.Expect(page.Locator(".drawer h2")).ToHaveTextAsync("E2E công việc có dấu");
            await page.Locator(".drawer .close-btn").ClickAsync();
            var card=page.Locator("app-task-card").Filter(new(){HasText="E2E công việc có dấu"});
            await card.GetByRole(AriaRole.Button,new(){Name="Cập nhật",Exact=true}).ClickAsync();
            var edit=page.Locator("app-task-edit-modal");
            await edit.Locator("#task-title").FillAsync("E2E đã sửa và lưu");
            await edit.GetByRole(AriaRole.Button,new(){Name="Lưu thay đổi",Exact=true}).ClickAsync();
            await Assertions.Expect(edit).ToHaveCountAsync(0);
            await page.ReloadAsync();
            card=page.Locator("app-task-card").Filter(new(){HasText="E2E đã sửa và lưu"});
            await Assertions.Expect(card).ToHaveCountAsync(1);
            await card.Locator("article").ClickAsync();
            // P2-01: real Kestrel/DB comment, HTML stays literal through reload and replies.
            var comments=page.Locator("app-task-comments");
            await Assertions.Expect(comments.GetByRole(AriaRole.Button,new(){Name="Gửi phản hồi",Exact=true})).ToBeVisibleAsync();
            const string hostile="<script>window.p201Executed=true</script><img src=x onerror=alert(1)> Nội dung có dấu";
            await comments.GetByLabel("Ghi chú nội bộ",new(){Exact=true}).CheckAsync();
            await comments.Locator("textarea").FillAsync(hostile);
            await comments.GetByRole(AriaRole.Button,new(){Name="Nhắc tên",Exact=true}).ClickAsync();
            await comments.Locator(".candidate").First.ClickAsync();
            await Assertions.Expect(comments.Locator(".selected button")).ToHaveCountAsync(1);
            var mentioned=(await comments.Locator("textarea").InputValueAsync()).TrimEnd();
            Assert.StartsWith(hostile+" @",mentioned);
            await comments.GetByRole(AriaRole.Button,new(){Name="Gửi phản hồi",Exact=true}).ClickAsync();
            await Assertions.Expect(comments.Locator(".comment-content").First).ToHaveTextAsync(mentioned);
            await Assertions.Expect(comments.Locator(".comment script, .comment img")).ToHaveCountAsync(0);
            Assert.False(await page.EvaluateAsync<bool>("Boolean(window.p201Executed)"));
            await Assertions.Expect(comments.Locator(".comment .badge").First).ToHaveTextAsync("Nội bộ");
            await page.ReloadAsync();
            await page.Locator("app-task-card").Filter(new(){HasText="E2E đã sửa và lưu"}).Locator("article").ClickAsync();
            await Assertions.Expect(comments.Locator(".comment-content").First).ToHaveTextAsync(mentioned);
            await comments.GetByRole(AriaRole.Button,new(){Name="Trả lời",Exact=true}).First.ClickAsync();
            await Assertions.Expect(comments.GetByLabel("Ghi chú nội bộ",new(){Exact=true})).ToBeCheckedAsync();
            await Assertions.Expect(comments.GetByLabel("Ghi chú nội bộ",new(){Exact=true})).ToBeDisabledAsync();
            await comments.Locator("textarea").FillAsync("Trả lời nội bộ có dấu");
            await comments.GetByRole(AriaRole.Button,new(){Name="Gửi phản hồi",Exact=true}).ClickAsync();
            await Assertions.Expect(comments.Locator(".comment-content").First).ToHaveTextAsync("Trả lời nội bộ có dấu");
            await Assertions.Expect(comments.Locator(".comment small").First).ToContainTextAsync("Trả lời bình luận");
            await page.ScreenshotAsync(new(){Path=Path.Combine(root.FullName,".test-artifacts/p201-comments-browser.png"),FullPage=true});
            var checklist=page.Locator(".detail-section").Filter(new(){Has=page.GetByRole(AriaRole.Heading,new(){Name="Nhiệm vụ con",Exact=true})});
            await checklist.Locator(".add-title").FillAsync("Nhiệm vụ con kiểm chứng E2E");
            await checklist.GetByRole(AriaRole.Button,new(){Name="Thêm",Exact=true}).ClickAsync();
            await Assertions.Expect(checklist.Locator(".subtask-item")).ToHaveCountAsync(1);
            var childProgress=checklist.Locator(".subtask-item input[type='number']");
            await childProgress.FillAsync("100");await childProgress.PressAsync("Tab");
            await Assertions.Expect(checklist).ToContainTextAsync("Tiến độ công việc: 100%");
            await Assertions.Expect(checklist.Locator(".subtask-hint")).ToContainTextAsync("Gửi chờ phê duyệt");
            var mode=checklist.GetByLabel("Tự đồng bộ tiến độ công việc",new(){Exact=true});
            await mode.UncheckAsync();
            await Assertions.Expect(checklist).ToContainTextAsync("Cập nhật thủ công");
            await childProgress.FillAsync("50");await childProgress.PressAsync("Tab");
            await Assertions.Expect(checklist.Locator(".subtask-hint")).ToHaveCountAsync(0);
            await Assertions.Expect(checklist).ToContainTextAsync("Tiến độ công việc: 100%");
            await mode.CheckAsync();await Assertions.Expect(checklist).ToContainTextAsync("Tiến độ công việc: 50%");
            await page.Locator(".drawer .close-btn").ClickAsync();await page.ReloadAsync();
            await page.Locator("app-task-card").Filter(new(){HasText="E2E đã sửa và lưu"}).Locator("article").ClickAsync();
            await Assertions.Expect(checklist).ToContainTextAsync("Tiến độ công việc: 50%");
            await checklist.GetByRole(AriaRole.Button,new(){Name="Xóa",Exact=true}).ClickAsync();await page.GetByTestId("confirm-dialog").GetByRole(AriaRole.Button,new(){Name="Xóa",Exact=true}).ClickAsync();
            await Assertions.Expect(checklist).ToContainTextAsync("Tiến độ công việc: 0%");
            await page.GetByRole(AriaRole.Button,new(){Name="Sao chép công việc",Exact=true}).ClickAsync();
            await Assertions.Expect(page.Locator(".drawer h2")).ToHaveTextAsync("E2E đã sửa và lưu (bản sao)");
            await page.Locator(".drawer .close-btn").ClickAsync();
            // Exercise the actual CDK pointer path to an allowed terminal state.
            await page.GetByRole(AriaRole.Button,new(){Name="Tất cả",Exact=false}).Last.ClickAsync();
            var copy=page.Locator(".task-item").Filter(new(){HasText="E2E đã sửa và lưu (bản sao)"});
            await Assertions.Expect(copy).ToHaveCountAsync(1);
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await copy.ScrollIntoViewIfNeededAsync();
            // Measure only once the board stands still: a late refresh or scroll moves the card away from the pointer.
            var from=await copy.BoundingBoxAsync();
            for(var attempt=0;attempt<20;attempt++)
            {
                await page.WaitForTimeoutAsync(250);var again=await copy.BoundingBoxAsync();
                var still=from is not null && again is not null && from.X==again.X && from.Y==again.Y && from.Height==again.Height;
                from=again;if(still)break;
            }
            var target=await page.Locator("#task-column-2").BoundingBoxAsync();
            Assert.NotNull(from);Assert.NotNull(target);
            var dropX=target!.X+target.Width/2;var dropY=target.Y+Math.Min(target.Height/2,150);
            await page.Mouse.MoveAsync(from!.X+25,from.Y+25);await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(from.X+35,from.Y+35,new(){Steps=5});
            await page.Mouse.MoveAsync(dropX,dropY,new(){Steps=25});
            await page.WaitForTimeoutAsync(300);
            // While dragging, the CDK keeps a placeholder copy of the card in the target column, so the card being
            // there does not prove it was saved. Wait for the server's answer before reloading the page.
            var saved=await page.RunAndWaitForResponseAsync(()=>page.Mouse.UpAsync(),
                r=>r.Request.Method=="POST" && new Uri(r.Url).AbsolutePath.EndsWith("/status"));
            Assert.True(saved.Ok,$"Status change returned {saved.Status}");
            var diagnostics=Path.Combine(root.FullName,".test-artifacts");Directory.CreateDirectory(diagnostics);
            await page.ScreenshotAsync(new(){Path=Path.Combine(diagnostics,"p104-drag.png"),FullPage=true});
            await Assertions.Expect(page.Locator("#task-column-2 app-task-card").Filter(new(){HasText="E2E đã sửa và lưu (bản sao)"})).ToHaveCountAsync(1);
            await page.ReloadAsync();await page.GetByRole(AriaRole.Button,new(){Name="Tất cả",Exact=false}).Last.ClickAsync();
            await Assertions.Expect(page.Locator("#task-column-2 app-task-card").Filter(new(){HasText="E2E đã sửa và lưu (bản sao)"})).ToHaveCountAsync(1);
            await page.Locator("app-task-card").Filter(new(){HasText="E2E đã sửa và lưu (bản sao)"}).Locator("article").ClickAsync();
            await page.GetByRole(AriaRole.Button,new(){Name="Lưu trữ công việc",Exact=true}).ClickAsync();
            await page.GetByRole(AriaRole.Button,new(){Name="Xác nhận lưu trữ",Exact=true}).ClickAsync();
            await Assertions.Expect(page.Locator(".drawer")).ToHaveCountAsync(0);
            await page.ReloadAsync();await page.GetByRole(AriaRole.Button,new(){Name="Tất cả",Exact=false}).Last.ClickAsync();
            await Assertions.Expect(page.Locator("app-task-card").Filter(new(){HasText="E2E đã sửa và lưu"})).ToHaveCountAsync(1);
            await Assertions.Expect(page.Locator("app-task-card").Filter(new(){HasText="E2E đã sửa và lưu (bản sao)"})).ToHaveCountAsync(0);
            Assert.Equal(1L,await db.ScalarAsync<long>("SELECT count(*) FROM tasks WHERE title='E2E đã sửa và lưu (bản sao)' AND archived_at IS NOT NULL;"));
            Assert.Empty(errors);
            // Server paging/search must reach records outside the first page and survive URL reload.
            await db.ExecuteAsync($$"""
                INSERT INTO tasks(code,title,created_by,status_id,priority_id,department_id)
                SELECT 'E2E-PAGE-'||i,CASE WHEN i=31 THEN 'Kết quả 100% có dấu' ELSE 'Phân trang '||i END,
                '{{TestDatabase.Admin}}',1,2,1 FROM generate_series(1,31)i;
                """);
            await page.GotoAsync(frontOrigin+"/tasks?view=all&pageSize=10&sort=createdAt&direction=asc");
            await Assertions.Expect(page.Locator("app-task-card")).ToHaveCountAsync(10);
            var firstPage=await page.Locator("app-task-card h4").AllTextContentsAsync();
            // The first page stays on screen until the second one arrives, so wait for the data, not only for the URL.
            await page.RunAndWaitForResponseAsync(()=>page.GetByRole(AriaRole.Button,new(){Name="Trang sau",Exact=true}).ClickAsync(),
                r=>r.Url.Contains("/api/tasks?") && r.Url.Contains("page=2") && r.Status==200);
            await page.WaitForURLAsync("**page=2**");
            await Assertions.Expect(page.Locator("app-task-card").GetByText(firstPage[0],new(){Exact=true})).ToHaveCountAsync(0);
            await Assertions.Expect(page.Locator("app-task-card")).ToHaveCountAsync(10);
            var secondPage=await page.Locator("app-task-card h4").AllTextContentsAsync();
            Assert.Empty(firstPage.Intersect(secondPage));
            await page.Locator("input.search-input").FillAsync("Kết quả 100%");
            await page.WaitForURLAsync(url=>url.Contains("search="));
            await Assertions.Expect(page.Locator("app-task-card")).ToHaveCountAsync(1);
            await Assertions.Expect(page.Locator("app-task-card h4")).ToHaveTextAsync("Kết quả 100% có dấu");
            // Wait for the actual filtered HTTP response after reload, rather than racing a 5s DOM assertion.
            var filteredReload=await page.RunAndWaitForResponseAsync(async()=>{await page.ReloadAsync();},
                response=>response.Url.Contains("/api/tasks?") && response.Url.Contains("search=") && response.Status==200);
            using(var filteredJson=JsonDocument.Parse(await filteredReload.TextAsync()))
                Assert.Equal(1,filteredJson.RootElement.GetProperty("total").GetInt32());
            await Assertions.Expect(page.Locator("app-task-card h4")).ToHaveTextAsync("Kết quả 100% có dấu");
            await page.GotoAsync(frontOrigin+"/projects?pageSize=10&search=khong-co");
            await Assertions.Expect(page.Locator("app-server-list-controls")).ToContainTextAsync("Không có dữ liệu phù hợp.");
            await page.GotoAsync(frontOrigin+"/inter-department-requests?pageSize=10&search=khong-co");
            await Assertions.Expect(page.Locator("app-server-list-controls")).ToContainTextAsync("Không có dữ liệu phù hợp.");
            Assert.Empty(errors);
            await page.GotoAsync(frontOrigin+"/tasks?view=all&pageSize=10&search="+Uri.EscapeDataString("Kết quả 100%"));
            await Assertions.Expect(page.Locator("app-task-card h4")).ToHaveTextAsync("Kết quả 100% có dấu");
            var artifacts=Path.Combine(root.FullName,".test-artifacts");Directory.CreateDirectory(artifacts);
            await page.ScreenshotAsync(new(){Path=Path.Combine(artifacts,"p104-browser.png"),FullPage=true});

            // A request between departments, worked by ordinary users with only the session the sign-in API returns.
            await db.ExecuteAsync($$"""
                INSERT INTO departments(company_id,code,name) VALUES (1,'IT','Phòng tiếp nhận');
                UPDATE profiles SET department_id=(SELECT id FROM departments WHERE code='IT') WHERE id IN ('{{TestDatabase.Manager}}','{{TestDatabase.Owner}}');
                UPDATE profiles SET full_name='Người xử lý' WHERE id='{{TestDatabase.Owner}}';
                INSERT INTO inter_request_sla_policies(key,label,target_hours,warn_hours) VALUES ('it-support','Hỗ trợ CNTT',24,6);
                """);
            var departmentId=await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
            async Task<IPage> OpenRequestsAsync(Guid id,string role,long department)
            {
                var opened=await browser.NewPageAsync(new(){ViewportSize=new(){Width=1440,Height=1080}});opened.SetDefaultTimeout(30000);
                opened.PageError+=(_,error)=>errors.Add(error);await opened.RouteAsync("https://localhost:7154/api/**",ProxyAsync);
                var session=JsonSerializer.Serialize(new{id,username=role,email=role+"@test.invalid",fullName=role,role,departmentId=department,isActive=true,createdAt="2026-10-21T00:00:00Z"});
                await opened.AddInitScriptAsync($"localStorage.setItem('etms-auth-token',{JsonSerializer.Serialize(ApiFactory.Token(id,role,department))});localStorage.setItem('etms-auth-user',{JsonSerializer.Serialize(session)});");
                await opened.GotoAsync(frontOrigin+"/inter-department-requests");return opened;
            }
            ILocator Button(ILocator scope,string name)=>scope.GetByRole(AriaRole.Button,new(){Name=name,Exact=true});
            async Task PickAsync(IPage on,string dialog,string field,string option)
            {
                await on.Locator(dialog+" .form-field-stack").Filter(new(){HasText=field}).GetByRole(AriaRole.Combobox).ClickAsync();
                await on.Locator("[role='option']").Filter(new(){HasText=option}).First.ClickAsync();
            }

            var requester=await OpenRequestsAsync(TestDatabase.Employee,"employee",1);
            await Button(requester.Locator(".hero"),"Tạo phiếu yêu cầu").ClickAsync();
            var create=requester.Locator(".create-modal");
            await create.GetByPlaceholder("Nhập tiêu đề ngắn gọn cho yêu cầu").FillAsync("Phiếu E2E");
            await create.GetByPlaceholder("Mô tả bối cảnh, đầu vào, kết quả mong muốn").FillAsync("Máy in không nhận lệnh");
            await Button(create,"Lưu phiếu").ClickAsync();
            await Assertions.Expect(create.GetByRole(AriaRole.Alert)).ToContainTextAsync("bên nhận");
            await PickAsync(requester,".create-modal","Bên nhận","Phòng tiếp nhận");
            await Button(create,"Lưu phiếu").ClickAsync();
            await Assertions.Expect(create).ToHaveCountAsync(0);
            var own=requester.Locator(".request-card").Filter(new(){HasText="Phiếu E2E"});
            await Assertions.Expect(own).ToContainTextAsync("Trung bình");
            await Assertions.Expect(Button(own,"Tiếp nhận")).ToHaveCountAsync(0);
            Assert.Equal(1L,await db.ScalarAsync<long>("SELECT requester_department_id FROM inter_department_requests WHERE title='Phiếu E2E'"));

            var receiver=await OpenRequestsAsync(TestDatabase.Manager,"manager",departmentId);
            var incoming=receiver.Locator(".request-card").Filter(new(){HasText="Phiếu E2E"});
            await Button(incoming,"Tiếp nhận").ClickAsync();
            await Button(incoming,"Phân công").ClickAsync();
            await PickAsync(receiver,".status-modal","Người xử lý","Người xử lý");
            await Button(receiver.Locator(".status-modal"),"Lưu phân công").ClickAsync();
            await Assertions.Expect(receiver.Locator(".status-modal")).ToHaveCountAsync(0);
            // Someone else finishes the request meanwhile: the refused change must not look saved.
            await Button(incoming,"Cập nhật trạng thái").ClickAsync();
            await db.ExecuteAsync("UPDATE inter_department_requests SET status='done' WHERE title='Phiếu E2E'");
            await Button(receiver.Locator(".status-modal"),"Lưu trạng thái").ClickAsync();
            await Assertions.Expect(receiver.Locator(".status-modal").GetByRole(AriaRole.Alert)).ToContainTextAsync("Chưa lưu");
            await Assertions.Expect(receiver.Locator(".feedback-pill")).ToHaveCountAsync(0);

            await requester.ReloadAsync();
            await Button(own,"Chi tiết").ClickAsync();
            var detail=requester.Locator(".detail-modal");
            await detail.Locator("textarea").FillAsync("Đã in được, cảm ơn.");
            await Button(detail,"Thêm trao đổi").ClickAsync();
            await Assertions.Expect(detail.Locator(".message-item")).ToContainTextAsync("Đã in được, cảm ơn.");
            await Button(detail,"Xác nhận đóng phiếu").ClickAsync();
            await Assertions.Expect(detail).ToContainTextAsync("Đã đóng");
            await Assertions.Expect(Button(detail,"Xác nhận đóng phiếu")).ToHaveCountAsync(0);
            Assert.Equal("closed",await db.ScalarAsync<string>("SELECT status::text FROM inter_department_requests WHERE title='Phiếu E2E'"));
            Assert.Empty(errors);
        }
        catch(Exception error)
        {
            var artifacts=Path.Combine(root.FullName,".test-artifacts");Directory.CreateDirectory(artifacts);
            await File.WriteAllTextAsync(Path.Combine(artifacts,"p105-browser-failure.txt"),error.ToString());
            throw;
        }
        finally { Stop(front);Stop(api); }
    }

    internal static int FreePort(){var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();return port;}
    internal static Process Start(string file,string directory,string[] args,Dictionary<string,string> env)
    {
        var start=new ProcessStartInfo(file){WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in args)start.ArgumentList.Add(arg);foreach(var pair in env)start.Environment[pair.Key]=pair.Value;
        var process=new Process{StartInfo=start};var log=new System.Collections.Concurrent.ConcurrentQueue<string>();
        process.OutputDataReceived+=(_,e)=>{if(e.Data is not null)log.Enqueue(e.Data);};
        process.ErrorDataReceived+=(_,e)=>{if(e.Data is not null)log.Enqueue(e.Data);};
        process.Start();Logs[process.Id]=log;process.BeginOutputReadLine();process.BeginErrorReadLine();return process;
    }
    internal static void Stop(Process process){if(!process.HasExited){process.Kill(entireProcessTree:true);process.WaitForExit(10000);}}
    internal static async Task ReadyAsync(string url,Process process)
    {
        using var client=new HttpClient(){Timeout=TimeSpan.FromSeconds(2)};
        for(var i=0;i<180;i++)
        {
            if(process.HasExited)throw new InvalidOperationException("E2E server exited before readiness: "+string.Join("\n",Logs[process.Id].TakeLast(15)));
            try{var response=await client.GetAsync(url);if((int)response.StatusCode<500)return;}catch(HttpRequestException){}catch(TaskCanceledException){}
            await Task.Delay(500);
        }
        throw new TimeoutException("E2E server did not start.");
    }
}
