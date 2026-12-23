using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace MapleDock.App.Characters;

public sealed partial class CharacterView : UserControl
{
    public CharacterView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // 옥션을 옆에 열어 폭이 줄면 고른 탭이 화면 밖에 남는다. 새 폭으로 놓인 뒤에 민다.
        if (e.WidthChanged) Dispatcher.UIThread.Post(ShowActiveTab, DispatcherPriority.Background);
    }

    private void ShowActiveTab()
    {
        if (DataContext is not CharacterModel model) return;
        Tabs.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(button => button.Tag is CharacterPage page && page == model.ActivePage)?.BringIntoView();
    }

    private void OnSelectPage(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CharacterModel model && sender is Button { Tag: CharacterPage page })
        {
            model.SelectPageCommand.Execute(page);
            // 좁아서 탭 줄이 넘칠 때 고른 탭이 가려진 채로 남지 않게 한다.
            (sender as Control)?.BringIntoView();
        }
    }
}
