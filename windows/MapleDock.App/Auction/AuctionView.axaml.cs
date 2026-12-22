using Avalonia.Controls;

namespace MapleDock.App.Auction;

public sealed partial class AuctionView : UserControl
{
    public AuctionView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not AuctionModel model || Browser.Children.Count > 0 || !OperatingSystem.IsWindows()) return;
        var host = new WebViewHost(model.DataFolder);
        host.Failed += _ =>
        {
            Browser.IsVisible = false;
            Failure.IsVisible = true;
        };
        Browser.Children.Add(host);
        model.Attach(host);
    }
}
