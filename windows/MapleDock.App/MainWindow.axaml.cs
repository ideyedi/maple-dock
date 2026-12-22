using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App;

public sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is MainModel model) await model.OpenAsync();
    }
}
