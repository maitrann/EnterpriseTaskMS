using System.ComponentModel.DataAnnotations;

namespace EnterpriseTask.Application.InterDepartmentRequests;

public sealed record CreateInterDepartmentRequestCommand(
    string Type,
    string Title,
    string Description,
    long? RequesterDepartmentId,
    long? TargetDepartmentId,
    string Priority,
    DateOnly DueDate,
    Dictionary<string, string>? FormValues,
    string? Note);

/// <summary>Type and receiving department stay: a request sent to the wrong place is withdrawn and sent again.</summary>
public sealed record UpdateInterDepartmentRequestCommand(
    [Required, StringLength(300)] string Title,
    [Required, StringLength(10000)] string Description,
    [Required, RegularExpression("low|medium|high|critical")] string Priority,
    [Required] DateOnly? DueDate,
    Dictionary<string, string>? FormValues,
    [StringLength(10000)] string? Note);

public sealed record AssignOwnerRequest(Guid OwnerId);

public sealed record UpdateRequestStatusRequest(string Status);

public sealed record AddRequestMessageRequest(string Body);

public enum InterDepartmentRequestCommandResult
{
    Success,
    NotFound,
    Forbidden,
    InvalidState
}

public sealed record InterDepartmentRequestCreateResult(InterDepartmentRequestCommandResult Result, Guid? Id = null);
