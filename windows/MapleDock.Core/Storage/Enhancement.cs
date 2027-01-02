using MapleDock.Core.Models;
using Microsoft.Data.Sqlite;

namespace MapleDock.Core.Storage;

/// <summary>기간에서 강화 이력을 받지 않은 날. 받는 중에 키가 바뀌어도 다른 계정으로 저장하지 않게 계정을 함께 들고 다닌다.</summary>
public sealed class EnhancementPlan
{
    private readonly int dayCount;
    private readonly ILookup<GameDate, EnhancementKind> missing;

    internal EnhancementPlan(AccountId account, int dayCount, IReadOnlyList<(EnhancementKind Kind, GameDate Date)> items)
    {
        (Account, this.dayCount, Items) = (account, dayCount, items);
        missing = items.ToLookup(item => item.Date, item => item.Kind);
    }

    public AccountId Account { get; }

    internal IReadOnlyList<(EnhancementKind Kind, GameDate Date)> Items { get; }

    /// <summary>적어도 드는 호출 횟수. 하루에 1,000건이 넘으면 더 든다.</summary>
    public int CallCount => Items.Count;

    /// <summary>호출 가운데 맨 뒤에 받는 소울 잠재능력의 몫. 하루에 한 건이다.</summary>
    public int SoulCalls => missing.Count(day => day.Contains(EnhancementKind.SoulPotential));

    /// <summary>스타포스, 큐브, 재설정을 모두 받은 날 수. 소울 잠재능력은 고른 사람만 받아 여기서 세지 않는다.</summary>
    public int ReceivedDays => dayCount - UnreceivedDays;

    public int UnreceivedDays => missing.Count(day => !IsReceived(day.Key));

    /// <summary>"90일 중 7일 받음". 다 받았으면 "90일 중" 이다.</summary>
    public string PeriodText
    {
        get
        {
            // 소울 잠재능력을 고르지 않았으면 빠진 것으로 오지 않아 모두 받은 것으로 센다. 그때는 적지 않는다.
            var soulDays = dayCount - missing.Count(day => day.Contains(EnhancementKind.SoulPotential));
            return $"{dayCount}일 중{(UnreceivedDays > 0 ? $" {ReceivedDays}일 받음" : "")}{(soulDays < dayCount && soulDays != ReceivedDays ? $" · 소울 잠재능력은 {soulDays}일 받음" : "")}";
        }
    }

    public bool IsReceived(GameDate date) => !missing[date].Intersect(EnhancementKinds.Always).Any();

    /// <summary>그날 받지 않은 것. 다 받았으면 null.</summary>
    public string? MissingText(GameDate date) => missing[date].Intersect(EnhancementKinds.Always).Count() switch
    {
        0 => missing[date].Any() ? "소울 잠재능력은 받지 않음" : null,
        var count => count < EnhancementKinds.Always.Length ? "일부만 받음" : "받지 않음",
    };
}

/// <summary>기간 안에 강화한 결과를 센 것.</summary>
/// <param name="Starforce">높은 단계부터.</param>
/// <param name="ScrollTries">주문서나 특수 재화로 올린 횟수. 스타포스 표에는 들어가지 않는다.</param>
/// <param name="Potential">많이 쓴 것부터.</param>
/// <param name="UnknownResults">소울 잠재능력에서 뜻을 몰라 등급 상승으로 세지 않은 결과. 많이 온 것부터.</param>
public sealed record EnhancementStatistics(
    IReadOnlyList<StarforceCount> Starforce, int ScrollTries, IReadOnlyList<PotentialCount> Potential, IReadOnlyList<ResultCount> UnknownResults)
{
    /// <summary>소울 잠재능력의 이력도 받을지 고르는 칸.</summary>
    public const string SoulChoice = "소울 잠재능력 재설정도 받기 (하루에 1건 더)";

    /// <summary>뒤에 받은 글과 횟수를 잇는다.</summary>
    public const string UnknownNote = "소울 잠재능력 재설정에서 뜻을 모르는 결과는 등급 상승으로 세지 않았습니다. 받은 글:";

    /// <summary>모르는 결과가 없으면 null.</summary>
    public string? UnknownText => UnknownResults.Count > 0
        ? $"{UnknownNote} {string.Join(", ", UnknownResults.Select(item => $"{item.Result} {item.Tries}회"))}"
        : null;
}

