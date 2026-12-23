using Avalonia;
using Avalonia.Controls;

namespace MapleDock.App.Shared;

/// <summary>한 줄짜리 표. 이름과 숫자는 글꼴이 달라 위를 맞추면 밑선이 어긋나므로, 글자들을 가장 낮은 밑선에 맞춘다.</summary>
public sealed class BaselineGrid : Grid
{
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        var texts = Children.OfType<TextBlock>().Where(text => text.IsVisible).ToList();
        if (texts.Count < 2) return size;
        var lowest = texts.Max(Baseline);
        foreach (var text in texts)
        {
            var gap = Math.Round(lowest - Baseline(text));
            if (gap > 0) text.Arrange(text.Bounds.Inflate(text.Margin).Translate(new Vector(0, gap)));
        }
        return size;
    }

    private static double Baseline(TextBlock text) => text.Bounds.Y + text.Padding.Top + text.TextLayout.Baseline;
}
