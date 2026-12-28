using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace MapleDock.App.Characters;

public sealed partial class CharacterPickerView : UserControl
{
    private const double MinCardWidth = 148;
    private const double Gap = 12;

    public CharacterPickerView()
    {
        InitializeComponent();
        Body.SizeChanged += (_, _) => FitColumns();
        CardList.Loaded += (_, _) => FitColumns();
        HiddenList.Loaded += (_, _) => FitColumns();
    }

    private MainModel? Main => this.FindAncestorOfType<Shell>()?.DataContext as MainModel;

    /// <summary>창 폭에 맞춰 한 줄의 카드 수를 정한다. 카드가 몇 장 없어도 크기는 같다.</summary>
    private void FitColumns()
    {
        if (Body.Bounds.Width <= 0) return;
        var columns = Math.Max(2, (int)((Body.Bounds.Width + Gap) / (MinCardWidth + Gap)));
        foreach (var list in new[] { CardList, HiddenList })
        {
            if (list.ItemsPanelRoot is UniformGrid grid) grid.Columns = columns;
        }
    }

    private void OnPick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CharacterCard card }) Main?.PickCharacterCommand.Execute(card.Item.Character.Ocid);
    }

    private void OnToggleMain(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CharacterCard card }) Main?.ToggleMainCharacterCommand.Execute(card.Item.Character.Ocid);
    }

    private void OnToggleListed(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CharacterCard card }) Main?.ToggleListedCommand.Execute(card.Item);
    }

    /// <summary>숨긴 캐릭터는 카드가 끝난 뒤에 놓이므로, 펼치면 그 자리로 민다.</summary>
    private void OnToggleHidden(object? sender, RoutedEventArgs e)
    {
        Main?.ToggleHiddenCommand.Execute(null);
        if (!HiddenNote.IsVisible) return;
        UpdateLayout();
        HiddenNote.Focus();
        Scroller.Offset = new Vector(0, HiddenNote.Bounds.Top);
    }
}
