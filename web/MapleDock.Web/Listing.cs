using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Models;

namespace MapleDock.Web;

/// <summary>매물의 추가옵션. 브라우저가 캡처에서 읽거나 사람이 적은 숫자만 온다. 캡처는 오지 않는다.</summary>
internal sealed class Listing
{
    /// <summary>고를 수 있는 주스탯.</summary>
    public static readonly ItemOption[] MainStats = [ItemOption.Str, ItemOption.Dex, ItemOption.Int, ItemOption.Luk];

    /// <summary>고른 주스탯. NameOf 의 이름이다.</summary>
    public string? Main { get; init; }

    [JsonPropertyName("is-weapon")]
    public bool IsWeapon { get; init; }

    /// <summary>방어구와 장신구의 추가옵션.</summary>
    public int Stat { get; init; }
    public int Power { get; init; }

    [JsonPropertyName("all-stat")]
    public int AllStat { get; init; }

    /// <summary>무기의 요구 레벨, 기본 공격력(마력), 추가옵션의 공격력(마력).</summary>
    public int Level { get; init; }
    public int Basic { get; init; }
    public int Added { get; init; }

    /// <summary>브라우저와 주고받는 주스탯의 이름. tooltip.js 가 읽은 옵션의 이름과 같다.</summary>
    public static string NameOf(ItemOption main) => main.ToString().ToLowerInvariant();

    /// <summary>표에 없는 무기면 null.</summary>
    /// <exception cref="JsonException">모르는 주스탯이다.</exception>
    public AdditionalGrade? Grade()
    {
        var index = Array.FindIndex(MainStats, main => NameOf(main) == Main);
        if (index < 0) throw new JsonException();
        return IsWeapon ? AdditionalGrade.OfWeapon(MainStats[index], Level, Basic, Added) : AdditionalGrade.OfGear(MainStats[index], Stat, Power, AllStat);
    }
}
