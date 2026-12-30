using System.ComponentModel.DataAnnotations;
using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Tasks;

public sealed class TaskCommentPageQuery
{
    [Range(1,int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1,100)] public int PageSize { get; set; } = 25;
}
public sealed class TaskMentionCandidateQuery
{
    [Range(1,int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1,100)] public int PageSize { get; set; } = 25;
    [StringLength(100)] public string? Search { get; set; }
    public bool IsInternal { get; set; }
}
public sealed record TaskCommentUserDto(Guid Id,string? Name);
public sealed record TaskCommentDto(Guid Id,Guid TaskId,Guid? AuthorId,string? AuthorName,
    string Content,DateTimeOffset CreatedAt,bool IsInternal,Guid? ParentCommentId,
    IReadOnlyList<TaskCommentUserDto> MentionedUsers,
    DateTimeOffset? EditedAt,bool IsDeleted,bool CanEdit,bool CanDelete);
public sealed class UpdateTaskCommentRequest
{
    [Required,StringLength(10000,MinimumLength=1)] public string Content { get; init; } = "";
    [MaxLength(50)] public Guid[]? MentionedUserIds { get; init; }
}
public sealed record TaskCommentPageDto(IReadOnlyList<TaskCommentDto> Items,long Total,int Page,int PageSize,
    bool CanWrite,bool CanWriteInternal);
