using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

public sealed partial class SnapshotStore
{
    // 설정 파일에 두면 이 값을 모르는 옛 버전이 설정을 저장할 때 지운다.
    private const string SymbolDailyTable = """
        CREATE TABLE IF NOT EXISTS symbol_daily (ocid TEXT NOT NULL PRIMARY KEY, arcane TEXT NOT NULL, authentic TEXT NOT NULL)
        """;

    public Task SaveSymbolDailyAsync(string ocid, SymbolDaily daily) => Run(() => database.Execute(
        "INSERT OR REPLACE INTO symbol_daily (ocid, arcane, authentic) VALUES ($ocid, $arcane, $authentic)",
        ("$ocid", ocid), ("$arcane", daily.Arcane), ("$authentic", daily.Authentic)));

    /// <summary>키를 지울 때 모든 캐릭터의 것을 지운다.</summary>
    public Task ClearSymbolDailyAsync() => Run(() => database.Execute("DELETE FROM symbol_daily"));

    private SymbolDaily SymbolDaily(string ocid) => database.FirstRow(
        "SELECT arcane, authentic FROM symbol_daily WHERE ocid = $ocid", row => new SymbolDaily(row.GetString(0), row.GetString(1)), ("$ocid", ocid)) ?? Models.SymbolDaily.Empty;
}