/// <param name="Star">시도하기 전의 스타포스.</param>
/// <param name="UsualSuccesses">공개된 확률로 같은 횟수를 했을 때의 성공. 확률을 모르는 시도가 섞였으면 null.</param>
/// <param name="UsualDestroyed">공개된 확률로 같은 횟수를 했을 때의 파괴.</param>
public sealed record StarforceCount(
    int Star, int Tries, int Successes, int Destroyed, UsualRange? UsualSuccesses = null, UsualRange? UsualDestroyed = null);

/// <param name="Source">큐브나 재설정의 종류.</param>
/// <param name="Grade">쓰기 전의 등급. 모르면 빈 글자.</param>
/// <param name="CanRise">이 등급에서 더 오를 수 있는지. 등급을 모르면 올랐는지도 알 수 없어 거짓이다.</param>
/// <param name="Usual">공개된 확률로 같은 횟수를 했을 때의 등급 상승. 확률을 모르는 시도가 섞였으면 null.</param>
public sealed record PotentialCount(string Source, string Grade, bool IsMiracle, bool CanRise, int Tries, int GradeUps, UsualRange? Usual = null)
{
    public string Name => IsMiracle ? $"{Source} · 미라클 타임" : Source;
}

/// <param name="Result">응답에 적힌 그대로.</param>
public sealed record ResultCount(string Result, int Tries);

/// <summary>기간 안의 강화를 캐릭터와 날짜로 나눈 것.</summary>
/// <param name="Characters">많이 강화한 캐릭터부터. 캐릭터를 골라 보아도 계정 전체를 준다.</param>
/// <param name="Days">강화한 날만, 날짜순.</param>
public sealed record EnhancementBreakdown(IReadOnlyList<CharacterEnhancement> Characters, IReadOnlyList<DailyEnhancement> Days);

/// <param name="StarforceTries">주문서로 올린 것은 뺀다.</param>
public sealed record CharacterEnhancement(string Character, int StarforceTries, int Destroyed, int PotentialTries);

public sealed record DailyEnhancement(GameDate Date, int StarforceTries, int PotentialTries);

/// <summary>큐브나 재설정을 쓴 장비. 캐릭터, 장비 이름, 잠재능력의 종류마다 하나다.</summary>
/// <param name="Grade">마지막 이력의 등급. 모르면 빈 글자.</param>
/// <param name="Stack">소울을 재설정한 무기에 쌓인 횟수. 나머지는 월드에 쌓여 <see cref="GuaranteeStack"/> 에 있다. 쌓인 것이 없으면 null.</param>
/// <param name="Tries">기간 안의 횟수.</param>
/// <param name="LastUsed">기간 안에서 마지막으로 쓴 날.</param>
public sealed record GearEnhancement(
    string Item, string Character, bool IsAdditional, string Grade, int? Stack, int Tries, GameDate LastUsed, bool IsSoul = false)
{
    public const string Note = "이름이 같은 장비는 가를 수 없습니다.";

    /// <summary>누구의 어느 잠재능력인지.</summary>
    public string Owner => $"{Character} · {(IsSoul ? "소울" : IsAdditional ? "에디셔널" : "잠재")}";
}

/// <summary>스타포스를 올린 장비. 캐릭터와 장비 이름마다 하나고, 주문서로 올린 것은 뺀다.</summary>
/// <param name="LastStar">마지막 시도 뒤의 스타포스.</param>
/// <param name="Stars">처음 시도하기 전과 마지막 시도 뒤의 스타포스. 주문서로 올린 것도 본다. 앞 시도의 끝과 다음 시도의 시작이 다르면 이름이 같은 다른 장비이거나 이력에 없는 일이 있었던 것이라 null 이다.</param>
public sealed record StarforceGear(string Item, string Character, int Tries, int Destroyed, int LastStar, GameDate LastUsed, (int First, int Last)? Stars = null)
{
    /// <summary>17성 → 22성</summary>
    public string? StarsText => Stars is not var (first, last) ? null : first == last ? $"{last}성 그대로" : $"{first}성 → {last}성";
}

