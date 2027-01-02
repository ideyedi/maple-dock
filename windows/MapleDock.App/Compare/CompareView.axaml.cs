using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace MapleDock.App.Compare;

public sealed partial class CompareView : UserControl
{
    // 켜 둔 채 받은 지 15분이 지나면 새로 받을 수 있다.
    private readonly DispatcherTimer recount = new() { Interval = TimeSpan.FromMinutes(1) };

    public CompareView()
    {
        InitializeComponent();
        recount.Tick += (_, _) => (DataContext as CompareModel)?.Recount();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        recount.Start();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        recount.Stop();
    }
}
