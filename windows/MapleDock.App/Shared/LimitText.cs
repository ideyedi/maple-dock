using MapleDock.Core.Storage;

namespace MapleDock.App.Shared;

/// <summary>한꺼번에 받는 일이 오늘의 몫을 넘을 때 상태 뒤에 붙이는 글. 넘지 않으면 빈 글자다.</summary>
internal static class LimitText
{
    /// <param name="left">오늘 더 부를 수 있는 횟수.</param>
    /// <param name="days">받을 날 수.</param>
    /// <param name="calls">그날들을 받는 데 드는 횟수.</param>
    /// <param name="later">그 뒤에 이어 받는 것에 드는 횟수.</param>
    public static string For(int left, int days, int calls, int later = 0)
    {
        if (calls + later <= left) return "";
        var reached = Math.Min(days, (int)((long)days * left / calls));
        return reached > 0 ? $" · 오늘은 약 {reached}일까지" : " · 오늘 몫은 다 썼습니다";
    }

    /// <summary>심볼·HEXA 는 빈 날을 다 채운 뒤에 받으므로, 빈 날이 있으면 그것이 며칠까지 되는지 적는다.</summary>
    public static string For(int left, BackfillPlan plan)
    {
        var (days, dayCalls) = (plan.Days.Count, plan.CallCount - plan.DetailCalls);
        if (days > 0 && dayCalls <= left && left < plan.CallCount) return " · 오늘은 빈 날까지만 채울 수 있습니다";
        return days > 0 ? For(left, days, dayCalls, plan.DetailCalls) : For(left, plan.DetailDays, plan.DetailCalls);
    }

    /// <summary>소울 잠재능력은 맨 뒤에 받는다. 다른 것이 남았으면 그것이 며칠까지 되는지 적는다.</summary>
    public static string For(int left, EnhancementPlan plan)
    {
        var (souls, others) = (plan.SoulCalls, plan.CallCount - plan.SoulCalls);
        var forSouls = left - others;
        if (others > 0 && forSouls >= 0 && forSouls < souls) return $" · 오늘 소울 잠재능력은 {(forSouls > 0 ? $"약 {forSouls}일까지" : "받지 못합니다")}";
        return others > 0 ? For(left, plan.UnreceivedDays, others, souls) : For(left, souls, souls);
    }
}