/// <summary>등급 상승 보장에 쌓은 횟수. 재설정의 종류와 등급마다 월드의 캐릭터가 함께 쌓는다.</summary>
/// <param name="Place">월드. 캐릭터의 월드를 모르면 그 캐릭터의 이름.</param>
/// <param name="Stack">기간 안의 마지막 이력에 적힌 횟수.</param>
/// <param name="Guarantee">보장하는 횟수. 모르면 null.</param>
public sealed record GuaranteeStack(string Place, string Source, string Grade, int Stack, int? Guarantee, GameDate LastUsed)
{
    public const string Note = "같은 월드의 캐릭터가 함께 쌓습니다. 받지 않은 날에 더 썼으면 다를 수 있습니다. 보장은 넥슨이 공개한 횟수입니다.";
}

public sealed partial class SnapshotStore
{
    private static readonly string Soul = EnhancementKind.SoulPotential.Name();

    // enhancement_page 는 받은 원본이다. 하루를 다 받아야 넣으므로 0번 장이 있으면 그날은 끝난 것이다.
    private const string EnhancementTables = """
        CREATE TABLE IF NOT EXISTS enhancement_page (
            account TEXT NOT NULL, kind TEXT NOT NULL, date TEXT NOT NULL, page INTEGER NOT NULL, body BLOB NOT NULL,
            PRIMARY KEY (account, kind, date, page)
        );
        CREATE TABLE IF NOT EXISTS starforce_try (
            account TEXT NOT NULL, id TEXT NOT NULL, date TEXT NOT NULL, character TEXT NOT NULL,
            before INTEGER NOT NULL, after INTEGER NOT NULL, destroyed INTEGER NOT NULL, scroll TEXT NOT NULL,
            item TEXT, destroy_cut INTEGER, odds INTEGER,
            PRIMARY KEY (account, id)
        );
        CREATE TABLE IF NOT EXISTS potential_try (
            account TEXT NOT NULL, kind TEXT NOT NULL, id TEXT NOT NULL, date TEXT NOT NULL, character TEXT NOT NULL,
            source TEXT NOT NULL, grade_up INTEGER NOT NULL,
            time TEXT, item TEXT, additional INTEGER, grade TEXT, stack INTEGER, grade_before TEXT, odds INTEGER,
            PRIMARY KEY (account, kind, id)
        );
        CREATE INDEX IF NOT EXISTS starforce_by_character ON starforce_try (account, character);
        CREATE INDEX IF NOT EXISTS potential_by_character ON potential_try (account, character)
        """;

    /// <summary>뒤에 더한 열. 옛 파일에는 없어 요약을 다시 만들 때 더한다.</summary>
    private static readonly (string Table, string Column, string Type)[] AddedTryColumns =
    [
        ("starforce_try", "item", "TEXT"), ("starforce_try", "destroy_cut", "INTEGER"), ("starforce_try", "odds", "INTEGER"),
        ("potential_try", "time", "TEXT"), ("potential_try", "item", "TEXT"), ("potential_try", "additional", "INTEGER"), ("potential_try", "grade", "TEXT"),
        ("potential_try", "stack", "INTEGER"), ("potential_try", "grade_before", "TEXT"), ("potential_try", "odds", "INTEGER"),
    ];

    // 셀 때 쓰는 값을 모두 넣어, 표를 읽지 않고 기간을 센다. 더한 열이 들어 있어 열보다 나중에 만든다.
    // 이미 있는 색인에는 열을 더할 수 없어 이름을 바꿨고, 옛 이름의 것은 지운다.
    private const string TryIndexes = """
        DROP INDEX IF EXISTS starforce_by_date;
        DROP INDEX IF EXISTS potential_by_date;
        CREATE INDEX IF NOT EXISTS starforce_by_day ON starforce_try (account, date, character, scroll, before, destroy_cut, odds, after, destroyed);
        CREATE INDEX IF NOT EXISTS potential_by_day ON potential_try (account, date, character, source, grade_before, additional, odds, grade_up)
        """;

