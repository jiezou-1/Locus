using Locus.Application.Persistence;
using Locus.Domain;
using Microsoft.Data.Sqlite;

namespace Locus.Infrastructure.Persistence;

public sealed class SqliteVirtualWorkspaceStore : IVirtualWorkspaceStore
{
    private readonly string _connectionString;

    public SqliteVirtualWorkspaceStore(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
    }

    public async Task SaveAsync(VirtualWorkspace workspace, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        var state = workspace.ToState();

        await ExecuteAsync(connection, transaction, """
            INSERT INTO Workspaces (Id, Name, RootNodeId, CreatedAt, UpdatedAt)
            VALUES ($id, $name, $rootNodeId, $createdAt, $updatedAt)
            ON CONFLICT(Id) DO UPDATE SET
                Name = excluded.Name,
                RootNodeId = excluded.RootNodeId,
                UpdatedAt = excluded.UpdatedAt;
            """, cancellationToken,
            ("$id", state.Id), ("$name", state.Name), ("$rootNodeId", state.RootNodeId),
            ("$createdAt", state.CreatedAt), ("$updatedAt", state.UpdatedAt));

        await ExecuteAsync(connection, transaction, "DELETE FROM VirtualEntries WHERE WorkspaceId = $workspaceId;", cancellationToken, ("$workspaceId", state.Id));
        await ExecuteAsync(connection, transaction, "DELETE FROM VirtualNodes WHERE WorkspaceId = $workspaceId;", cancellationToken, ("$workspaceId", state.Id));
        await ExecuteAsync(connection, transaction, "DELETE FROM RealTargets WHERE WorkspaceId = $workspaceId;", cancellationToken, ("$workspaceId", state.Id));

        foreach (var target in state.Targets)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO RealTargets (Id, WorkspaceId, CanonicalPath, Kind)
                VALUES ($id, $workspaceId, $canonicalPath, $kind);
                """, cancellationToken,
                ("$id", target.Id), ("$workspaceId", state.Id), ("$canonicalPath", target.CanonicalPath), ("$kind", (int)target.Kind));
        }

        foreach (var node in state.Nodes)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO VirtualNodes (Id, WorkspaceId, Kind, Name, IconKey, RealTargetId, CreatedAt, UpdatedAt)
                VALUES ($id, $workspaceId, $kind, $name, $iconKey, $realTargetId, $createdAt, $updatedAt);
                """, cancellationToken,
                ("$id", node.Id), ("$workspaceId", state.Id), ("$kind", (int)node.Kind), ("$name", node.Name),
                ("$iconKey", node.IconKey), ("$realTargetId", node.RealTargetId), ("$createdAt", node.CreatedAt), ("$updatedAt", node.UpdatedAt));
        }

        foreach (var entry in state.Entries)
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO VirtualEntries (Id, WorkspaceId, ParentContainerId, ChildNodeId, SortKey, CreatedAt)
                VALUES ($id, $workspaceId, $parentContainerId, $childNodeId, $sortKey, $createdAt);
                """, cancellationToken,
                ("$id", entry.Id), ("$workspaceId", state.Id), ("$parentContainerId", entry.ParentContainerId),
                ("$childNodeId", entry.ChildNodeId), ("$sortKey", entry.SortKey), ("$createdAt", entry.CreatedAt));
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<VirtualWorkspace?> LoadAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        var workspace = await ReadWorkspaceAsync(connection, workspaceId, cancellationToken);

        if (workspace is null)
        {
            return null;
        }

        var targets = await ReadTargetsAsync(connection, workspaceId, cancellationToken);
        var nodes = await ReadNodesAsync(connection, workspaceId, cancellationToken);
        var entries = await ReadEntriesAsync(connection, workspaceId, cancellationToken);

        return VirtualWorkspace.FromState(new VirtualWorkspaceState(
            workspace.Value.Id,
            workspace.Value.Name,
            workspace.Value.RootNodeId,
            workspace.Value.CreatedAt,
            workspace.Value.UpdatedAt,
            targets,
            nodes,
            entries));
    }

    public async Task<IReadOnlyList<WorkspaceHeader>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name FROM Workspaces ORDER BY CreatedAt;";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var results = new List<WorkspaceHeader>();

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new WorkspaceHeader(Guid.Parse(reader.GetString(0)), reader.GetString(1)));
        }

        return results;
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(new SqliteConnectionStringBuilder(_connectionString).DataSource);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await InitializeAsync(connection, cancellationToken);
        return connection;
    }

    private static async Task InitializeAsync(SqliteConnection connection, CancellationToken cancellationToken) =>
        await ExecuteAsync(connection, null, """
            CREATE TABLE IF NOT EXISTS Workspaces (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                RootNodeId TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS RealTargets (
                Id TEXT PRIMARY KEY,
                WorkspaceId TEXT NOT NULL,
                CanonicalPath TEXT NOT NULL,
                Kind INTEGER NOT NULL,
                UNIQUE (WorkspaceId, CanonicalPath),
                FOREIGN KEY (WorkspaceId) REFERENCES Workspaces(Id) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS VirtualNodes (
                Id TEXT PRIMARY KEY,
                WorkspaceId TEXT NOT NULL,
                Kind INTEGER NOT NULL,
                Name TEXT NOT NULL,
                IconKey TEXT NULL,
                RealTargetId TEXT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                FOREIGN KEY (WorkspaceId) REFERENCES Workspaces(Id) ON DELETE CASCADE,
                FOREIGN KEY (RealTargetId) REFERENCES RealTargets(Id)
            );
            CREATE TABLE IF NOT EXISTS VirtualEntries (
                Id TEXT PRIMARY KEY,
                WorkspaceId TEXT NOT NULL,
                ParentContainerId TEXT NOT NULL,
                ChildNodeId TEXT NOT NULL,
                SortKey INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL,
                FOREIGN KEY (WorkspaceId) REFERENCES Workspaces(Id) ON DELETE CASCADE,
                FOREIGN KEY (ParentContainerId) REFERENCES VirtualNodes(Id),
                FOREIGN KEY (ChildNodeId) REFERENCES VirtualNodes(Id)
            );
            CREATE INDEX IF NOT EXISTS IX_VirtualEntries_Parent ON VirtualEntries (ParentContainerId, SortKey);
            """, cancellationToken);

    private static async Task<(Guid Id, string Name, Guid RootNodeId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)?> ReadWorkspaceAsync(
        SqliteConnection connection,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name, RootNodeId, CreatedAt, UpdatedAt FROM Workspaces WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", workspaceId.ToString());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return (
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            Guid.Parse(reader.GetString(2)),
            DateTimeOffset.Parse(reader.GetString(3)),
            DateTimeOffset.Parse(reader.GetString(4)));
    }

    private static async Task<IReadOnlyList<RealTarget>> ReadTargetsAsync(SqliteConnection connection, Guid workspaceId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, CanonicalPath, Kind FROM RealTargets WHERE WorkspaceId = $workspaceId;";
        command.Parameters.AddWithValue("$workspaceId", workspaceId.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var results = new List<RealTarget>();

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new RealTarget(Guid.Parse(reader.GetString(0)), reader.GetString(1), (RealTargetKind)reader.GetInt32(2)));
        }

        return results;
    }

    private static async Task<IReadOnlyList<VirtualNodeState>> ReadNodesAsync(SqliteConnection connection, Guid workspaceId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Kind, Name, IconKey, RealTargetId, CreatedAt, UpdatedAt FROM VirtualNodes WHERE WorkspaceId = $workspaceId;";
        command.Parameters.AddWithValue("$workspaceId", workspaceId.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var results = new List<VirtualNodeState>();

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new VirtualNodeState(
                Guid.Parse(reader.GetString(0)),
                (NodeKind)reader.GetInt32(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : Guid.Parse(reader.GetString(4)),
                DateTimeOffset.Parse(reader.GetString(5)),
                DateTimeOffset.Parse(reader.GetString(6))));
        }

        return results;
    }

    private static async Task<IReadOnlyList<VirtualEntry>> ReadEntriesAsync(SqliteConnection connection, Guid workspaceId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, ParentContainerId, ChildNodeId, SortKey, CreatedAt FROM VirtualEntries WHERE WorkspaceId = $workspaceId ORDER BY SortKey;";
        command.Parameters.AddWithValue("$workspaceId", workspaceId.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var results = new List<VirtualEntry>();

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new VirtualEntry(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                Guid.Parse(reader.GetString(2)),
                reader.GetInt64(3),
                DateTimeOffset.Parse(reader.GetString(4))));
        }

        return results;
    }

    private static async Task ExecuteAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value switch
            {
                null => DBNull.Value,
                Guid guid => guid.ToString(),
                DateTimeOffset timestamp => timestamp.ToString("O"),
                _ => value
            });
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
