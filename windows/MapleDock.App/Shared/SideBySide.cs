using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace MapleDock.App.Shared;

/// <summary>
/// 목록 옆에 상세를 두는 화면의 배치. 넓으면 좌우로, 좁으면 위아래 절반씩 나눈다.
/// 옥션을 옆에 열면 화면 폭이 절반이 되는데, 그대로 두면 상세 칸의 폭이 0 이 되어 고른 것이 보이지 않는다.
/// </summary>
internal static class SideBySide
{
    /// <param name="columns">넓을 때의 칸 나눔. 첫 칸은 폭이 정해져 있다.</param>
    public static void Arrange(Grid layout, ScrollViewer list, Control detail, string columns, bool stacked)
    {
        layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : columns);
        layout.RowDefinitions = new RowDefinitions(stacked ? "*,*" : "*");
        Grid.SetColumn(detail, stacked ? 0 : 1);
        Grid.SetRow(detail, stacked ? 1 : 0);
        // 목록 칸은 폭이 정해져 있어, 그보다도 좁으면 가로로 밀어 본다.
        list.HorizontalScrollBarVisibility = stacked ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }
}