    /// <param name="includesSoul">소울 잠재능력도 받는다. 본 적이 없는 응답이라, 거기서 멈춰도 나머지는 다 받도록 맨 뒤에 둔다.</param>
    public Task<EnhancementPlan> EnhancementPlanAsync(AccountId account, GameDate first, GameDate last, bool includesSoul = false) => Run(() =>
    {
        var saved = database.Rows(
            "SELECT kind, date FROM enhancement_page WHERE account = $account AND page = 0",
            row => (row.GetString(0), row.GetString(1)),
            ("$account", account.Ouid)).ToHashSet();
        var items = new List<(EnhancementKind, GameDate)>();
        Add(EnhancementKinds.Always);
        if (includesSoul) Add([EnhancementKind.SoulPotential]);
        return new EnhancementPlan(account, Math.Max(last.Date.DayNumber - first.Date.DayNumber + 1, 0), items);

        void Add(EnhancementKind[] kinds)
        {
            for (var day = last; day >= first; day = day.AddDays(-1))
            {
                items.AddRange(kinds.Where(kind => !saved.Contains((kind.Name(), day.ToString()))).Select(kind => (kind, day)));
            }
        }
    });

    /// <summary>강화한 적이 있는 캐릭터 이름. 줄을 모두 읽지 않고 색인에서 다음 이름으로 건너뛴다.</summary>
    public Task<List<string>> EnhancedCharactersAsync(AccountId account) => Run(() => new[] { "starforce_try", "potential_try" }
        .SelectMany(table => database.Rows(
            $"""
            WITH RECURSIVE name(value) AS (
                SELECT MIN(character) FROM {table} WHERE account = $account
                UNION ALL
                SELECT (SELECT MIN(character) FROM {table} WHERE account = $account AND character > value)
                FROM name WHERE value IS NOT NULL
            )
            SELECT value FROM name WHERE value IS NOT NULL
            """,
            row => row.GetString(0),
            ("$account", account.Ouid)))
        .Distinct().Order(StringComparer.Ordinal).ToList());

    /// <param name="character">null 이면 계정 전체를 센다.</param>
    public Task<EnhancementStatistics> EnhancementStatisticsAsync(
        AccountId account, GameDate first, GameDate last, string? character = null) => RunSummarized(Enhancements, account.Ouid, () =>
    {
        // `+` 를 붙여 캐릭터 색인 대신 날짜 색인을 쓰게 한다. 캐릭터로 찾으면 모든 기간의 줄을 읽는다.
        var scope = "account = $account AND date BETWEEN $first AND $last" + (character is null ? "" : " AND +character = $character");
        List<(string, object?)> scoped = [("$account", account.Ouid), ("$first", first.ToString()), ("$last", last.ToString())];
        if (character is not null) scoped.Add(("$character", character));
        (string, object?)[] values = [.. scoped];
        return new EnhancementStatistics(
            CountStarforce(scope, values),
            database.FirstRow($"SELECT COUNT(*) FROM starforce_try WHERE {scope} AND scroll <> ''", row => row.GetInt32(0), values),
            CountPotential(scope, values),
            // 결과는 색인에 없다. 날짜에도 `+` 를 붙여 기본 키로 소울의 줄만 찾는다. 날짜로 찾으면 큐브의 줄까지 표에서 읽는다.
            database.Rows(
                $"SELECT result, COUNT(*) FROM potential_try WHERE kind = '{Soul}' AND {scope.Replace("date", "+date")} AND result IS NOT NULL GROUP BY result ORDER BY 2 DESC, result",
                row => new ResultCount(row.GetString(0), row.GetInt32(1)),
                values));
    });

    // 원본이 풀리지 않아 새 열이 빈 줄은 확률을 모르는 것으로 센다.
    private static TryOdds OddsOf(SqliteDataReader row, int column) => (TryOdds)(row.Optional<int>(column) ?? (int)TryOdds.Unknown);

