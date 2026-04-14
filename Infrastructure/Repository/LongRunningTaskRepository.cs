using Application.Ports;
using Application.Service;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Infrastructure.Repository;

internal class LongRunningTaskRepository(string connectionString)
{

    private const string CreateTaskSql =
        """
        INSERT INTO LongRunningTask (Id, TaskType, CreatedAt, UpdatedAt, State, Details)
        VALUES (@Id, @TaskType, @CreatedAt, @UpdatedAt, @State, @Details)
        """;
    
    private const string UpdateTaskSql =
        """
        UPDATE LongRunningTask
        SET TaskType = @TaskType,
            UpdatedAt = @UpdatedAt,
            State = @State,
            Details = @Details
        WHERE Id = @Id
        """;
    
    private const string GetTaskByIdSql =
        """
        SELECT Id, TaskType, CreatedAt, UpdatedAt, State, Details
        FROM LongRunningTask
        WHERE Id = @Id
        """;
    
    private const string GetPendingTasksSql =
        """
        SELECT Id, TaskType, CreatedAt, UpdatedAt, State, Details
        FROM LongRunningTask
        WHERE TaskType = @TaskType AND State = @PendingState
        ORDER BY CreatedAt
        """;
    
    public async Task CreateAsync(LongRunningTask task, CancellationToken ct)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);

        await connection.ExecuteAsync(new CommandDefinition(
            CreateTaskSql,
            new
            {
                task.Id,
                TaskType = task.Type,
                CreatedAt = task.CreatedAt.ToString("O"),
                UpdatedAt = task.UpdatedAt?.ToString("O"),
                State = (int)task.State,
                task.Details
            },
            cancellationToken: ct));
    }

    public async Task UpdateAsync(LongRunningTask task, CancellationToken ct)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);

        await connection.ExecuteAsync(new CommandDefinition(
            UpdateTaskSql,
            new
            {
                task.Id,
                TaskType = task.Type,
                UpdatedAt = task.UpdatedAt?.ToString("O"),
                State = (int)task.State,
                task.Details
            },
            cancellationToken: ct));
    }

    public async Task<LongRunningTask> GetByIdAsync(string id, CancellationToken ct)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);

        var result = await connection.QuerySingleOrDefaultAsync<LongRunningTaskEntity>(
            new CommandDefinition(GetTaskByIdSql, new { Id = id }, cancellationToken: ct));

        if (result == null)
            throw new InvalidOperationException($"Task with id {id} not found");

        return new LongRunningTask
        {
            Id = result.Id,
            Type = result.TaskType,
            CreatedAt = DateTime.Parse(result.CreatedAt),
            UpdatedAt = string.IsNullOrEmpty(result.UpdatedAt) ? null : DateTime.Parse(result.UpdatedAt),
            State = (LongRunningTaskState)result.State,
            Details = result.Details
        };
    }

    public async Task<List<LongRunningTask>> GetPendingTasksAsync(string taskType, CancellationToken ct)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);

        var results = await connection.QueryAsync<LongRunningTaskEntity>(
            new CommandDefinition(
                GetPendingTasksSql,
                new { TaskType = taskType, PendingState = (int)LongRunningTaskState.Pending },
                cancellationToken: ct));

        return results.Select(r => new LongRunningTask
        {
            Id = r.Id,
            Type = r.TaskType,
            CreatedAt = DateTime.Parse(r.CreatedAt),
            UpdatedAt = string.IsNullOrEmpty(r.UpdatedAt) ? null : DateTime.Parse(r.UpdatedAt),
            State = (LongRunningTaskState)r.State,
            Details = r.Details
        }).ToList();
    }

    private record LongRunningTaskEntity
    {
        public required string Id { get; init; }
        public required string TaskType { get; init; }
        public required string CreatedAt { get; init; }
        public string? UpdatedAt { get; init; }
        public int State { get; init; }
        public string? Details { get; init; }
    }
}