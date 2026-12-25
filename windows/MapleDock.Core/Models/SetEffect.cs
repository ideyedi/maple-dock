using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>적용받는 세트 효과 (`character/set-effect`).</summary>
/// <param name="Sets">적용 중인 효과가 없는 세트는 뒤에 있다.</param>
public sealed record SetEffect(IReadOnlyList<EquippedSet> Sets)
{
    internal bool IsEmpty => Sets.Count == 0;

    internal static SetEffect Read(JsonElement json) => new(
        [.. json.PresentItems("set_effect", EquippedSet.Read).Where(set => set.Name.Length > 0).OrderBy(set => set.Active.Count == 0)]);
}

/// <param name="Count">갖춘 개수. 럭키 아이템도 센다. 모르면 null.</param>
/// <param name="Active">적용 중인 효과.</param>
/// <param name="Next">효과가 적힌 단계 가운데 지금 개수보다 큰 가장 가까운 것. 없거나 모르면 null.</param>
public sealed record EquippedSet(string Name, int? Count, IReadOnlyList<SetStage> Active, SetStage? Next)
{
    /// <summary>모르면 빈칸.</summary>
    public string CountText => Count is { } count ? $"{count}개" : "";

    /// <summary>"5세트까지 1개 더"처럼. 효과는 <see cref="Next"/> 에 있다. 다음 단계가 없으면 null.</summary>
    public string? NextText => Next is { } next ? $"{next.Title}까지 {next.Count - Count}개 더" : null;

    internal static EquippedSet Read(JsonElement json)
    {
        var count = json.FlexibleInteger("total_set_count");
        return new EquippedSet(
            json.PresentText("set_name"),
            count,
            [.. Stages("set_effect_info")],
            Stages("set_option_full").Where(stage => stage.Count > count).MinBy(stage => stage.Count));

        IEnumerable<SetStage> Stages(string name) => json.PresentItems(name, SetStage.Read).Where(stage => stage.Option.Length > 0);
    }
}

/// <summary>세트 효과의 한 단계.</summary>
/// <param name="Count">효과를 받는 데 드는 개수. 모르면 null.</param>
/// <param name="Option">효과를 적은 글. 온 그대로다.</param>
public sealed record SetStage(int? Count, string Option)
{
    /// <summary>모르면 빈칸.</summary>
    public string Title => Count is { } count ? $"{count}세트" : "";

    internal static SetStage Read(JsonElement json) => new(json.FlexibleInteger("set_count"), json.PresentText("set_option"));
}
