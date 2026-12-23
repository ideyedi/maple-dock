using System.Text.Json;
using System.Text.Json.Serialization;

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

/// <param name="Name">스케줄러 응답에 오는 이름.</param>
/// <param name="Difficulty">스케줄러 응답에 오는 영어 난이도.</param>
/// <param name="Note">HP 로만 셈하면 실제보다 짧게 나오는 까닭. 없으면 null.</param>
public sealed record Boss(string Name, string Difficulty, int EntryLevel, int Party, IReadOnlyList<BossPhase> Phases, BossForce Force = BossForce.None, string? Note = null)
{
    public double Hp => Phases.Sum(phase => phase.Hp);
}

/// <summary>앱에 넣어 둔 보스 표. 패치로 값이 바뀌면 틀리므로 언제의 값인지 함께 보인다.</summary>
/// <param name="Minutes">주간·월간 보스의 제한 시간(분).</param>
public sealed record BossTable(DateOnly Date, int Minutes, IReadOnlyList<Boss> Bosses)
{
    private static readonly Lazy<BossTable> Loaded = new(Load);

    public static BossTable Current => Loaded.Value;

    /// <summary>표에 없는 보스는 null. 모르는 것을 0 으로 보이지 않는다.</summary>
    public Boss? Find(string name, string? difficulty) => Bosses.FirstOrDefault(boss =>
        boss.Name == name && string.Equals(boss.Difficulty, difficulty, StringComparison.OrdinalIgnoreCase));

    private static BossTable Load()
    {
        using var stream = typeof(BossTable).Assembly.GetManifestResourceStream("boss-table.json")!;
        return JsonSerializer.Deserialize(stream, BossTableJson.Default.BossTable)!;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(BossTable))]
internal sealed partial class BossTableJson : JsonSerializerContext;