    private List<StarforceCount> CountStarforce(string scope, (string, object?)[] values)
    {
        // 확률은 날짜와 이벤트마다 달라, 확률이 같은 것끼리 센 뒤 단계로 다시 모은다.
        return
        [
            .. database.Rows(
                $"""
                SELECT before, date, destroy_cut, odds, COUNT(*), SUM(after > before), SUM(destroyed) FROM starforce_try
                WHERE {scope} AND scroll = '' GROUP BY before, date, destroy_cut, odds ORDER BY before DESC
                """,
                row =>
                {
                    var (star, odds) = (row.GetInt32(0), OddsOf(row, 3));
                    var stage = odds == TryOdds.Unknown ? null : OfficialOdds.Current.Stage(star, GameDate.Parse(row.GetString(1))!.Value);
                    var isSure = odds == TryOdds.Sure;
                    return (
                        Star: star, Tries: row.GetInt32(4), Successes: row.GetInt32(5), Destroyed: row.GetInt32(6),
                        Success: isSure && stage is not null ? 1 : stage?.Success / 100,
                        Destruction: isSure && stage is not null ? 0 : stage?.Destroyed / 100 * (100 - row.Optional<int>(2)) / 100);
                },
                values)
            .GroupBy(part => part.Star)
            .Select(stage => new StarforceCount(
                stage.Key, stage.Sum(part => part.Tries), stage.Sum(part => part.Successes), stage.Sum(part => part.Destroyed),
                UsualRange.Of(stage.Select(part => (part.Success, part.Tries))), UsualRange.Of(stage.Select(part => (part.Destruction, part.Tries))))),
        ];
    }

    private List<PotentialCount> CountPotential(string scope, (string, object?)[] values)
    {
        return
        [
            .. database.Rows(
                $"""
                SELECT source, date, grade_before, additional, odds, COUNT(*), SUM(grade_up) FROM potential_try
                WHERE {scope} GROUP BY source, date, grade_before, additional, odds
                """,
                row =>
                {
                    var (source, grade, isAdditional, odds) = (row.GetString(0), row.IsDBNull(2) ? "" : row.GetString(2), row.Optional<bool>(3) ?? false, OddsOf(row, 4));
                    var official = OfficialOdds.Current;
                    return (
                        Source: source, Grade: grade, IsMiracle: odds == TryOdds.Miracle, CanRise: official.CanRise(source, isAdditional, grade),
                        Tries: row.GetInt32(5), GradeUps: row.GetInt32(6),
                        Chance: odds is TryOdds.Unknown or TryOdds.Miracle || official.Rise(source, isAdditional, grade, GameDate.Parse(row.GetString(1))!.Value) is not { } rise
                            ? (double?)null : odds == TryOdds.Sure ? 1 : rise);
                },
                values)
            .GroupBy(part => part.Source)
            .OrderByDescending(source => source.Sum(part => part.Tries)).ThenBy(source => source.Key, StringComparer.Ordinal)
            .SelectMany(source => source
                .GroupBy(part => (part.Grade, part.IsMiracle))
                .OrderByDescending(row => Array.IndexOf(PotentialTry.Grades, row.Key.Grade)).ThenBy(row => row.Key.IsMiracle)
                .Select(row => new PotentialCount(
                    source.Key, row.Key.Grade, row.Key.IsMiracle, row.Any(part => part.CanRise), row.Sum(part => part.Tries), row.Sum(part => part.GradeUps),
                    UsualRange.Of(row.Select(part => (part.Chance, part.Tries)))))),
        ];
    }

