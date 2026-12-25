using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>어빌리티 정보 (`character/ability`).</summary>
/// <param name="ActivePreset">적용 중인 프리셋 번호(1~3). 모르면 null.</param>
/// <param name="Presets">프리셋 1~3. 몇 번이 적용 중인지 알 수 없으면 적용 중인 것을 맨 앞에 따로 둔다.</param>
/// <param name="Fame">남은 명성치. 모르면 null.</param>
public sealed record Ability(int? ActivePreset, IReadOnlyList<AbilityPreset> Presets, int? Fame)
{
    private static readonly string[] HuntingOptions = ["메소 획득량", "아이템 드롭률"];

    public bool IsEmpty => Presets.All(preset => preset.Lines.Count == 0);

    /// <summary>모르면 빈칸.</summary>
    public string FameText => Fame is { } fame ? $"남은 명성치 {fame.ToString("#,0", CultureInfo.InvariantCulture)}" : "";

    /// <summary>적용 중인 것에 사냥 옵션이 있을 때 보스컷에 적는 한 줄. 없으면 null.</summary>
    public string? HuntingText
    {
        get
        {
            var lines = Presets.Where(preset => preset.IsActive).SelectMany(preset => preset.Lines).ToList();
            var options = HuntingOptions.Where(option => lines.Any(line => line.Text.Contains(option, StringComparison.Ordinal))).ToList();
            return options.Count == 0 ? null : $"어빌리티에 {string.Join("과 ", options)}이 있어 사냥 세팅일 수 있습니다";
        }
    }

    internal static Ability Read(JsonElement json)
    {
        var active = json.PresetNumber("preset_no");
        var applied = new AbilityPreset(active, true, json.FlexibleText("ability_grade"), ReadLines(json));
        List<AbilityPreset> presets = [.. Enumerable.Range(1, 3).Select(number => json.Present($"ability_preset_{number}") is { } preset
            ? new AbilityPreset(number, number == active, preset.FlexibleText("ability_preset_grade"), ReadLines(preset))
            : new AbilityPreset(number, number == active, "", []))];
        if (applied.Lines.Count > 0)
        {
            if (active is not { } number) presets.Insert(0, applied);
            else if (presets[number - 1].Lines.Count == 0) presets[number - 1] = applied;
        }
        return new Ability(active, presets, json.FlexibleInteger("remain_fame"));
    }

    private static List<AbilityLine> ReadLines(JsonElement json) => [.. json.PresentItems("ability_info", AbilityLine.Read).Where(line => line.Text.Length > 0)];
}

/// <param name="Number">몇 번인지 모르면 null.</param>
/// <param name="Grade">"레전드리"처럼 잠재능력과 같은 이름. 비어 올 수 있다.</param>
public sealed record AbilityPreset(int? Number, bool IsActive, string Grade, IReadOnlyList<AbilityLine> Lines)
{
    public const string EmptyText = "비어 있습니다";

    public string Title => (Number, IsActive) switch
    {
        (null, _) => "적용 중",
        ({ } number, true) => $"프리셋 {number} 적용 중",
        ({ } number, false) => $"프리셋 {number}",
    };
}

/// <summary>어빌리티 한 줄. 색은 등급 이름을 보고 화면이 정한다.</summary>
public sealed record AbilityLine(string Grade, string Text)
{
    internal static AbilityLine Read(JsonElement json) => new(json.FlexibleText("ability_grade"), json.PresentText("ability_value"));
}
