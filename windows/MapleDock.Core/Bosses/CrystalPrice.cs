using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <param name="Name">스케줄러 응답에 오는 이름.</param>
/// <param name="Difficulty">스케줄러 응답에 오는 영어 난이도.</param>
/// <param name="Meso">혼자 잡았을 때 결정 하나의 값.</param>
public sealed record Crystal(string Name, string Difficulty, long Meso);

/// <summary>앱에 넣어 둔 결정의 값. 넥슨의 업데이트 공지에서 옮겼다.</summary>
/// <param name="Date">이날의 업데이트까지 공지를 확인했다.</param>
/// <param name="WeeklyLimit">메이플ID 하나가 한 주에 팔 수 있는 결정.</param>
public sealed record CrystalPrice(DateOnly Date, int WeeklyLimit, IReadOnlyList<Crystal> Crystals)
{
    private static readonly Lazy<CrystalPrice> Loaded = new(Load);

    public static CrystalPrice Current => Loaded.Value;

    /// <summary>표에 없는 보스는 null. 모르는 것을 0 으로 세지 않는다.</summary>
    public long? Find(string name, string? difficulty) => Crystals.FirstOrDefault(crystal =>
        crystal.Name == name && string.Equals(crystal.Difficulty, difficulty, StringComparison.OrdinalIgnoreCase))?.Meso;

    /// <summary>일정의 보스 칸에 적는 값. 모르는 보스는 null 이고 비워 둔다.</summary>
    public string? TextOf(SchedulerEntry entry) => Find(entry.Name, entry.Difficulty) is { } meso ? $"결정 {meso.ToKoreanGrouped()}" : null;

    /// <summary>칸의 값이 무엇인지. 칸마다 적지 않고 보스 묶음에 한 번 적는다. 값을 적은 칸이 없으면 null.</summary>
    public string? NoteFor(IEnumerable<SchedulerEntry> bosses) => bosses.Any(entry => TextOf(entry) is not null) ? $"결정은 {WeeklyBossText.MesoNote}입니다" : null;

    private static CrystalPrice Load()
    {
        using var stream = typeof(CrystalPrice).Assembly.GetManifestResourceStream("crystal-price.json")!;
        return JsonSerializer.Deserialize(stream, CrystalPriceJson.Default.CrystalPrice)!;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(CrystalPrice))]
internal sealed partial class CrystalPriceJson : JsonSerializerContext;
