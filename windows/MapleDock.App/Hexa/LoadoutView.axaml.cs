using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Hexa;

public sealed partial class LoadoutView : UserControl
{
    /// <summary>이보다 좁으면 이름과 프리셋 칸 옆에 상승량을 쓸 자리가 없다.</summary>
    internal const double WideWidth = 600;

    public LoadoutView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < WideWidth);
    }

    private void OnSelectHyperPreset(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LoadoutModel model && sender is Button { Tag: int number }) model.SelectHyperPresetCommand.Execute(number);
    }
}