    /// <param name="character">null 이 아니면 날짜별 횟수는 그 캐릭터 것만 센다.</param>
    public Task<EnhancementBreakdown> EnhancementBreakdownAsync(
        AccountId account, GameDate first, GameDate last, string? character = null) => RunSummarized(Enhancements, account.Ouid, () =>
    {
        const string period = "account = $account AND date BETWEEN $first AND $last";
        (string, object?)[] values = [("$account", account.Ouid), ("$first", first.ToString()), ("$last", last.ToString())];
        var characters = new Dictionary<string, CharacterEnhancement>();
        foreach (var (name, tries, destroyed) in database.Rows(
            $"SELECT character, COUNT(*), SUM(destroyed) FROM starforce_try WHERE {period} AND scroll = '' GROUP BY character",
            row => (row.GetString(0), row.GetInt32(1), row.GetInt32(2)), values))
        {
            characters[name] = new CharacterEnhancement(name, tries, destroyed, 0);
        }
        foreach (var (name, tries) in database.Rows(
            $"SELECT character, COUNT(*) FROM potential_try WHERE {period} GROUP BY character",
            row => (row.GetString(0), row.GetInt32(1)), values))
        {
            characters[name] = (characters.GetValueOrDefault(name) ?? new CharacterEnhancement(name, 0, 0, 0)) with { PotentialTries = tries };
        }

        var scope = period + (character is null ? "" : " AND +character = $character");
        (string, object?)[] scoped = character is null ? values : [.. values, ("$character", character)];
        var days = new SortedDictionary<string, DailyEnhancement>(StringComparer.Ordinal);
        foreach (var (date, tries) in database.Rows(
            $"SELECT date, COUNT(*) FROM starforce_try WHERE {scope} AND scroll = '' GROUP BY date",
            row => (row.GetString(0), row.GetInt32(1)), scoped))
        {
            if (GameDate.Parse(date) is { } day) days[date] = new DailyEnhancement(day, tries, 0);
        }
        foreach (var (date, tries) in database.Rows(
            $"SELECT date, COUNT(*) FROM potential_try WHERE {scope} GROUP BY date",
            row => (row.GetString(0), row.GetInt32(1)), scoped))
        {
            if (GameDate.Parse(date) is { } day) days[date] = (days.GetValueOrDefault(date) ?? new DailyEnhancement(day, 0, 0)) with { PotentialTries = tries };
        }
        return new EnhancementBreakdown(
            [.. characters.Values.OrderByDescending(item => item.StarforceTries + item.PotentialTries).ThenBy(item => item.Character, StringComparer.Ordinal)],
            [.. days.Values]);
    });

    /// <summary>마지막으로 쓴 것이 가까운 장비부터.</summary>
    /// <param name="character">null 이면 계정 전체.</param>
    public Task<List<GearEnhancement>> GearEnhancementsAsync(
        AccountId account, GameDate first, GameDate last, string? character = null) => RunSummarized(Enhancements, account.Ouid, () =>
    {
        // 3회 재설정은 시각이 같은 세 줄로 오고, 응답에 먼저 적힌 줄이 나중에 쓴 것이다. 그 차례로 넣어 rowid 가 작은 것이 나중이다.
        return database.Rows(
            $"""
            SELECT item, character, additional, grade, stack, date, kind = '{Soul}' FROM potential_try
            WHERE account = $account AND date BETWEEN $first AND $last AND item <> ''{(character is null ? "" : " AND +character = $character")}
            ORDER BY time DESC, rowid
            """,
            row => new GearEnhancement(
                row.GetString(0), row.GetString(1), row.GetBoolean(2), row.GetString(3),
                row.GetBoolean(6) && row.GetInt32(4) is > 0 and var stack ? stack : null, 0, GameDate.Parse(row.GetString(5))!.Value, row.GetBoolean(6)),
            [("$account", account.Ouid), ("$first", first.ToString()), ("$last", last.ToString()),
                .. character is null ? Array.Empty<(string, object?)>() : [("$character", character)]])
            .GroupBy(gear => (gear.Item, gear.Character, gear.IsAdditional, gear.IsSoul))
            .Select(tries => tries.First() with { Tries = tries.Count() })
            .ToList();
    });

