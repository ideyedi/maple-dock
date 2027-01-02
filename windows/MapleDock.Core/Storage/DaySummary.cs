using System.Globalization;
using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>
/// 날짜를 넣어 받은 응답에서 추이와 날짜별 변화에 쓰는 값만 뽑는다. 심볼과 HEXA 는 <see cref="LevelText"/> 가 뽑는다.
/// 접속하지 않은 날 등은 값이 비어 올 수 있고, 게임에 나올 수 없는 값도 비워 둔다.
/// </summary>
internal static class DaySummary
{
    /// <summary><c>basic</c> 의 레벨과 경험치 비율.</summary>
    public static (int? Level, double? ExperienceRate) Level(JsonElement json) => (
        json.OptionalInteger("character_level") is >= 0 and <= 1_000 and var level ? level : null,
        double.TryParse(json.OptionalText("character_exp_rate"), NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) && rate is >= 0 and <= 100 ? rate : null);

    /// <summary><c>basic</c> 의 경험치. 레벨이 오르면 0 부터 다시 센다.</summary>
    public static long? Experience(JsonElement json) => long.TryParse(json.FlexibleText("character_exp"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary><c>stat</c> 의 전투력.</summary>
    public static long? CombatPower(JsonElement json)
    {
        var power = json
            .OptionalItems("final_stat", stat => (Name: stat.OptionalText("stat_name"), Value: stat.OptionalText("stat_value")))
            ?.FirstOrDefault(stat => stat.Name == "전투력").Value;
        return long.TryParse(power, out var number) && number is >= 0 and <= 1_000_000_000_000_000 ? number : null;
    }

    /// <summary><c>item-equipment</c> 의 적용 프리셋 번호와 세 프리셋의 장비.</summary>
    public static (int? Preset, List<GearItem>? Gear) Gear(JsonElement json) => Gear(json, GearItem.ReadState);

    /// <param name="read">장비 하나를 읽는 법. 웹은 장비 대신 번호가 든 목록을 넘긴다.</param>
    public static (int? Preset, List<GearItem>? Gear) Gear(JsonElement json, Func<JsonElement, (string Slot, GearState State)> read) =>
        (json.OptionalInteger("preset_no"), GearItem.Read(json, read));
}
