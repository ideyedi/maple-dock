using Microsoft.Data.Sqlite;

namespace MapleDock.Core.Storage;

/// <summary>SQLite 를 필요한 만큼만 감싼다. 한 번에 한 스레드에서만 쓴다.</summary>
internal sealed class SqliteDatabase : IDisposable
{
    private readonly SqliteConnection connection;

    public SqliteDatabase(string path)
    {
        // 연결을 모아 두면 닫은 뒤에도 파일을 붙잡고 있어 끈다.
        connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            connection.Open();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public void Dispose() => connection.Dispose();

    public void Execute(string sql, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql, values);
        command.ExecuteNonQuery();
    }

    public List<T> Rows<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(read(reader));
        return rows;
    }

    /// <summary>첫 줄만 읽는다. 결과가 없으면 기본값.</summary>
    public T? FirstRow<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        return reader.Read() ? read(reader) : default;
    }

    public void InTransaction(Action body)
    {
        using var transaction = connection.BeginTransaction();
        body();
        transaction.Commit();
    }

    private SqliteCommand Command(string sql, (string Name, object? Value)[] values)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }
}

internal static class SqliteReading
{
    public static byte[] Blob(this SqliteDataReader row, int column) => row.GetFieldValue<byte[]>(column);

    public static T? Optional<T>(this SqliteDataReader row, int column) where T : struct =>
        row.IsDBNull(column) ? null : row.GetFieldValue<T>(column);
}
