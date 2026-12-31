using System.Net;
using System.Net.Http.Json;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Tasks;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

public sealed class SupabaseAttachmentStorageTests
{
    private const string Key="tasks/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb/cccccccccccccccccccccccccccccccc";
    private sealed class Handler : HttpMessageHandler
    {
        public bool Public,Fail,Redirect,Stall,BodyReadStarted;
        public List<(string Method,string Path,string? Authorization,string? ApiKey,byte[]? Body)> Requests=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Requests.Add((request.Method.Method,request.RequestUri!.AbsolutePath,request.Headers.Authorization?.ToString(),request.Headers.GetValues("apikey").Single(),request.Content is null?null:await request.Content.ReadAsByteArrayAsync(token)));
            if(Fail)return new(HttpStatusCode.ServiceUnavailable);
            if(Redirect)return new(HttpStatusCode.Redirect);
            return request.RequestUri.AbsolutePath.Contains("/bucket/")
              ? new(HttpStatusCode.OK) {Content=JsonContent.Create(new { @public=Public })}
              : new(HttpStatusCode.OK) {Content=Stall ? new StreamContent(new StalledStream(()=>BodyReadStarted=true)) : new ByteArrayContent([1,2,3])};
        }
    }
    private sealed class StalledStream(Action started) : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        { started();try {await Task.Delay(Timeout.Infinite,token);} catch(OperationCanceledException) {throw new OperationCanceledException(token);} return 0; }
    }
    private static SupabaseAttachmentStorage Create(Handler handler,string key="sb_secret_test_only") => new(new HttpClient(handler),new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
    { ["Supabase:Url"]="https://storage.invalid",["Supabase:ServiceRoleKey"]=key,["Supabase:StorageBucket"]="task-attachments" }).Build());
    [Fact]
    public async Task UsesPrivateBucketServerKeyAndDocumentedStoragePathsWithoutPublishingCredentials()
    {
        var handler=new Handler();var storage=Create(handler);
        await storage.PutAsync(Key,[1,2,3],"image/png",default);Assert.Equal(new byte[]{1,2,3},await storage.ReadAsync(Key,3,default));await storage.DeleteAsync(Key,default);
        Assert.Contains(handler.Requests,r=>r.Method=="POST" && r.Path=="/storage/v1/object/task-attachments/"+Key);
        Assert.Contains(handler.Requests,r=>r.Method=="GET" && r.Path=="/storage/v1/object/authenticated/task-attachments/"+Key);
        Assert.Contains(handler.Requests,r=>r.Method=="DELETE" && r.Path=="/storage/v1/object/task-attachments");
        Assert.All(handler.Requests,r=>{Assert.Equal("sb_secret_test_only",r.ApiKey);Assert.Null(r.Authorization);});
    }
    [Fact]
    public async Task RejectsPublicBucketAndUntrustedKeysBeforeSendingFileBytes()
    {
        var handler=new Handler{Public=true};var storage=Create(handler);
        await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.PutAsync(Key,[1],"text/plain",default));
        await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.ReadAsync(Key,10,default));
        Assert.All(handler.Requests,r=>Assert.Contains("/bucket/",r.Path));
        handler.Requests.Clear();await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.PutAsync(Key.Replace("tasks/","other/"),[1],"text/plain",default));await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.PutAsync("../../escape",[1],"text/plain",default));Assert.Empty(handler.Requests);
    }
    [Fact]
    public async Task MapsProviderFailuresAndRejectsOversizedDownloads()
    {
        var handler=new Handler();var storage=Create(handler);
        await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.ReadAsync(Key,2,default));
        handler.Fail=true;await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.PutAsync(Key,[1],"text/plain",default));
        handler.Fail=false;handler.Redirect=true;await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.ReadAsync(Key,100,default));
    }
    [Fact]
    public async Task DownloadBodyHasADeadlineAfterHeadersHaveArrived()
    {
        var handler=new Handler{Stall=true};
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {["Supabase:Url"]="https://storage.invalid",["Supabase:ServiceRoleKey"]="sb_secret_test_only"}).Build();
        var storage=new SupabaseAttachmentStorage(new HttpClient(handler){Timeout=TimeSpan.FromSeconds(1)},config);
        await Assert.ThrowsAsync<AttachmentStorageException>(()=>storage.ReadAsync(Key,100,default));
        Assert.True(handler.BodyReadStarted);
    }

}
