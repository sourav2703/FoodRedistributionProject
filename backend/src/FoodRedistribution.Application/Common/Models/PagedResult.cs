namespace FoodRedistribution.Application.Common.Models;

/// <summary>Standard server-side paging envelope: items plus the paging metadata.</summary>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize);
