using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;

namespace MapleDock.App.Shared;

/// <summary>
/// 키보드로 쓰던 버튼이나 고르는 칸이 꺼지거나 숨거나 새로 만들어져 초점이 사라지면, 그것이나 같은 일을 하는 버튼, 대신할 버튼에 돌려준다.
/// 두지 않으면 다음 Tab 이 창의 맨 앞에서 시작한다. 마우스로 쓰는 동안에는 아무것도 하지 않는다.
/// </summary>
internal sealed class FocusKeeper
{
    /// <summary>이 안의 버튼이 숨거나 끝내 꺼지면, 이 안에 보이는 버튼으로 옮긴다. 고르는 칸이 있으면 고른 것으로 간다. 겹쳐 두면 안쪽부터 본다.</summary>
    public static readonly AttachedProperty<bool> IsGroupProperty = AvaloniaProperty.RegisterAttached<FocusKeeper, Control, bool>("IsGroup");

    public static bool GetIsGroup(Control control) => control.GetValue(IsGroupProperty);

    public static void SetIsGroup(Control control, bool value) => control.SetValue(IsGroupProperty, value);

    private readonly TopLevel window;
    private bool isByKeyboard;
    private Place? last;

    private FocusKeeper(TopLevel window) => this.window = window;

    /// <summary>창마다 한 번 부른다.</summary>
    public static void Attach(TopLevel window)
    {
        var keeper = new FocusKeeper(window);
        window.AddHandler(InputElement.KeyDownEvent, keeper.OnKeyDown, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.PointerPressedEvent, (_, _) => keeper.isByKeyboard = false, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.GotFocusEvent, keeper.OnGotFocus, handledEventsToo: true);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        isByKeyboard = true;
        if (last is not null && e.Key is Key.Enter or Key.Space) last.IsPressed = true;
    }

    private void OnGotFocus(object? sender, RoutedEventArgs e)
    {
        last = null;
        if (e.Source is not (Button or ComboBox)) return;
        var control = (Control)e.Source;
        var place = last = new Place(control, window);
        // 화면에서 떨어져 나간 버튼의 일은 창까지 올라오지 않아 버튼에서 듣는다.
        control.LostFocus += OnLostFocus;

        void OnLostFocus(object? sender, RoutedEventArgs e)
        {
            control.LostFocus -= OnLostFocus;
            if (isByKeyboard && !Place.IsAvailable(control)) _ = RestoreAsync(place);
        }
    }

    private async Task RestoreAsync(Place place)
    {
        // 꺼진 뒤에 사라졌다가 금방 다시 놓이는 버튼도 있어, 나중에 보이는지로는 가리지 못한다.
        var isGone = !place.IsShown;
        place.Detached += OnDetached;
        await SettleAsync();
        isGone |= !place.IsShown;
        // 받는 동안 꺼진 버튼은 다 받은 뒤에 본다. 사라진 버튼은 기다리지 않고 대신할 것으로 간다. 같은 일을 하는 버튼이 있으면 그것도 꺼져 있어 기다린다.
        if ((!isGone || place.Twin is not null) && place.Command is IAsyncRelayCommand { ExecutionTask: { } running })
        {
            await Task.WhenAny(running);
            await SettleAsync();
            isGone |= !place.IsShown;
        }
        place.Detached -= OnDetached;
        // 그사이 다른 곳으로 옮겨 갔으면 빼앗지 않는다.
        if (place != last || !isByKeyboard || window.FocusManager?.GetFocusedElement() is not null) return;
        // 받는 동안 굴려 화면 밖으로 나갔으면 보던 자리를 지킨다. 초점을 주면 그 버튼까지 굴러간다.
        if ((isGone && place.Twin is { } twin && Place.IsAvailable(twin) ? twin : place.Find()) is not { } next || !IsInView(next)) return;
        // 그냥 부르면 초점 테두리가 보이지 않는다.
        next.Focus(NavigationMethod.Tab);

        void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => isGone = true;
    }

    /// <summary>바뀐 값으로 버튼이 새로 놓일 때까지 기다린다.</summary>
    private async Task SettleAsync() => await Dispatcher.UIThread.InvokeAsync(window.UpdateLayout, DispatcherPriority.Background);

    private static bool IsInView(Control control) => control.GetVisualAncestors().OfType<ScrollViewer>().All(viewer =>
        control.TranslatePoint(new Rect(control.Bounds.Size).Center, viewer) is { } center && new Rect(viewer.Bounds.Size).Contains(center));

    /// <summary>초점이 있던 버튼이나 고르는 칸과 그 자리. 떨어져 나가면 묶인 값도 비므로 미리 적어 둔다.</summary>
    private sealed class Place
    {
        private readonly Control control;
        private readonly object? tag;
        private readonly List<Visual> ancestors;
        /// <summary>그것이 든 목록마다, Tag 가 같은 것 가운데 몇 번째인지. Tag 를 두지 않은 것끼리는 놓인 차례가 된다.</summary>
        private readonly List<(ItemsControl List, int Index)> lists;

        public Place(Control control, TopLevel window)
        {
            this.control = control;
            tag = control.Tag;
            var button = control as Button;
            Command = button?.Command;
            Twin = Command is null ? null : window.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(item => item != button && item.IsEffectivelyVisible && item.Command == Command && Equals(item.CommandParameter, button!.CommandParameter));
            ancestors = [.. control.GetVisualAncestors()];
            lists = [.. ancestors.OfType<ItemsControl>().Select(list => (list, Alike(list).IndexOf(control)))];
        }

        public event EventHandler<VisualTreeAttachmentEventArgs>? Detached
        {
            add => control.DetachedFromVisualTree += value;
            remove => control.DetachedFromVisualTree -= value;
        }

        public ICommand? Command { get; }

        public bool IsPressed { get; set; }

        /// <summary>같은 일을 하는 다른 버튼. 안내의 다시 받기라면 탭 줄의 새로고침이다. 또 실패하면 안내의 버튼이 다시 나와 섞이므로 누르기 전에 찾아 둔다.</summary>
        public Button? Twin { get; }

        /// <summary>꺼졌더라도 화면에 있다.</summary>
        public bool IsShown => control.IsEffectivelyVisible && control.IsAttachedToVisualTree();

        public static bool IsAvailable(Control control) => control is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } && control.IsAttachedToVisualTree();

        public Control? Find()
        {
            if (IsAvailable(control)) return control;
            // 누르지 않았는데 꺼진 버튼은 곧 다시 켜진다. 옆 버튼으로 옮기면 다음에 누르는 것이 달라진다.
            if (!IsPressed && IsShown) return null;
            var (list, index) = lists.FirstOrDefault(item => item.List.IsAttachedToVisualTree());
            if (list is not null && Alike(list).ElementAtOrDefault(index) is { } same && IsAvailable(same)) return same;
            return ancestors.OfType<Control>().Where(ancestor => GetIsGroup(ancestor) && ancestor.IsAttachedToVisualTree())
                .Select(group => group.GetVisualDescendants().OfType<Button>().Where(IsAvailable).ToList())
                .Where(near => near.Count > 0)
                .Select(near => near.Find(item => item.Classes.Contains("selected")) ?? near[0])
                .FirstOrDefault();
        }

        private List<Control> Alike(ItemsControl list) =>
            [.. list.GetVisualDescendants().OfType<Control>().Where(item => (control is Button ? item is Button : item is ComboBox) && Equals(item.Tag, tag))];
    }
}
