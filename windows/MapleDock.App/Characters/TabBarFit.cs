namespace MapleDock.App.Characters;

/// <summary>탭 줄이 폭에 맞춰 줄어드는 차례. 옆으로 밀어 보는 줄은 두지 않는다.</summary>
internal enum TabBarFit
{
    Full,
    /// <summary>오른쪽 버튼을 그림만 남긴다.</summary>
    ActionIcons,
    /// <summary>탭도 그림만 남긴다.</summary>
    TabIcons,
    /// <summary>그림만 남긴 탭의 여백까지 줄인다.</summary>
    Tight,
}

internal static class TabBar
{
    // 줄의 양쪽 여백과, 탭과 버튼 사이.
    private const double Margins = 12 + 12 + 8;
    private const double TabGap = 2;
    // 탭 하나에서 글자를 뺀 폭: 여백 5 + 그림 22 + 사이 4 + 여백 7.
    private const double TabFrame = 38;
    private const double IconTab = 34;
    private const double Badge = 21;
    // 버튼 하나에서 글자를 뺀 폭: 여백 10 + 그림 16 + 사이 6 + 여백 10.
    private const double ActionFrame = 42;
    private const double IconAction = 32;
    private const double ActionGap = 4;

    public static TabBarFit Fit(double width, IReadOnlyCollection<double> tabTexts, int badges, IReadOnlyCollection<double> actionTexts)
    {
        var tabs = tabTexts.Sum() + tabTexts.Count * (TabFrame + TabGap) + badges * Badge;
        var actionGaps = Math.Max(0, actionTexts.Count - 1) * ActionGap;
        var actions = actionTexts.Sum() + actionTexts.Count * ActionFrame + actionGaps;
        var iconActions = actionTexts.Count * IconAction + actionGaps;
        if (Margins + tabs + actions <= width) return TabBarFit.Full;
        if (Margins + tabs + iconActions <= width) return TabBarFit.ActionIcons;
        return Margins + tabTexts.Count * (IconTab + TabGap) + iconActions <= width ? TabBarFit.TabIcons : TabBarFit.Tight;
    }
}
