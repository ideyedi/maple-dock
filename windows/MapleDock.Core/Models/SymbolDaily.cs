using System.Globalization;

namespace MapleDock.Core.Models;

/// <summary>심볼 하나가 하루에 얻는 성장치. 응답에 없어 사람이 적고, 적은 글자 그대로 캐릭터마다 둔다.</summary>
public sealed record SymbolDaily(string Arcane, string Authentic)
{
    public const string Label = "하나당 하루에 얻는 수", Guide = "적으면 며칠 걸리는지 표시합니다";

    /// <summary>적을 수 있는 글자 수.</summary>
    public const int MostDigits = 5;

    public static SymbolDaily Empty { get; } = new("", "");

    /// <summary>적은 글자를 읽는다. 1 이상의 정수가 아니면 null.</summary>
    public static int? Read(string? text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var perDay) && perDay > 0 ? perDay : null;

    /// <summary>다음 레벨까지 걸리는 날. 수를 적지 않았거나 더 모을 것이 없으면 null.</summary>
    public static string? DaysText(int left, string? daily) => left > 0 && Read(daily) is { } perDay
        ? $"약 {((left - 1) / perDay + 1).ToString("#,0", CultureInfo.InvariantCulture)}일"
        : null;
}
