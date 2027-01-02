using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

public enum BossForce
{
    None,
    Arcane,
    Authentic,
}

/// <param name="Defence">방어율(%). 300 이면 방어율 무시 없이는 데미지가 들어가지 않는다.</param>
/// <param name="Force">이 페이즈가 요구하는 포스. 포스를 보지 않는 보스는 0.</param>
/// <param name="Hp">조 단위의 추정치.</param>
public sealed record BossPhase(int Level, int Defence, double Hp, int Force = 0);

/// <summary>전투력으로 셈한 값을 그대로 믿기 어려운 정도.</summary>
public enum BossCaution
{
    None,
    /// <summary>전투력이 남아도 실패할 수 있어, 아주 크게 남을 때만 넉넉하다고 한다.</summary>
    Margin,
    /// <summary>식이 실제 기록과 맞지 않는다. 필요 전투력을 보이지 않고, 아주 크게 남을 때만 넉넉하다고 한다.</summary>
    NoCut,
}

/// <param name="Name">스케줄러 응답에 오는 이름.</param>
/// <param name="Difficulty">스케줄러 응답에 오는 영어 난이도.</param>
/// <param name="Note">셈한 값이 실제와 다를 수 있는 이 보스만의 까닭. 없으면 null.</param>
/// <param name="Clears">식을 맞추는 데 쓴 솔로 클리어 기록의 수. 0 이면 식으로만 셈한 것이다.</param>
/// <param name="Pace">실제 기록이 식보다 몇 배 걸렸는지.</param>
public sealed record Boss(
    string Name, string Difficulty, int EntryLevel, int Party, IReadOnlyList<BossPhase> Phases, BossForce Force = BossForce.None, string? Note = null,
    int Clears = 0, double Pace = 1, BossCaution Caution = BossCaution.None)
{
    public double Hp => Phases.Sum(phase => phase.Hp);

    /// <summary>스케줄러 응답의 이름과 난이도가 이 보스인가. 난이도의 대소문자는 가리지 않는다.</summary>
    public bool Is(string name, string? difficulty) => Name == name && string.Equals(Difficulty, difficulty, StringComparison.OrdinalIgnoreCase);
}

/// <summary>앱에 넣어 둔 보스 표. 패치로 값이 바뀌면 틀리므로 언제의 값인지 함께 보인다.</summary>
/// <param name="Date">표의 값을 마지막으로 확인한 날. 값을 다시 확인했을 때만 바꾼다.</param>
/// <param name="Minutes">주간·월간 보스의 제한 시간(분).</param>
public sealed record BossTable(DateOnly Date, int Minutes, IReadOnlyList<Boss> Bosses)
{
    private static readonly Lazy<BossTable> Loaded = new(Load);

    /// <summary>
    /// 이 날수가 지나면 표가 낡았다고 알린다. 2026년에 주간·월간 보스가 새로 나오거나 HP 가 바뀐 업데이트는
    /// 1/15, 2/12, 3/19, 6/18, 8/20, 10/22 이고, 그 사이(28, 35, 91, 63, 63일)의 가운데 값이다.
    /// </summary>
    internal const int FreshDays = 63;

    public static BossTable Current => Loaded.Value;

    /// <summary>일정이 오지 않는 캐릭터에 일정 대신 보이는, 표의 보스. 표에는 주간인지 월간인지가 없고, 끝냈는지도 모른다.</summary>
    public static CharacterScheduler Schedule => BossesOnly.Value;

    private static readonly Lazy<CharacterScheduler> BossesOnly = new(() => new(
        [], [], [.. Current.Bosses.Select(boss => new SchedulerEntry(boss.Name, null, boss.Difficulty, null, null, true, null, null, null, false) { IsUnknown = true })], null, null));

    /// <summary>보스가 빠져 온 일정(<see cref="CharacterScheduler.LacksBosses"/>)에서 보스만 표의 것으로 바꾼다. 일정 탭에 보스컷을 보일 때만 쓴다. 점검이나 주간 보스에 넘기면 등록한 보스로 센다.</summary>
    public static CharacterScheduler Fill(CharacterScheduler scheduler) => scheduler with { Boss = Schedule.Boss };

    /// <summary>표를 확인한 지 오래됐을 때 보스컷에 적는 한 줄. 아니면 null.</summary>
    public string? OldText(GameDate today) => today.Date.DayNumber - Date.DayNumber > FreshDays
        ? $"{Date:yyyy년 M월 d일} 기준 보스 정보입니다. 그 뒤 패치로 달라졌을 수 있습니다"
        : null;

    /// <summary>표에 없는 보스는 null. 모르는 것을 0 으로 보이지 않는다.</summary>
    public Boss? Find(string name, string? difficulty) => Bosses.FirstOrDefault(boss => boss.Is(name, difficulty));

    private static BossTable Load()
    {
        using var stream = typeof(BossTable).Assembly.GetManifestResourceStream("boss-table.json")!;
        return JsonSerializer.Deserialize(stream, BossTableJson.Default.BossTable)!;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(BossTable))]
internal sealed partial class BossTableJson : JsonSerializerContext;
