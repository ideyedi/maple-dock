using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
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

    private void OnToggleFavorite(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: CharacterCard card } pressed) return;
        var (ocid, isByKeyboard) = (card.Item.Character.Ocid, pressed is Button && pressed.Classes.Contains(":focus-visible"));
        Main?.ToggleFavoriteCommand.Execute(ocid);
        if (!isByKeyboard) return;
        // 숨긴 카드는 별을 켜면 다른 목록으로 옮겨 가 FocusKeeper 가 찾지 못한다. 초점만 따라가고 보던 자리는 그대로 둔다.
        UpdateLayout();
        var offset = Scroller.Offset;
        Body.GetVisualDescendants().OfType<Button>().First(button => button.Classes.Contains("star") && Equals(button.Tag, ocid)).Focus(NavigationMethod.Tab);
        Scroller.Offset = offset;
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
