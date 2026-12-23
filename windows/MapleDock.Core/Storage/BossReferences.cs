using MapleDock.Core.Bosses;

namespace MapleDock.Core.Storage;

public sealed partial class SnapshotStore
{
    private const string BossReferenceTable = """
        CREATE TABLE IF NOT EXISTS boss_reference (
            ocid TEXT NOT NULL, doping TEXT NOT NULL,
            name TEXT NOT NULL, difficulty TEXT NOT NULL, minutes REAL NOT NULL,
            level INTEGER NOT NULL, ignore_defence REAL NOT NULL, arcane INTEGER NOT NULL, authentic INTEGER NOT NULL, power INTEGER NOT NULL,
            stat_fetched_at REAL NOT NULL,
            PRIMARY KEY (ocid, doping)
        )
        """;

    public Task<IReadOnlyList<BossReference>> BossReferencesAsync(string ocid) => Run<IReadOnlyList<BossReference>>(() => database.Rows(
        "SELECT doping, name, difficulty, minutes, level, ignore_defence, arcane, authentic, power, stat_fetched_at FROM boss_reference WHERE ocid = $ocid",
        row => new BossReference(
            Enum.Parse<DopingKind>(row.GetString(0)), row.GetString(1), row.GetString(2), row.GetDouble(3),
            new CombatState(row.GetInt32(4), row.GetDouble(5), row.GetInt32(6), row.GetInt32(7), row.GetInt64(8)),
            DateTimeOffset.FromUnixTimeMilliseconds((long)(row.GetDouble(9) * 1000))),
        ("$ocid", ocid)));

    public Task SaveBossReferenceAsync(BossReference reference, string ocid) => Run(() => database.Execute(
        """
        INSERT OR REPLACE INTO boss_reference (ocid, doping, name, difficulty, minutes, level, ignore_defence, arcane, authentic, power, stat_fetched_at)
        VALUES ($ocid, $doping, $name, $difficulty, $minutes, $level, $ignore, $arcane, $authentic, $power, $statFetchedAt)
        """,
        ("$ocid", ocid), ("$doping", reference.Doping.ToString()), ("$name", reference.Name), ("$difficulty", reference.Difficulty),
        ("$minutes", reference.Minutes), ("$level", reference.State.Level), ("$ignore", reference.State.IgnoreDefence),
        ("$arcane", reference.State.Arcane), ("$authentic", reference.State.Authentic), ("$power", reference.State.Power),
        ("$statFetchedAt", reference.StatFetchedAt.ToUnixTimeMilliseconds() / 1000d)));

    public Task DeleteBossReferenceAsync(DopingKind doping, string ocid) => Run(() => database.Execute(
        "DELETE FROM boss_reference WHERE ocid = $ocid AND doping = $doping", ("$ocid", ocid), ("$doping", doping.ToString())));
}
