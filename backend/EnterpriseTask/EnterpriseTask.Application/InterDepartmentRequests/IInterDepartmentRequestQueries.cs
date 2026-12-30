using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.InterDepartmentRequests;

public interface IInterDepartmentRequestQueries
{
    Task<ListPage<InterDepartmentRequestDto>> GetRequestsAsync(UserScope scope, ScopedListQuery query, CancellationToken cancellationToken);

    /// <summary>Null when the request does not exist or the reader may not open it.</summary>
    Task<InterDepartmentRequestDto?> GetRequestAsync(UserScope scope, Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RequestDepartmentRefDto>> GetDepartmentOptionsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RequestOwnerRefDto>> GetOwnerOptionsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RequestSlaPolicyDto>> GetSlaPoliciesAsync(CancellationToken cancellationToken);
}

public interface IInterDepartmentRequestCommands
{
    Task<InterDepartmentRequestCreateResult> CreateAsync(UserScope scope, CreateInterDepartmentRequestCommand request, CancellationToken cancellationToken);

    Task<InterDepartmentRequestCommandResult> AcknowledgeAsync(UserScope scope, Guid requestId, CancellationToken cancellationToken);

    Task<InterDepartmentRequestCommandResult> AssignOwnerAsync(UserScope scope, Guid requestId, AssignOwnerRequest request, CancellationToken cancellationToken);

    Task<InterDepartmentRequestCommandResult> UpdateStatusAsync(UserScope scope, Guid requestId, UpdateRequestStatusRequest request, CancellationToken cancellationToken);

    Task<InterDepartmentRequestCreateResult> AddMessageAsync(UserScope scope, Guid requestId, AddRequestMessageRequest request, CancellationToken cancellationToken);

    Task<InterDepartmentRequestCommandResult> CloseAsync(UserScope scope, Guid requestId, CancellationToken cancellationToken);

    /// <summary>By the requester, until the receiving department has taken it.</summary>
    Task<InterDepartmentRequestCommandResult> UpdateAsync(UserScope scope, Guid requestId, UpdateInterDepartmentRequestCommand request, CancellationToken cancellationToken);

    /// <summary>By the requester, until someone is working on it.</summary>
    Task<InterDepartmentRequestCommandResult> WithdrawAsync(UserScope scope, Guid requestId, CancellationToken cancellationToken);
}
