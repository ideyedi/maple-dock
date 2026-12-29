namespace MapleDock.Core.Models;

/// <summary>같은 횟수를 했을 때 스무 번에 열아홉 번쯤 드는 성공 횟수. 양 끝을 포함한다.</summary>
public sealed record UsualRange(int Low, int High)
{
    private const double Tail = 0.025;
    /// <summary>이보다 작은 확률은 끝을 바꾸지 못한다. 버리지 않으면 이력이 많을 때 셈이 횟수의 제곱으로 는다.</summary>
    private const double Negligible = 1e-15;

    /// <summary>보통 9~23</summary>
    public string Text => Low == High ? $"보통 {Low}" : $"보통 {Low}~{High}";

    /// <param name="tries">시도 하나의 확률과 그 횟수. 확률이 null 이면 모르는 것이다.</param>
    /// <returns>모르는 시도가 있거나, 한 번도 안 된 것부터 다 된 것까지 모두 들어 가르는 것이 없으면 null.</returns>
    public static UsualRange? Of(IEnumerable<(double? Chance, int Tries)> tries)
    {
        // 차례가 다르면 끝자리가 달라질 수 있어 작은 확률부터 셈한다. 웹의 usualRange 와 같다.
        var sorted = tries.OrderBy(item => item.Chance).ToList();
        if (sorted.Exists(item => item.Chance is null)) return null;
        var sure = sorted.Where(item => item.Chance == 1).Sum(item => item.Tries);
        // chances[k] 는 k 번 될 확률이다.
        List<double> chances = [1];
        foreach (var (chance, count) in sorted)
        {
            if (chance is not (> 0 and < 1 and var p)) continue;
            for (var i = 0; i < count; i++)
            {
                chances.Add(0);
                for (var k = chances.Count - 1; k > 0; k--) chances[k] = chances[k] * (1 - p) + chances[k - 1] * p;
                chances[0] *= 1 - p;
                while (chances[^1] < Negligible) chances.RemoveAt(chances.Count - 1);
            }
        }
        var (low, high, sum) = (-1, 0, 0.0);
        for (; high < chances.Count; high++)
        {
            sum += chances[high];
            if (low < 0 && sum > Tail) low = high;
            if (sum >= 1 - Tail) break;
        }
        var range = new UsualRange(low + sure, high + sure);
        return range == new UsualRange(0, sorted.Sum(item => item.Tries)) ? null : range;
    }
}
