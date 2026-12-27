using System.Text.Json.Serialization;
using MapleDock.Core.Models;

namespace MapleDock.Web;

/// <summary>매물의 추가옵션. 브라우저가 캡처에서 읽거나 사람이 적은 숫자만 온다. 캡처는 오지 않는다.</summary>
internal sealed class Listing
{
    /// <summary>보고 있는 캐릭터의 직업.</summary>
    public string? Job { get; init; }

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

    /// <summary>견줄 장비가 몇급인지.</summary>
    public long? Current { get; init; }

    public AdditionalGrade? Grade => IsWeapon ? AdditionalGrade.OfWeapon(Job, Level, Basic, Added) : AdditionalGrade.OfGear(Job, Stat, Power, AllStat);
}
