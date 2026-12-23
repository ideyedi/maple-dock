using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Characters;

public sealed partial class CharacterView : UserControl
{
    public CharacterView() => InitializeComponent();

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
