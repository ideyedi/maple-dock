using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Settings;

public sealed partial class SettingsView : UserControl
{
    private SettingsModel? model;

    public SettingsView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (model is not null) model.ErrorsRequested -= ShowErrors;
        model = DataContext as SettingsModel;
        if (model is not null) model.ErrorsRequested += ShowErrors;
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (model is { RevealsErrors: true }) ShowErrors();
    }

    /// <summary>오류 기록 칸은 아래쪽에 있어 창이 낮으면 가려진다.</summary>
    private void ShowErrors() => ErrorPanel.BringIntoView();
}
