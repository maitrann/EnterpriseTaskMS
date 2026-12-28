using System.Reflection;
using System.Text;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using EnterpriseTask.Infrastructure.Tasks;
using EnterpriseTask.Infrastructure.Projects;
using EnterpriseTask.Infrastructure.InterDepartmentRequests;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category","Integration")]
public sealed class ListQueryPlanTests(PostgresFixture postgres)
{
    private static (string Sql, (string Name,object? Value)[] Parameters) Query(Type type,object query,params object?[] arguments)
    {
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        var sql=(string)type.GetMethod("BuildReadSql",flags)!.Invoke(null,[query])!;
        var parameters=(IEnumerable<(string Name,object? Value)>)type.GetMethod("Parameters",flags)!.Invoke(null,arguments)!;
        return (sql,parameters.ToArray());
    }
    [PostgresFact]
    public async Task ExplainRepresentativeRealListQueriesWithProductionIndexes()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
            INSERT INTO tasks(code,title,department_id,created_by,status_id,priority_id,due_date,created_at)
            SELECT 'PLAN-'||i,'Kế hoạch '||i,1,'{{TestDatabase.Admin}}',1,2,'2026-12-31',now()-(i||' minutes')::interval FROM generate_series(1,5000)i;
            INSERT INTO projects(code,name,department_id,created_by) SELECT 'PLAN-'||i,'Dự án '||i,1,'{{TestDatabase.Admin}}' FROM generate_series(1,2500)i;
            INSERT INTO inter_department_requests(code,type,title,description,target_department_id,due_date)
            SELECT 'PLAN-'||i,'it-support','Yêu cầu '||i,'Mô tả',1,'2026-12-31' FROM generate_series(1,2500)i;
            ANALYZE;
            """);
        await using var context=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);
        var tasks=new PostgresTaskQueries(context);
        Assert.Equal(25,(await tasks.GetTaskPageAsync(TestDatabase.Admin,new(),default)).Items.Count);
        await tasks.GetTaskPageAsync(TestDatabase.Manager,new(){Search="Kế hoạch",PriorityId=2,Sort="dueDate",Direction="asc"},default);
        var scope=new UserScope(TestDatabase.Manager,1,false,false,true);
        await new PostgresProjectQueries(context).GetProjectsAsync(scope,new(){Search="Dự án"},default);
        await new PostgresInterDepartmentRequestQueries(context).GetRequestsAsync(scope,new(){Status="new"},default);
        var taskDefault=new TaskListQuery();
        var taskFilter=new TaskListQuery {Search="Kế hoạch",PriorityId=2,Sort="dueDate",Direction="asc"};
        var projectFilter=new ScopedListQuery {Search="Dự án"};
        var requestFilter=new ScopedListQuery {Status="new"};
        var queries=new[]{
            Query(typeof(PostgresTaskQueries),taskDefault,TestDatabase.Admin,null,taskDefault),
            Query(typeof(PostgresTaskQueries),taskFilter,TestDatabase.Manager,null,taskFilter),
            Query(typeof(PostgresProjectQueries),projectFilter,scope,projectFilter),
            Query(typeof(PostgresInterDepartmentRequestQueries),requestFilter,scope,requestFilter,null)
        };
        var report=new StringBuilder("P1-05: local PostgreSQL; 5001 tasks / 2500 projects / 2500 requests. Production non-vector indexes.\n");
        await using var connection=new NpgsqlConnection(db.ConnectionString);await connection.OpenAsync();
        foreach(var query in queries)
        {
            await using var explain=new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS, FORMAT TEXT) "+query.Sql,connection);
            foreach(var p in query.Parameters) explain.Parameters.AddWithValue(p.Name,p.Value??DBNull.Value);
            await using var reader=await explain.ExecuteReaderAsync();var lines=new List<string>();while(await reader.ReadAsync())lines.Add(reader.GetString(0));
            Assert.Contains(lines,l=>l.Contains("Limit"));
            report.AppendLine(query.Sql).AppendLine(string.Join('\n',lines)).AppendLine();
        }
        var root=new DirectoryInfo(AppContext.BaseDirectory);while(root is not null && !Directory.Exists(Path.Combine(root.FullName,"enterprise-task-ms")))root=root.Parent;
        var artifacts=Path.Combine(root!.FullName,".test-artifacts");Directory.CreateDirectory(artifacts);
        await File.WriteAllTextAsync(Path.Combine(artifacts,"p105-query-plans.txt"),report.ToString());
    }
}