    /// <summary>마지막으로 올린 것이 가까운 장비부터.</summary>
    /// <param name="character">null 이면 계정 전체.</param>
    public Task<List<StarforceGear>> StarforceGearAsync(
        AccountId account, GameDate first, GameDate last, string? character = null) => RunSummarized(Enhancements, account.Ouid, () =>
    {
        var newest = database.Rows(
            // 응답은 나중에 한 것부터 오고 그 차례로 넣는다. 같은 날에서는 rowid 가 작은 것이 나중이다.
            $"""
            SELECT item, character, after, destroyed, date, before, scroll <> '' FROM starforce_try
            WHERE account = $account AND date BETWEEN $first AND $last AND item <> ''{(character is null ? "" : " AND +character = $character")}
            ORDER BY date DESC, rowid
            """,
            row => (
                Gear: new StarforceGear(row.GetString(0), row.GetString(1), 0, row.GetInt32(3), row.GetInt32(2), GameDate.Parse(row.GetString(4))!.Value),
                Before: row.GetInt32(5), IsScroll: row.GetBoolean(6)),
            [("$account", account.Ouid), ("$first", first.ToString()), ("$last", last.ToString()),
                .. character is null ? Array.Empty<(string, object?)>() : [("$character", character)]]);
        var histories = newest.ToLookup(item => (item.Gear.Item, item.Gear.Character));
        return newest.Where(item => !item.IsScroll).GroupBy(item => (item.Gear.Item, item.Gear.Character))
            .Select(tries => tries.First().Gear with
            {
                Tries = tries.Count(),
                Destroyed = tries.Sum(item => item.Gear.Destroyed),
                Stars = Connect([.. histories[tries.Key].Select(item => (item.Before, item.Gear.LastStar))]),
            })
            .ToList();

        static (int, int)? Connect(List<(int Before, int After)> newest) =>
            newest.Zip(newest.Skip(1)).All(pair => pair.First.Before == pair.Second.After) ? (newest[^1].Before, newest[0].After) : null;
    });

    /// <summary>마지막으로 쓴 것이 가까운 것부터.</summary>
    /// <param name="character">null 이 아니면 그 캐릭터의 월드에 쌓인 것만. 같은 월드의 다른 캐릭터가 쌓은 것도 든다.</param>
    public Task<List<GuaranteeStack>> GuaranteeStacksAsync(
        AccountId account, GameDate first, GameDate last, string? character = null) => RunSummarized(Enhancements, account.Ouid, () =>
    {
        // 이력에는 월드가 없어 목록의 이름으로 찾는다. 이름이 같은 캐릭터가 둘이면 어느 쪽인지 모른다.
        var worlds = database.Rows("SELECT name, MIN(world) FROM character GROUP BY name HAVING COUNT(*) = 1", row => (row.GetString(0), row.GetString(1)))
            .ToDictionary(item => item.Item1, item => item.Item2);
        var chosen = character is null ? default : Place(character);
        return database.Rows(
            $"""
            SELECT character, source, additional, grade_before, stack, grade_up, date FROM potential_try
            WHERE account = $account AND date BETWEEN $first AND $last AND kind <> '{Soul}' AND grade_before <> ''
            ORDER BY time DESC, rowid
            """,
            row => (
                Place: Place(row.GetString(0)), Source: row.GetString(1), IsAdditional: row.GetBoolean(2), Grade: row.GetString(3),
                Stack: row.GetInt32(4), IsGradeUp: row.GetBoolean(5), Date: GameDate.Parse(row.GetString(6))!.Value),
            ("$account", account.Ouid), ("$first", first.ToString()), ("$last", last.ToString()))
            .Where(use => !use.Source.Contains(OfficialOdds.PulseEnhancer) && (character is null || use.Place == chosen))
            .GroupBy(use => (use.Place, use.Source, use.IsAdditional, use.Grade))
            .Select(uses => uses.First())
            // 오른 뒤에 얼마나 쌓였는지는 이력에 없다. 0 은 보장이 없는 큐브에도 온다.
            .Where(use => !use.IsGradeUp && use.Stack > 0)
            .Select(use => new GuaranteeStack(
                use.Place.Name, use.Source, use.Grade, use.Stack, OfficialOdds.Current.Guarantee(use.Source, use.IsAdditional, use.Grade, use.Date), use.Date))
            .ToList();

        (string Name, bool IsWorld) Place(string name) => worlds.TryGetValue(name, out var world) ? (world, true) : (name, false);
    });

    internal Task SaveEnhancementsAsync(
        IReadOnlyList<(byte[] Body, EnhancementPage Page)> pages, AccountId account, EnhancementKind kind, GameDate date) => Run(() =>
        database.InTransaction(() =>
        {
            var day = date.ToString();
            foreach (var (index, (body, page)) in pages.Index())
            {
                database.Execute(
                    "INSERT OR REPLACE INTO enhancement_page (account, kind, date, page, body) VALUES ($account, $kind, $date, $page, $body)",
                    ("$account", account.Ouid), ("$kind", kind.Name()), ("$date", day), ("$page", index), ("$body", Compress(body)));
                SaveTries(page, account, kind.Name(), day);
            }
        }));

