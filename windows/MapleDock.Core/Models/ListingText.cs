namespace MapleDock.Core.Models;

/// <summary>매물 추옵 계산에서 데스크톱과 웹이 함께 쓰는 글.</summary>
public static class ListingText
{
    public const string Title = "매물 추옵 계산";
    public const string Subtitle = "경매장 매물의 추가옵션이 몇 급인지 유저들이 쓰는 기준으로 계산합니다";
    public const string Gear = "방어구·장신구";
    public const string Weapon = "무기";
    public const string Excluded = "제논과 데몬어벤져의 장비, 제로의 무기는 계산할 수 없습니다.";
    public const string NotInTable = "160제와 200제 무기의 표에 없는 값입니다. 요구 레벨, 기본 수치, 추가옵션을 확인해 주세요.";

    /// <summary>몇 추인지 셀 수 없는 무기에 적을 글.</summary>
    /// <param name="added">추가옵션의 공격력(마력). 아직 적지 않았으면 null.</param>
    public static string NoWeaponGrade(ItemOption main, int? added) => added == 0 ? $"{AdditionalGrade.AttackOf(main).Name} 추가옵션이 없습니다." : NotInTable;
}
