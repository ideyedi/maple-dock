using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.App.Overview;

/// <summary>개요에 보일 스탯 묶음.</summary>
public sealed record StatGroup(string Title, IReadOnlyList<StatLine> Lines)
{
    // 이름은 응답의 스탯 이름과 같아야 한다.
    private static readonly (string Title, Source[] Sources) Attack = ("공격",
    [
        new("최대 스탯공격력", Label: "스탯 공격력"), new("데미지", "%"), new("보스 몬스터 데미지", "%"), new("최종 데미지", "%"),
        new("방어율 무시", "%"), new("크리티컬 확률", "%"), new("크리티컬 데미지", "%"),
    ]);

    private static readonly (string Title, Source[] Sources) Ability = ("능력치",
        [new("STR"), new("DEX"), new("INT"), new("LUK"), new("HP"), new("공격력"), new("마력")]);

    private static readonly (string Title, Source[] Sources) Hunting = ("사냥",
        [new("일반 몬스터 데미지", "%"), new("아이템 드롭률", "%"), new("메소 획득량", "%"), new("추가 경험치 획득", "%"), new("버프 지속시간", "%")]);

    private static readonly (string Title, Source[] Sources) Force = ("포스", [new("스타포스"), new("아케인포스"), new("어센틱포스")]);

    private sealed record Source(string Name, string Unit = "", string? Label = null);

    /// <summary>화면에 세로 칸으로 나누어 보이는 순서.</summary>
    public static IReadOnlyList<IReadOnlyList<StatGroup>> Columns(CharacterStat stat) =>
        [[Read(Attack, stat)], [Read(Ability, stat)], [Read(Hunting, stat), Read(Force, stat)]];

    private static StatGroup Read((string Title, Source[] Sources) group, CharacterStat stat) =>
        new(group.Title, [.. group.Sources.Select(source => new StatLine(source.Label ?? source.Name, Text(stat[source.Name], source.Unit)))]);

    internal static string Text(string? value, string unit)
    {
        if (value is null) return "-";
        // 큰 수는 전투력과 같은 표기로 맞춘다.
        if (long.TryParse(value, out var integer) && integer >= 1_000_000) return integer.ToKoreanGrouped();
        // "75.00" 처럼 뒤에 붙는 0 은 뗀다.
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            ? number.ToString("#,0.##", CultureInfo.InvariantCulture) + unit
            : value + unit;
    }
}

public sealed record StatLine(string Label, string Value);
