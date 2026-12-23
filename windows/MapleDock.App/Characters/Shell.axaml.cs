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
            model.PropertyChanged -= OnModelChanged;
        }
        model = DataContext as MainModel;
        if (model is null) return;
        model.Added += CloseAddForm;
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
        // 목록이 스스로 고른 것을 지웠으면 되돌린다. 선택이 바뀌는 도중에는 다시 바꿀 수 없어 뒤로 미룬다.
        Dispatcher.UIThread.Post(ShowSelection);
    }

    /// <summary>월드와 화면 목록 가운데 고른 것이 있는 쪽에만 표시를 남긴다. 캐릭터를 보는 동안에는 둘 다 비워, 그 월드를 다시 누를 수 있게 한다.</summary>
    private void ShowSelection()
    {
        var selected = model?.Selected;
        List.SelectedItem = selected as WorldItem;
        PageList.SelectedItem = selected as PageItem;
    }

    private void OnToggleSplit(object? sender, RoutedEventArgs e) => model?.ToggleAuctionSplitCommand.Execute(null);

    private void CloseAddForm() => AddButton.Flyout?.Hide();
}
