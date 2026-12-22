using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>강화 이력을 받지 않은 날.</summary>
public sealed class EnhancementPlan
{
    internal EnhancementPlan(IReadOnlyList<(EnhancementKind Kind, GameDate Date)> items) => Items = items;

    internal IReadOnlyList<(EnhancementKind Kind, GameDate Date)> Items { get; }

    /// <summary>적어도 드는 호출 횟수. 하루에 1,000건이 넘으면 더 든다.</summary>
    public int CallCount => Items.Count;
}

/// <summary>기간 안에 강화한 결과를 센 것.</summary>
/// <param name="Starforce">높은 단계부터.</param>
/// <param name="ScrollTries">주문서나 특수 재화로 올린 횟수. 스타포스 표에는 들어가지 않는다.</param>
/// <param name="Potential">많이 쓴 것부터.</param>
public sealed record EnhancementStatistics(
    IReadOnlyList<StarforceCount> Starforce, int ScrollTries, IReadOnlyList<PotentialCount> Potential);

/// <param name="Star">시도하기 전의 스타포스.</param>
public sealed record StarforceCount(int Star, int Tries, int Successes, int Destroyed);

/// <param name="Source">큐브나 재설정의 종류.</param>
public sealed record PotentialCount(string Source, int Tries, int GradeUps);

public sealed partial class SnapshotStore
{
    // enhancement_page 는 받은 원본이다. 하루를 다 받아야 넣으므로 0번 장이 있으면 그날은 끝난 것이다.
    // 색인에는 셀 때 쓰는 값을 모두 넣어, 표를 읽지 않고 기간을 센다.
    private const string EnhancementTables = """
        CREATE TABLE IF NOT EXISTS enhancement_page (
            kind TEXT NOT NULL, date TEXT NOT NULL, page INTEGER NOT NULL, body BLOB NOT NULL,
            PRIMARY KEY (kind, date, page)
        );
        CREATE TABLE IF NOT EXISTS starforce_try (
            id TEXT NOT NULL PRIMARY KEY, date TEXT NOT NULL, character TEXT NOT NULL,
            before INTEGER NOT NULL, after INTEGER NOT NULL, destroyed INTEGER NOT NULL, scroll TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS potential_try (
            kind TEXT NOT NULL, id TEXT NOT NULL, date TEXT NOT NULL, character TEXT NOT NULL,
            source TEXT NOT NULL, grade_up INTEGER NOT NULL,
            PRIMARY KEY (kind, id)
        );
        CREATE INDEX IF NOT EXISTS starforce_by_date ON starforce_try (date, character, scroll, before, after, destroyed);
        CREATE INDEX IF NOT EXISTS starforce_by_character ON starforce_try (character);
        CREATE INDEX IF NOT EXISTS potential_by_date ON potential_try (date, character, source, grade_up);
        CREATE INDEX IF NOT EXISTS potential_by_character ON potential_try (character)
        """;

    public Task<EnhancementPlan> EnhancementPlanAsync(GameDate first, GameDate last) => Run(() =>
    {
        var saved = database.Rows(
            "SELECT kind, date FROM enhancement_page WHERE page = 0", row => (row.GetString(0), row.GetString(1))).ToHashSet();
        var items = new List<(EnhancementKind, GameDate)>();
        for (var day = last; day >= first; day = day.AddDays(-1))
        {
            items.AddRange(EnhancementKinds.All.Where(kind => !saved.Contains((kind.Name(), day.ToString()))).Select(kind => (kind, day)));
        }
        return new EnhancementPlan(items);
    });

    /// <summary>강화한 적이 있는 캐릭터 이름.</summary>
    public Task<List<string>> EnhancedCharactersAsync() => Run(() => database.Rows(
        "SELECT character FROM starforce_try UNION SELECT character FROM potential_try ORDER BY 1", row => row.GetString(0)));

    /// <param name="character">null 이면 계정 전체를 센다.</param>
    public Task<EnhancementStatistics> EnhancementStatisticsAsync(GameDate first, GameDate last, string? character = null) => Run(() =>
    {
        // `+` 를 붙여 캐릭터 색인 대신 날짜 색인을 쓰게 한다. 캐릭터로 찾으면 모든 기간의 줄을 읽는다.
        var scope = "date BETWEEN $first AND $last" + (character is null ? "" : " AND +character = $character");
        List<(string, object?)> scoped = [("$first", first.ToString()), ("$last", last.ToString())];
        if (character is not null) scoped.Add(("$character", character));
        (string, object?)[] values = [.. scoped];
        return new EnhancementStatistics(
            database.Rows(
                $"""
                SELECT before, COUNT(*), SUM(after > before), SUM(destroyed) FROM starforce_try
                WHERE {scope} AND scroll = '' GROUP BY before ORDER BY before DESC
                """,
                row => new StarforceCount(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3)),
                values),
            database.FirstRow($"SELECT COUNT(*) FROM starforce_try WHERE {scope} AND scroll <> ''", row => row.GetInt32(0), values),
            database.Rows(
                $"SELECT source, COUNT(*), SUM(grade_up) FROM potential_try WHERE {scope} GROUP BY source ORDER BY 2 DESC, source",
                row => new PotentialCount(row.GetString(0), row.GetInt32(1), row.GetInt32(2)),
                values));
    });

    internal Task SaveEnhancementsAsync(IReadOnlyList<(byte[] Body, EnhancementPage Page)> pages, EnhancementKind kind, GameDate date) =>
        Run(() => database.InTransaction(() =>
        {
            var day = date.ToString();
            foreach (var (index, (body, page)) in pages.Index())
            {
                database.Execute(
                    "INSERT OR REPLACE INTO enhancement_page (kind, date, page, body) VALUES ($kind, $date, $page, $body)",
                    ("$kind", kind.Name()), ("$date", day), ("$page", index), ("$body", Compress(body)));
                // 다음 장이 다른 날로 넘어갈 수 있어, 물어본 날의 것만 센다.
                foreach (var item in page.Starforce.Where(item => item.Date == day)) Insert(item);
                foreach (var item in page.Potential.Where(item => item.Date == day)) Insert(item, kind);
            }
        }));

    private void Insert(StarforceTry item) => database.Execute(
        """
        INSERT OR REPLACE INTO starforce_try (id, date, character, before, after, destroyed, scroll)
        VALUES ($id, $date, $character, $before, $after, $destroyed, $scroll)
        """,
        ("$id", item.Id), ("$date", item.Date), ("$character", item.Character), ("$before", item.Before),
        ("$after", item.After), ("$destroyed", item.IsDestroyed), ("$scroll", item.Scroll ?? ""));

    private void Insert(PotentialTry item, EnhancementKind kind) => database.Execute(
        """
        INSERT OR REPLACE INTO potential_try (kind, id, date, character, source, grade_up)
        VALUES ($kind, $id, $date, $character, $source, $grade_up)
        """,
        ("$kind", kind.Name()), ("$id", item.Id), ("$date", item.Date), ("$character", item.Character),
        ("$source", item.Source), ("$grade_up", item.IsGradeUp));
}
