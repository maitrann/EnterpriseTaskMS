using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Projects;

public interface IProjectQueries
{
    Task<ListPage<ProjectDto>> GetProjectsAsync(UserScope scope, ScopedListQuery query, CancellationToken cancellationToken);
}
