namespace EnterpriseTask.Application.Common;

public sealed record ListPage<T>(IReadOnlyList<T> Items, long Total, int Page, int PageSize);