    /// <summary>
    /// 1.0.2 까지는 요약을 읽지 않고 강화 이력만 받으면 요약의 번호를 되돌리지 않고, 장비를 비워 적는다. 그런 줄이 있는 날부터 다시 뽑는다.
    /// </summary>
    private void CountOldTriesAgain() => database.Execute($"""
        INSERT INTO summary_pending
        SELECT '{Enhancements}', account, date(MIN(date), '-1 day')
        FROM (SELECT account, date FROM starforce_try WHERE item IS NULL UNION ALL SELECT account, date FROM potential_try WHERE item IS NULL) GROUP BY account
        ON CONFLICT DO UPDATE SET through = MIN(through, excluded.through)
        """);

    /// <summary>세는 규칙이 바뀌었을 때 저장된 원본에서 다시 뽑는다. 풀리지 않는 원본의 것은 그대로 둔다.</summary>
    private void CountAgain(string ouid, string first, string last)
    {
        foreach (var (name, day, stored) in database.Rows(
            "SELECT kind, date, body FROM enhancement_page WHERE account = $account AND date BETWEEN $first AND $last ORDER BY kind, date, page",
            row => (row.GetString(0), row.GetString(1), row.Blob(2)),
            ("$account", ouid), ("$first", first), ("$last", last)))
        {
            if (TryDecompress(stored) is not { } body || JsonReading.ParseOrDefault(body, EnhancementPage.Read) is not { } page) continue;
            SaveTries(page, AccountId.Parse(ouid)!, name, day);
        }
        // 원본에서도 장비를 알 수 없는 줄이다. 켤 때마다 다시 뽑지 않게 한다.
        foreach (var table in new[] { "starforce_try", "potential_try" })
        {
            database.Execute(
                $"UPDATE {table} SET item = '' WHERE account = $account AND item IS NULL AND date BETWEEN $first AND $last",
                ("$account", ouid), ("$first", first), ("$last", last));
        }
    }

    /// <summary>다음 장이 다른 날로 넘어갈 수 있어, 물어본 날의 것만 센다.</summary>
    private void SaveTries(EnhancementPage page, AccountId account, string kind, string day)
    {
        foreach (var item in page.Starforce.Where(item => item.Date == day)) Insert(item, account);
        foreach (var item in page.Potential.Where(item => item.Date == day)) Insert(item, account, kind);
    }

    private void Insert(StarforceTry item, AccountId account) => database.Execute(
        """
        INSERT OR REPLACE INTO starforce_try (account, id, date, character, before, after, destroyed, scroll, item, destroy_cut, odds)
        VALUES ($account, $id, $date, $character, $before, $after, $destroyed, $scroll, $item, $destroy_cut, $odds)
        """,
        ("$account", account.Ouid), ("$id", item.Id), ("$date", item.Date), ("$character", item.Character),
        ("$before", item.Before), ("$after", item.After), ("$destroyed", item.IsDestroyed), ("$scroll", item.Scroll ?? ""),
        ("$item", item.Item), ("$destroy_cut", item.DestroyCut), ("$odds", (int)item.Odds));

    private void Insert(PotentialTry item, AccountId account, string kind) => database.Execute(
        """
        INSERT OR REPLACE INTO potential_try (account, kind, id, date, character, source, grade_up, time, item, additional, grade_before, grade, stack, odds, result)
        VALUES ($account, $kind, $id, $date, $character, $source, $grade_up, $time, $item, $additional, $grade_before, $grade, $stack, $odds, $result)
        """,
        ("$account", account.Ouid), ("$kind", kind), ("$id", item.Id), ("$date", item.Date),
        ("$character", item.Character), ("$source", item.Source), ("$grade_up", item.IsGradeUp),
        ("$time", item.Time), ("$item", item.Item), ("$additional", item.IsAdditional), ("$grade_before", item.GradeBefore), ("$grade", item.Grade), ("$stack", item.Stack),
        ("$odds", (int)item.Odds), ("$result", item.UnknownResult));
}
