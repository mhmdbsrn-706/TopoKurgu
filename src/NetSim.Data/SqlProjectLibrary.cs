using System.Data;
using Microsoft.Data.SqlClient;
using NetSim.Core.Models;
using NetSim.Data.Serialization;

namespace NetSim.Data;

public sealed record ProjectVersion(Guid Id, string Name, DateTime SavedLocal, int DeviceCount);

/// <summary>Yerel, eklemeli proje kitaplığı. Bir örnek, tek bir kitaplık penceresine aittir.</summary>
public sealed class SqlProjectLibrary : IDisposable
{
    private const string Database = "NetSimStudioDb";
    private readonly bool _temporary;
    private readonly SqlConnection _connection;
    private readonly string _table;
    private bool _ready;

    public SqlProjectLibrary() : this(false) { }

    internal SqlProjectLibrary(bool temporary, string instance = "SQLEXPRESS")
    {
        _temporary = temporary;
        _table = temporary ? "#NetSimProjectVersions" : "dbo.NetSimProjectVersions";
        _connection = new SqlConnection(new SqlConnectionStringBuilder
        {
            DataSource = $@"lpc:.\{instance}",
            InitialCatalog = temporary ? "tempdb" : "master",
            IntegratedSecurity = true,
            TrustServerCertificate = true, // lpc yalnızca bu makinede paylaşımlı bellek kullanır.
            ApplicationName = "TopoKurgu",
            ConnectTimeout = 5,
            ConnectRetryCount = 0
        }.ConnectionString);
    }

    private SqlCommand Command(string sql) => new(sql, _connection) { CommandTimeout = 15 };

    private async Task<bool> PrepareAsync(bool create, CancellationToken token)
    {
        if (_ready) return true;
        if (_connection.State != ConnectionState.Open) await _connection.OpenAsync(token);
        if (!_temporary)
        {
            using var check = Command("SELECT DB_ID(N'NetSimStudioDb')");
            if (await check.ExecuteScalarAsync(token) is DBNull)
            {
                if (!create) return false;
                using var init = Command("CREATE DATABASE [NetSimStudioDb]");
                await init.ExecuteNonQueryAsync(token);
            }
            await _connection.ChangeDatabaseAsync(Database, token);
        }

        if (!create)
        {
            using var exists = Command($"SELECT OBJECT_ID(N'{(_temporary ? "tempdb.." : "")}{_table}', N'U')");
            if (await exists.ExecuteScalarAsync(token) is DBNull) return false;
        }
        else
        {
            using var init = Command($"""
                IF OBJECT_ID(N'{(_temporary ? "tempdb.." : "")}{_table}', N'U') IS NULL
                    CREATE TABLE {_table} (
                        Id uniqueidentifier PRIMARY KEY,
                        ProjectId uniqueidentifier NOT NULL,
                        ProjectName nvarchar(max) NOT NULL,
                        SavedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        DeviceCount int NOT NULL,
                        ProjectJson nvarchar(max) NOT NULL
                    )
                """);
            await init.ExecuteNonQueryAsync(token);
        }
        return _ready = true;
    }

    public async Task<Guid> SaveAsync(Project project, CancellationToken token = default)
    {
        var json = NsimJsonSerializer.Serialize(project);
        var id = Guid.NewGuid();
        using var command = Command($"""
            INSERT INTO {_table} (Id, ProjectId, ProjectName, DeviceCount, ProjectJson)
            VALUES (@id, @project, @name, @count, @json)
            """);
        command.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
        command.Parameters.Add("@project", SqlDbType.UniqueIdentifier).Value = project.ProjectId;
        command.Parameters.Add("@name", SqlDbType.NVarChar, -1).Value = project.ProjectName;
        command.Parameters.Add("@count", SqlDbType.Int).Value = project.Devices.Count;
        command.Parameters.Add("@json", SqlDbType.NVarChar, -1).Value = json;
        await PrepareAsync(true, token);
        await command.ExecuteNonQueryAsync(token);
        return id;
    }

    public async Task<List<ProjectVersion>> ListAsync(CancellationToken token = default)
    {
        if (!await PrepareAsync(false, token)) return [];
        using var command = Command($"SELECT Id, ProjectName, SavedUtc, DeviceCount FROM {_table} ORDER BY SavedUtc DESC, Id");
        using var reader = await command.ExecuteReaderAsync(token);
        var result = new List<ProjectVersion>();
        while (await reader.ReadAsync(token))
            result.Add(new(reader.GetGuid(0), reader.GetString(1),
                DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc).ToLocalTime(), reader.GetInt32(3)));
        return result;
    }

    public async Task<Project> LoadAsync(Guid id, CancellationToken token = default)
    {
        if (!await PrepareAsync(false, token)) throw new InvalidDataException("Kitaplık boş.");
        using var command = Command($"SELECT ProjectJson FROM {_table} WHERE Id = @id");
        command.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
        var json = await command.ExecuteScalarAsync(token) as string ?? throw new InvalidDataException("Proje sürümü bulunamadı.");
        var project = NsimJsonSerializer.Deserialize(json);
        project.LoadedVersion = id;
        return project;
    }

    public void Dispose() => _connection.Dispose();
}
