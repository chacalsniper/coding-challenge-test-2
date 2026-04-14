namespace Application.Ports;

public record LongRunningTask
{
    public required string Id { get; init; }
    public required string Type { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public LongRunningTaskState State { get; init; }
    public string? Details { get; init; }
}

public enum LongRunningTaskState
{
    Pending = 0,
    InProgress = 1,
    Completed = 2,
    PartiallyCompleted = 3,
    Failed = 9
}

public interface ILongRunningTaskService
{
    public Task<LongRunningTask> CreateAsync(string id, string taskType, CancellationToken ct);
    public Task<LongRunningTask> GetByIdAsync(string id, CancellationToken ct);
    public Task<List<LongRunningTask>> GetPendingTasksAsync(string taskType, int limit, CancellationToken ct);
    public Task SetToInProgressAsync(string id, string? details, CancellationToken ct);
    public Task SetToCompletedAsync(string id, string? details, CancellationToken ct);
    public Task SetToPartiallyCompletedAsync(string id, string? details, CancellationToken ct);
    public Task SetToFailedAsync(string id, string? details, CancellationToken ct);
}