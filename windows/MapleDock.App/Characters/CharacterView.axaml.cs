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
        }
    }
}
