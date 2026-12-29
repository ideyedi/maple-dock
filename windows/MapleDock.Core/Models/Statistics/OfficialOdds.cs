using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleDock.Core.Models;

/// <param name="Success">성공할 확률(%).</param>
/// <param name="Destroyed">파괴될 확률(%).</param>
public sealed record StarforceStage(int Star, double Success, double Destroyed);

/// <param name="Since">이날부터의 확률이다. 앞의 시도는 견주지 않는다.</param>
public sealed record StarforceOdds(DateOnly Since, IReadOnlyList<StarforceStage> Stages);

/// <param name="Rise">등급이 오를 확률(%).</param>
/// <param name="Guarantee">등급 상승을 보장하는 횟수. 보장이 없으면 null.</param>
public sealed record GradeOdds(string Grade, double Rise, int? Guarantee = null);

/// <param name="Names">이 이름과 똑같은 것.</param>
/// <param name="Contains">이 이름이 들어 있는 것. 넥슨이 같다고 적은 것만 둔다.</param>
/// <param name="Except">이 글이 들어 있으면 견주지 않는다.</param>
public sealed record PotentialOdds(
    DateOnly Since, IReadOnlyList<GradeOdds> Grades,
    IReadOnlyList<string>? Names = null, IReadOnlyList<string>? Contains = null, IReadOnlyList<string>? Except = null)
{
    public bool Covers(string source) =>
        (Names?.Contains(source) == true || Contains?.Any(source.Contains) == true) && Except?.Any(source.Contains) != true;

    public GradeOdds? Find(string grade) => Grades.FirstOrDefault(item => item.Grade == grade);
}

/// <summary>앱에 넣어 둔 확률표. 웹도 같은 파일을 읽는다. 패치로 바뀌면 표를 고치고 시작한 날을 새로 적는다.</summary>
/// <param name="Date">표를 마지막으로 확인한 날.</param>
public sealed record OfficialOdds(DateOnly Date, StarforceOdds Starforce, IReadOnlyList<PotentialOdds> Potential)
{
    /// <summary>큐브 이력에 섞여 온다. 확률은 재설정과 같지만 보장 횟수에 쌓이지 않는다(업데이트 813).</summary>
    public const string PulseEnhancer = "펄스 인핸서";

    private static readonly Lazy<OfficialOdds> Loaded = new(Load);

    public static OfficialOdds Current => Loaded.Value;

    /// <summary>"보통"의 뜻과 확률의 근거.</summary>
    public string UsualNote =>
        "보통은 넥슨이 공개한 확률로 같은 횟수를 했을 때 스무 번에 열아홉 번쯤 드는 범위입니다. 줄이 많으면 한두 줄은 벗어나기도 합니다. "
        + $"스타포스는 늘 적용되는 스타캐치 상승분을 1.05배로 보고 셈했습니다. {Date:yy.M.d} 에 확인한 확률입니다.";

    /// <summary>표에 없는 단계거나 표가 시작하기 전이면 null.</summary>
    public StarforceStage? Stage(int star, GameDate date) =>
        date.Date < Starforce.Since ? null : Starforce.Stages.FirstOrDefault(stage => stage.Star == star);

    /// <summary>등급이 오를 확률(0~1). 모르거나 오를 수 없으면 null.</summary>
    public double? Rise(string source, bool isAdditional, string grade, GameDate date) =>
        Find(source, isAdditional) is { } odds && date.Date >= odds.Since ? odds.Find(grade)?.Rise / 100 : null;

    /// <summary>등급 상승을 보장하는 횟수. 모르거나 없으면 null.</summary>
    public int? Guarantee(string source, bool isAdditional, string grade, GameDate date) =>
        Find(source, isAdditional) is { } odds && date.Date >= odds.Since ? odds.Find(grade)?.Guarantee : null;

    /// <summary>이 등급에서 더 오를 수 있는지. 표에 없는 종류는 레전드리만 오르지 못하는 것으로 본다.</summary>
    public bool CanRise(string source, bool isAdditional, string grade) =>
        grade is not ("" or PotentialTry.HighestGrade) && (Find(source, isAdditional) is not { } odds || odds.Find(grade) is not null);

    private PotentialOdds? Find(string source, bool isAdditional)
    {
        var name = source.Contains(PulseEnhancer) ? isAdditional ? "에디셔널 잠재능력 재설정" : "잠재능력 재설정" : source;
        return Potential.FirstOrDefault(odds => odds.Covers(name));
    }

    private static OfficialOdds Load()
    {
        using var stream = typeof(OfficialOdds).Assembly.GetManifestResourceStream("official-odds.json")!;
        return JsonSerializer.Deserialize(stream, OfficialOddsJson.Default.OfficialOdds)!;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(OfficialOdds))]
internal sealed partial class OfficialOddsJson : JsonSerializerContext;
