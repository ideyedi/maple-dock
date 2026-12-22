namespace MapleDock.Core.Models;

public static class KoreanNumber
{
    /// <summary>게임처럼 만 단위로 끊어 쓴다. 22505877 → "2250만 5877"</summary>
    public static string ToKoreanGrouped(this long number)
    {
        var rest = decimal.ToUInt64(Math.Abs((decimal)number));
        var parts = new List<string>();
        foreach (var unit in new[] { "", "만", "억", "조", "경" })
        {
            if (rest % 10_000 is > 0 and var part) parts.Insert(0, $"{part}{unit}");
            rest /= 10_000;
        }
        return parts.Count == 0 ? "0" : (number < 0 ? "-" : "") + string.Join(' ', parts);
    }
}
