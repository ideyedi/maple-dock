using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>새로고침해 받은 최신 값과 받은 시각.</summary>
public sealed record LatestSnapshot<T>(T Value, DateTimeOffset FetchedAt);

/// <summary>응답 원본을 압축해 보관하고 읽을 때 푼다.</summary>
/// <remarks>
/// 날짜별 기록은 한 번 넣으면 바뀌지 않는다. 최신 값은 덮어쓰며 그날의 기록을 대신하지 않는다.
/// 모든 읽기와 쓰기는 화면 밖 스레드에서 한 번에 하나씩 한다.
/// </remarks>
public sealed partial class SnapshotStore : IDisposable
{
    private readonly Lock gate = new();
    private readonly SqliteDatabase database;
    // 장비처럼 큰 응답은 푸는 데 시간이 걸려, 한 번 푼 최신 값을 들고 있는다.
    private readonly Dictionary<(string Ocid, string Resource), object> decodedLatest = [];
    // 화면은 저장소의 차례를 기다리지 않고 읽는다.
    private readonly ConcurrentDictionary<string, int> recordRevisions = [];

    public SnapshotStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        database = new SqliteDatabase(path);
        try
        {
            // 문장마다 따로 적으면 새 파일을 만들 때 디스크를 열 번 넘게 비운다. 도중에 실패하면 파일은 열기 전 그대로 남는다.
            database.InTransaction(CreateTables);
            ResetOldSummaries();
            CountOldTriesAgain();
        }
        catch
        {
            database.Dispose();
            throw;
        }
    }

    private void CreateTables()
    {
        database.Execute("""
            CREATE TABLE IF NOT EXISTS record (
                ocid TEXT NOT NULL, resource TEXT NOT NULL, date TEXT NOT NULL,
                body BLOB NOT NULL,
                PRIMARY KEY (ocid, resource, date)
            )
            """);
        database.Execute("""
            CREATE TABLE IF NOT EXISTS latest (
                ocid TEXT NOT NULL, resource TEXT NOT NULL,
                body BLOB NOT NULL, fetched_at REAL NOT NULL,
                PRIMARY KEY (ocid, resource)
            )
            """);
        // 받지 못한 날. 최신 값을 덮어쓰면 함께 비워진다.
        AddColumnIfMissing("latest", "failed", "TEXT");
        database.Execute(CharacterTables);
        database.Execute(AbsentTable);
        AddAbsentCheckDate();
        database.Execute(DailyTable);
        database.Execute(EnhancementTables);
        // 소울 잠재능력에서 뜻을 모르는 결과. 앞서 받은 이력에는 없어 다시 뽑지 않는다.
        AddColumnIfMissing("potential_try", "result", "TEXT");
        database.Execute(PendingTable);
        database.Execute(DummyTable);
        database.Execute(PreviousDummyTable);
        database.Execute(SymbolDailyTable);
    }

    public void Dispose()
    {
        lock (gate) database.Dispose();
    }

    /// <summary>그 캐릭터의 날짜별 기록을 쓸 때마다 오른다. 읽은 뒤로 그대로면 다시 읽어도 같은 값이 나온다.</summary>
    public int RecordRevision(string ocid) => recordRevisions.GetValueOrDefault(ocid);

    private void RaiseRecordRevision(string ocid) => recordRevisions.AddOrUpdate(ocid, 1, (_, revision) => revision + 1);

    public Task<LatestSnapshot<T>?> LatestAsync<T>(CharacterResource<T> resource, string ocid) => Run(() => Latest(resource, ocid));

    /// <summary>한 캐릭터의 최신 값 여럿을 한 번에 읽는다. 읽는 사이에 쓰지 못하므로, 먼저 읽은 것이 뒤에 온 새 값을 덮지 않는다.</summary>
    public Task<T> ReadLatestAsync<T>(string ocid, Func<LatestReader, T> read) => Run(() => read(new LatestReader(this, ocid)));

    /// <summary><see cref="ReadLatestAsync"/> 안에서만 쓴다.</summary>
    public readonly struct LatestReader
    {
        private readonly SnapshotStore store;
        private readonly string ocid;

        internal LatestReader(SnapshotStore store, string ocid) => (this.store, this.ocid) = (store, ocid);

        public LatestSnapshot<T>? Latest<T>(CharacterResource<T> resource) => store.Latest(resource, ocid);

        public SavedDummy? Dummy() => store.Dummy(ocid);

        public SymbolDaily SymbolDaily() => store.SymbolDaily(ocid);
    }

    private LatestSnapshot<T>? Latest<T>(CharacterResource<T> resource, string ocid)
    {
        if (decodedLatest.TryGetValue((ocid, resource.Name), out var decoded)) return (LatestSnapshot<T>)decoded;
        var snapshot = database.FirstRow(
            "SELECT body, fetched_at FROM latest WHERE ocid = $ocid AND resource = $resource",
            row => new LatestSnapshot<T>(
                Decode(resource, row.Blob(0)),
                DateTimeOffset.FromUnixTimeMilliseconds((long)(row.GetDouble(1) * 1000))),
            ("$ocid", ocid), ("$resource", resource.Name));
        if (snapshot is not null) decodedLatest[(ocid, resource.Name)] = snapshot;
        return snapshot;
    }

    /// <summary>보여 줄 것이 있는 최신 값이 저장돼 있는가. 풀리지 않는 값은 없는 것으로 본다.</summary>
    internal Task<bool> HasContentAsync<T>(CharacterResource<T> resource, string ocid) => Run(() => database.FirstRow(
        "SELECT body FROM latest WHERE ocid = $ocid AND resource = $resource",
        row =>
        {
            try
            {
                return TryDecompress(row.Blob(0)) is { } body && !resource.IsEmpty(JsonReading.Parse(body, resource.Read));
            }
            catch (JsonException)
            {
                return false;
            }
        },
        ("$ocid", ocid), ("$resource", resource.Name)));

    /// <summary>그날의 기록. 없거나 서버가 값을 비워 보냈거나 저장한 것이 깨졌으면 null.</summary>
    public Task<T?> RecordIfCompleteAsync<T>(CharacterResource<T> resource, string ocid, GameDate date) where T : class => Run(() =>
    {
        try
        {
            return database.FirstRow(
                "SELECT body FROM record WHERE ocid = $ocid AND resource = $resource AND date = $date",
                row => Decode(resource, row.Blob(0)),
                ("$ocid", ocid), ("$resource", resource.Name), ("$date", date.ToString()));
        }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            return null;
        }
    });

    internal Task<DateTimeOffset?> LatestFetchDateAsync<T>(CharacterResource<T> resource, string ocid) => Run(() =>
        database.FirstRow<DateTimeOffset?>(
            "SELECT fetched_at FROM latest WHERE ocid = $ocid AND resource = $resource",
            row => DateTimeOffset.FromUnixTimeMilliseconds((long)(row.GetDouble(0) * 1000)),
            ("$ocid", ocid), ("$resource", resource.Name)));

    internal Task<bool> HasRecordAsync<T>(CharacterResource<T> resource, string ocid, GameDate date) => Run(() =>
        database.FirstRow(
            "SELECT 1 FROM record WHERE ocid = $ocid AND resource = $resource AND date = $date",
            _ => true,
            ("$ocid", ocid), ("$resource", resource.Name), ("$date", date.ToString())));

    internal Task SaveRecordAsync<T>(byte[] body, CharacterResource<T> resource, string ocid, GameDate date) => Run(() =>
    {
        var compressed = Compress(body);
        database.InTransaction(() =>
        {
            database.Execute(
                "INSERT OR IGNORE INTO record (ocid, resource, date, body) VALUES ($ocid, $resource, $date, $body)",
                ("$ocid", ocid), ("$resource", resource.Name), ("$date", date.ToString()), ("$body", compressed));
            UpdateDaily(ocid, date.ToString(), Summarize(body, resource.Name));
        });
        RaiseRecordRevision(ocid);
    });

    internal Task SaveLatestAsync<T>(byte[] body, CharacterResource<T> resource, string ocid, DateTimeOffset fetchedAt) => Run(() =>
    {
        database.Execute(
            "INSERT OR REPLACE INTO latest (ocid, resource, body, fetched_at) VALUES ($ocid, $resource, $body, $fetched_at)",
            ("$ocid", ocid), ("$resource", resource.Name), ("$body", Compress(body)),
            ("$fetched_at", fetchedAt.ToUnixTimeMilliseconds() / 1000.0));
        decodedLatest.Remove((ocid, resource.Name));
        if (resource is CharacterResource<CharacterBasic> basic && resource.Name == CharacterResource.Basic.Name) UpdateListed(ocid, body, basic);
    });

    private void AddColumnIfMissing(string table, string column, string definition)
    {
        if (!HasColumn(table, column)) database.Execute($"ALTER TABLE {table} ADD COLUMN {column} {definition}");
    }

    private bool HasColumn(string table, string column) =>
        database.Rows($"SELECT name FROM pragma_table_info('{table}')", row => row.GetString(0)).Contains(column);

    private Task<T> Run<T>(Func<T> action) => Task.Run(() =>
    {
        lock (gate) return action();
    });

    private Task Run(Action action) => Task.Run(() =>
    {
        lock (gate) action();
    });

    private static T Decode<T>(CharacterResource<T> resource, byte[] stored) => JsonReading.Parse(Decompress(stored), resource.Read);

    // 머리말 없는 deflate.
    private static byte[] Compress(byte[] body)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal)) deflate.Write(body);
        return output.ToArray();
    }

    /// <summary>풀어서 읽을 수 있는 원본만 돌려준다. 잘린 deflate 는 오류 없이 빈 값으로 풀리기도 해 내용까지 본다.</summary>
    private static byte[]? TryDecompress(byte[] stored)
    {
        try
        {
            return Decompress(stored) is var body && JsonReading.IsObject(body) ? body : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static byte[] Decompress(byte[] stored)
    {
        using var deflate = new DeflateStream(new MemoryStream(stored), CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return output.ToArray();
    }
}
