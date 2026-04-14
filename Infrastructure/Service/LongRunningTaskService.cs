using Application.Ports;
using Application.Service;
using Infrastructure.Repository;

namespace Infrastructure.Service;

internal class LongRunningTaskService(LongRunningTaskRepository repository) : ILongRunningTaskService
{
    public async Task<LongRunningTask> CreateAsync(string id, string taskType, CancellationToken ct)
    {
        var task = new LongRunningTask
        {
            Id = id,
            Type = taskType,
            State = LongRunningTaskState.Pending,
            CreatedAt = DateTime.UtcNow
        };
        
        await repository.CreateAsync(task, ct);
        return task;
    }

    public async Task<LongRunningTask> GetByIdAsync(string id, CancellationToken ct)
    {
        return await repository.GetByIdAsync(id, ct);
    }

    public async Task<List<LongRunningTask>> GetPendingTasksAsync(string taskType, int limit, CancellationToken ct)
    {
        return await repository.GetPendingTasksAsync(taskType, ct);
    }

    public async Task SetToInProgressAsync(string id, string? details, CancellationToken ct)
    {
        var task = await repository.GetByIdAsync(id, ct);
        var updatedTask = task with
        {
            State = LongRunningTaskState.InProgress,
            UpdatedAt = DateTime.UtcNow,
            Details = details
        };
        await repository.UpdateAsync(updatedTask, ct);
    }

    public async Task SetToCompletedAsync(string id, string? details, CancellationToken ct)
    {
        var task = await repository.GetByIdAsync(id, ct);
        var updatedTask = task with
        {
            State = LongRunningTaskState.Completed,
            UpdatedAt = DateTime.UtcNow,
            Details = details
        };
        await repository.UpdateAsync(updatedTask, ct);
    }

    public async Task SetToPartiallyCompletedAsync(string id, string? details, CancellationToken ct)
    {
        var task = await repository.GetByIdAsync(id, ct);
        var updatedTask = task with
        {
            State = LongRunningTaskState.PartiallyCompleted,
            UpdatedAt = DateTime.UtcNow,
            Details = details
        };
        await repository.UpdateAsync(updatedTask, ct);
    }

    public async Task SetToFailedAsync(string id, string? details, CancellationToken ct)
    {
        var task = await repository.GetByIdAsync(id, ct);
        var updatedTask = task with
        {
            State = LongRunningTaskState.Failed,
            UpdatedAt = DateTime.UtcNow,
            Details = details
        };
        await repository.UpdateAsync(updatedTask, ct);
    }
}