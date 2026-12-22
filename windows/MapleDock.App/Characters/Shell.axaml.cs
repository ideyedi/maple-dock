using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace MapleDock.App.Characters;

/// <summary>왼쪽 목록과 오른쪽 내용.</summary>
public sealed partial class Shell : UserControl
{
    private MainModel? model;

    public Shell() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (model is not null)
        {
            model.Added -= CloseAddForm;
            model.CharacterPicked -= CloseSwitcher;
            model.PropertyChanged -= OnModelChanged;
        }
        model = DataContext as MainModel;
        if (model is null) return;
        model.Added += CloseAddForm;
        model.CharacterPicked += CloseSwitcher;
        model.PropertyChanged += OnModelChanged;
        ShowSelection();
        ApplyPaneLayout();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(MainModel.Selected)) ShowSelection();
        if (change.PropertyName is nameof(MainModel.IsAuctionOpen) or nameof(MainModel.IsAuctionSplit)) ApplyPaneLayout();
    }

    private void ApplyPaneLayout()
    {
        if (model is null) return;
        if (model.IsAuctionOpen)
        {
            AuctionHost.IsVisible = true;
            Grid.SetColumn(AuctionHost, 0);
            Grid.SetColumnSpan(AuctionHost, 2);
            AuctionHost.BorderThickness = new Thickness(0);
        }
        else if (model.IsAuctionSplit)
        {
            Grid.SetColumn(DetailHost, 0);
            Grid.SetColumnSpan(DetailHost, 1);
            AuctionHost.IsVisible = true;
            Grid.SetColumn(AuctionHost, 1);
            Grid.SetColumnSpan(AuctionHost, 1);
            AuctionHost.BorderThickness = new Thickness(1, 0, 0, 0);
        }
        else
        {
            Grid.SetColumn(DetailHost, 0);
            Grid.SetColumnSpan(DetailHost, 2);
            AuctionHost.IsVisible = false;
            AuctionHost.BorderThickness = new Thickness(0);
        }
    }

    private void OnSelect(object? sender, SelectionChangedEventArgs e)
    {
        if (model is null || sender is not ListBox list) return;
        var item = list.SelectedItem as SidebarItem;
        if (item == model.Selected) return;
        if (item is not null) model.Selected = item;
        // 고를 수 없는 줄이었으면 되돌린다. 선택이 바뀌는 도중에는 다시 바꿀 수 없어 뒤로 미룬다.
        Dispatcher.UIThread.Post(ShowSelection);
    }

    /// <summary>캐릭터 목록과 화면 목록 가운데 고른 것이 있는 쪽에만 표시를 남긴다.</summary>
    private void ShowSelection()
    {
        var selected = model?.Selected;
        List.SelectedItem = selected is PageItem ? null : selected;
        PageList.SelectedItem = selected as PageItem;
    }

    private void OnToggleHidden(object? sender, RoutedEventArgs e) => model?.ToggleHiddenCommand.Execute(null);

    private void OnToggleSplit(object? sender, RoutedEventArgs e) => model?.ToggleAuctionSplitCommand.Execute(null);

    private void CloseAddForm() => AddButton.Flyout?.Hide();

    private void CloseSwitcher() => SwitcherButton.Flyout?.Hide();

    private void OnSelectWorldChip(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string worldName }) model?.SelectWorldCommand.Execute(worldName);
    }

    private void OnPickCharacter(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string ocid }) model?.PickCharacterCommand.Execute(ocid);
    }

    private void OnToggleMain(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string ocid }) model?.ToggleMainCharacterCommand.Execute(ocid);
    }

    private void OnToggleMainMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: CharacterItem item }) model?.ToggleMainCharacterCommand.Execute(item.Character.Ocid);
    }

    private void OnToggleListed(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: CharacterItem item }) model?.ToggleListedCommand.Execute(item);
    }
}
