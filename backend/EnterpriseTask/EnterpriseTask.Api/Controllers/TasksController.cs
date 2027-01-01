using EnterpriseTask.Application.Audit;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseTask.Api.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
[Route("api/tasks")]
public sealed partial class TasksController(
    ITaskQueries taskQueries,
    ITaskCommands taskCommands,
    CreateTaskHandler createTaskHandler,
    UpdateTaskStatusHandler updateTaskStatusHandler,
    ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListPage<TaskDto>>> Get([FromQuery] TaskListQuery query, CancellationToken cancellationToken)
    {
        return TryGetActorId(out var actorUserId)
            ? Ok(await taskQueries.GetTaskPageAsync(actorUserId, query, cancellationToken))
            : Unauthorized();
    }

    [HttpGet("activities")]
    public async Task<ActionResult<IReadOnlyList<TaskActivityDto>>> GetActivities(CancellationToken cancellationToken, [FromQuery] Guid? taskId = null)
    {
        return TryGetActorId(out var actorUserId)
            ? Ok(await taskQueries.GetActivitiesAsync(actorUserId, cancellationToken, taskId))
            : Unauthorized();
    }

    /// <summary>Paged audit timeline of one task (P2-03). Same concealment as task detail: 404 when not accessible.</summary>
    [HttpGet("{id:guid}/timeline")]
    public async Task<ActionResult<PagedResult<TaskTimelineEntryDto>>> GetTimeline(
        Guid id, [FromQuery] TimelineQuery query, [FromServices] IAuditQueries auditQueries, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId)) return Unauthorized();
        if (query.Validate() is { } error) return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["query"] = [error] }));
        if (await taskQueries.GetTaskAsync(actorUserId, id, cancellationToken) is null) return NotFound();
        return Ok(await auditQueries.GetTaskTimelineAsync(actorUserId, id, query, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TaskDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId)) return Unauthorized();
        var task = await taskQueries.GetTaskAsync(actorUserId, id, cancellationToken);
        // Conceal the existence of inaccessible and confidential tasks.
        return task is null ? NotFound() : Ok(task);
    }

    [HttpGet("form-options")]
    public async Task<ActionResult<TaskFormOptionsDto>> GetFormOptions(CancellationToken cancellationToken)
    {
        return TryGetActorId(out var actorUserId)
            ? Ok(await taskQueries.GetFormOptionsAsync(actorUserId, cancellationToken))
            : Unauthorized();
    }

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicyNames.TaskCreate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<ActionResult> Create(CreateTaskRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await createTaskHandler.HandleAsync(actorUserId, request, cancellationToken);
        return result.Result == TaskCommandResult.Forbidden
            ? Forbid()
            : result.Result == TaskCommandResult.Success
                ? CreatedAtAction(nameof(GetById), new { id = result.Id }, new { id = result.Id })
                : ToCreateActionResult(result);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> Update(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        return ToActionResult(await taskCommands.UpdateAsync(actorUserId, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/archive")]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken cancellationToken)
        => TryGetActorId(out var actorId)
            ? ToActionResult(await taskCommands.ArchiveAsync(actorId, id, cancellationToken))
            : Unauthorized();

    [HttpGet("archived")]
    public async Task<ActionResult<ListPage<ArchivedTaskDto>>> GetArchived([FromQuery] ScopedListQuery query, [FromServices] IArchivedTasks archived, CancellationToken cancellationToken)
        => await archived.GetAsync(currentUser.GetRequiredScope(), query, cancellationToken) is { } page ? Ok(page) : Forbid();

    [HttpPost("{id:guid}/restore")]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> Restore(Guid id, [FromServices] IArchivedTasks archived, CancellationToken cancellationToken)
        => await archived.RestoreAsync(currentUser.GetRequiredScope(), id, cancellationToken) switch
        {
            RestoreTaskOutcome.Restored => NoContent(),
            RestoreTaskOutcome.NotFound => NotFound(),
            RestoreTaskOutcome.Forbidden => Forbid(),
            // The screen words the message from the reason.
            var outcome => Problem(statusCode: StatusCodes.Status409Conflict, title: "Task not restored", type: $"restore:{outcome}")
        };

    [HttpPut("{id:guid}/progress-mode")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> SetProgressMode(Guid id, SetTaskProgressModeRequest request, CancellationToken cancellationToken)
        => TryGetActorId(out var actorId)
            ? ToActionResult(await taskCommands.SetProgressModeAsync(actorId,id,request,cancellationToken))
            : Unauthorized();

    [HttpPut("{id:guid}/due-date")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> SetDueDate(Guid id, SetTaskDueDateRequest request, CancellationToken cancellationToken)
        => TryGetActorId(out var actorId)
            ? ToActionResult(await taskCommands.SetDueDateAsync(actorId, id, request, cancellationToken))
            : Unauthorized();

    [HttpPost("{id:guid}/status")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> UpdateStatus(Guid id, UpdateTaskStatusRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        return ToActionResult(await updateTaskStatusHandler.HandleAsync(actorUserId, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/assignee")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskAssign)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> TransferAssignee(Guid id, TransferTaskAssigneeRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        return ToActionResult(await taskCommands.TransferAssigneeAsync(actorUserId, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/duplicate")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskCreate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<ActionResult> Duplicate(Guid id, DuplicateTaskRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await taskCommands.DuplicateAsync(actorUserId, id, request, cancellationToken);
        return ToCreateActionResult(result);
    }

    [HttpGet("{id:guid}/comments")]
    public async Task<ActionResult<TaskCommentPageDto>> GetComments(Guid id, [FromQuery] TaskCommentPageQuery query, CancellationToken token)
    {
        if (!TryGetActorId(out var actor)) return Unauthorized();
        var result=await taskQueries.GetCommentsAsync(actor,id,query,token);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("{id:guid}/comments/mention-candidates")]
    public async Task<ActionResult<ListPage<TaskCommentUserDto>>> GetMentionCandidates(Guid id, [FromQuery] TaskMentionCandidateQuery query, CancellationToken token)
    {
        if (!TryGetActorId(out var actor)) return Unauthorized();
        var result=await taskQueries.GetMentionCandidatesAsync(actor,id,query,token);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{id:guid}/comments")]
    [Authorize(Policy = AuthorizationPolicyNames.CommentCreate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<ActionResult> AddComment(Guid id, AddTaskCommentRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actor)) return Unauthorized();
        var result=await taskCommands.AddCommentAsync(actor,id,request,cancellationToken);
        if(result.Result != TaskCommandResult.Success) return ToCreateActionResult(result);
        var comment=await taskQueries.GetCommentAsync(actor,id,result.Id!.Value,cancellationToken);
        return comment is null ? NotFound() : CreatedAtAction(nameof(GetComments),new {id},comment);
    }

    [HttpPut("{id:guid}/comments/{commentId:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.CommentCreate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> UpdateComment(Guid id, Guid commentId, UpdateTaskCommentRequest request, CancellationToken cancellationToken)
        => TryGetActorId(out var actor) ? ToActionResult(await taskCommands.UpdateCommentAsync(actor, id, commentId, request, cancellationToken)) : Unauthorized();

    [HttpDelete("{id:guid}/comments/{commentId:guid}")]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> DeleteComment(Guid id, Guid commentId, CancellationToken cancellationToken)
        => TryGetActorId(out var actor) ? ToActionResult(await taskCommands.DeleteCommentAsync(actor, id, commentId, cancellationToken)) : Unauthorized();

    [HttpPost("{id:guid}/extension-requests")]
    [EnableRateLimiting("ApiMutation")]
    public async Task<ActionResult> RequestExtension(Guid id, CreateTaskExtensionRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await taskCommands.RequestExtensionAsync(actorUserId, id, request, cancellationToken);
        return ToCreateActionResult(result);
    }

    [HttpPost("{id:guid}/extension-requests/{requestId:guid}/review")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> ReviewExtension(Guid id, Guid requestId, ReviewTaskExtensionRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        return ToActionResult(await taskCommands.ReviewExtensionAsync(actorUserId, id, requestId, request, cancellationToken));
    }

    [HttpPost("{id:guid}/subtasks")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<ActionResult> CreateSubTask(Guid id, CreateSubTaskRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await taskCommands.CreateSubTaskAsync(actorUserId, id, request, cancellationToken);
        return ToCreateActionResult(result);
    }

    [HttpPut("{id:guid}/subtasks/{subTaskId:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> UpdateSubTask(Guid id, Guid subTaskId, UpdateSubTaskRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        return ToActionResult(await taskCommands.UpdateSubTaskAsync(actorUserId, id, subTaskId, request, cancellationToken));
    }

    [HttpGet("{id:guid}/dependencies")]
    public async Task<ActionResult<TaskDependenciesDto>> GetDependencies(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId)) return Unauthorized();
        var result = await taskQueries.GetDependenciesAsync(actorUserId, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>How likely the deadline is to be missed, by fixed rules (P3-10).</summary>
    [HttpGet("{id:guid}/risk")]
    public async Task<ActionResult<TaskRiskDto>> GetRisk(Guid id, [FromServices] ITaskSuggestions suggestions, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId)) return Unauthorized();
        return await suggestions.GetRiskAsync(actorUserId, id, cancellationToken) is { } risk ? Ok(risk) : NotFound();
    }

    [HttpGet("risks")]
    public async Task<ActionResult<IReadOnlyList<TaskAtRiskDto>>> GetAtRisk([FromServices] ITaskSuggestions suggestions, CancellationToken cancellationToken)
        => TryGetActorId(out var actorUserId) ? Ok(await suggestions.GetAtRiskAsync(actorUserId, cancellationToken)) : Unauthorized();

    /// <summary>Open tasks that say the same as a new title, or tasks a misspelt search may have meant.</summary>
    [HttpGet("similar")]
    public async Task<ActionResult<IReadOnlyList<SimilarTaskDto>>> GetSimilar([FromQuery] SimilarTaskQuery query, [FromServices] ITaskSuggestions suggestions, CancellationToken cancellationToken)
        => TryGetActorId(out var actorUserId) ? Ok(await suggestions.FindSimilarAsync(actorUserId, query, cancellationToken)) : Unauthorized();

    /// <summary>Advice for a form being filled in. Nothing is saved; the normal commands apply what the person chooses.</summary>
    [HttpGet("suggestions")]
    public async Task<ActionResult<TaskSuggestionsDto>> GetSuggestions([FromQuery] TaskSuggestionQuery query, [FromServices] ITaskSuggestions suggestions, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId)) return Unauthorized();
        return await suggestions.SuggestAsync(actorUserId, query, cancellationToken) is { } result ? Ok(result) : NotFound();
    }

    [HttpPost("{id:guid}/dependencies")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> AddDependency(Guid id, AddTaskDependencyRequest request, CancellationToken cancellationToken)
        => TryGetActorId(out var actorUserId)
            ? ToActionResult(await taskCommands.AddDependencyAsync(actorUserId, id, request.DependsOnId!.Value, cancellationToken))
            : Unauthorized();

    [HttpDelete("{id:guid}/dependencies/{dependsOnId:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> RemoveDependency(Guid id, Guid dependsOnId, CancellationToken cancellationToken)
        => TryGetActorId(out var actorUserId)
            ? ToActionResult(await taskCommands.RemoveDependencyAsync(actorUserId, id, dependsOnId, cancellationToken))
            : Unauthorized();

    [HttpDelete("{id:guid}/subtasks/{subTaskId:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskUpdate)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> DeleteSubTask(Guid id, Guid subTaskId, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorUserId))
        {
            return Unauthorized();
        }

        return ToActionResult(await taskCommands.DeleteSubTaskAsync(actorUserId, id, subTaskId, cancellationToken));
    }

    private bool TryGetActorId(out Guid actorUserId)
    {
        return currentUser.TryGetUserId(out actorUserId);
    }

    private IActionResult ToActionResult(TaskCommandResult result)
    {
        return result switch
        {
            TaskCommandResult.Success => NoContent(),
            TaskCommandResult.Forbidden => Forbid(),
            TaskCommandResult.Conflict => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Task mutation conflict",
                detail: "The requested task change is not valid for the current task state."),
            _ => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Task not found",
                detail: "The requested task or related resource was not found.")
        };
    }

    private ActionResult ToCreateActionResult(TaskCreateResult result)
    {
        return result.Result switch
        {
            TaskCommandResult.Success => Ok(new { id = result.Id }),
            TaskCommandResult.Forbidden => Forbid(),
            TaskCommandResult.Conflict => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Task mutation conflict",
                detail: "The requested task change is not valid for the current task state."),
            _ => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Task not found",
                detail: "The requested task or related resource was not found.")
        };
    }
}
