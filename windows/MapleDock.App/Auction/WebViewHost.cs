using System.Drawing;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Microsoft.Web.WebView2.Core;

namespace MapleDock.App.Auction;

/// <summary>웹페이지를 띄우기만 한다. 스크립트 주입, 자동 입력, UA 변경, 응답 수집은 하지 않는다.</summary>
/// <remarks>
/// OTP 가 `window.open` 팝업과 `postMessage` 로 동작한다. 새 창 요청을 앱이 처리하지 않으면 WebView2 가 팝업을 직접 띄우고
/// 원래 창과 이어 주므로 그대로 둔다. Avalonia 의 NativeWebView 는 문서마다 자기 스크립트를 넣어 쓰지 않는다.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class WebViewHost(string dataFolder) : NativeControlHost, IAuctionBrowser
{
    private readonly TaskCompletionSource<CoreWebView2> ready = new();
    private CoreWebView2Controller? controller;
    private Window? window;
    private bool isDestroyed;

    public event Action<Uri>? Moved;

    /// <summary>WebView2 를 만들지 못했다.</summary>
    public event Action<Exception>? Failed;

    /// <summary>아직 준비 중이면 준비되는 대로 연다.</summary>
    public async void Open(Uri address)
    {
        try
        {
            (await ready.Task).Navigate(address.AbsoluteUri);
        }
        catch (Exception error)
        {
            if (!isDestroyed) Failed?.Invoke(error);
        }
    }

    public void Back()
    {
        if (controller?.CoreWebView2 is { CanGoBack: true } web) web.GoBack();
    }

    public void Reload() => controller?.CoreWebView2.Reload();

    public async Task ClearDataAsync() => await (await ready.Task).Profile.ClearBrowsingDataAsync();

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var handle = base.CreateNativeControlCore(parent);
        _ = PrepareAsync(handle.Handle);
        return handle;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        isDestroyed = true;
        controller?.Close();
        controller = null;
        base.DestroyNativeControlCore(control);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutUpdated += OnLayoutUpdated;
        window = TopLevel.GetTopLevel(this) as Window;
        if (window is null) return;
        window.PositionChanged += OnWindowMoved;
        window.ScalingChanged += OnScalingChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (window is not null)
        {
            window.PositionChanged -= OnWindowMoved;
            window.ScalingChanged -= OnScalingChanged;
        }
        window = null;
        LayoutUpdated -= OnLayoutUpdated;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty) Resize();
    }

    private async Task PrepareAsync(IntPtr parent)
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, dataFolder);
            var created = await environment.CreateCoreWebView2ControllerAsync(parent);
            if (isDestroyed)
            {
                created.Close();
                ready.TrySetCanceled();
                return;
            }
            controller = created;
            var web = created.CoreWebView2;
            // 입력한 주소나 이름을 기억했다가 채워 넣지 않게 한다.
            web.Settings.IsGeneralAutofillEnabled = false;
            // 페이지가 웹 주소가 아닌 링크로 다른 프로그램을 켜지 못하게 한다.
            web.LaunchingExternalUriScheme += (_, launch) => launch.Cancel = true;
            web.SourceChanged += (_, _) => Moved?.Invoke(new Uri(web.Source));
            created.IsVisible = IsEffectivelyVisible;
            Resize();
            ready.TrySetResult(web);
        }
        catch (Exception error)
        {
            ready.TrySetException(error);
        }
    }

    private void Resize()
    {
        if (controller is null || TopLevel.GetTopLevel(this) is not { } top) return;
        var size = PixelSize.FromSize(Bounds.Size, top.RenderScaling);
        controller.Bounds = new Rectangle(0, 0, size.Width, size.Height);
    }

    // 페이지의 대화 상자와 선택 목록이 창을 따라오게 한다.
    private void OnWindowMoved(object? sender, PixelPointEventArgs e) => controller?.NotifyParentWindowPositionChanged();

    // 다른 화면에 가 있는 동안에는 WebView2 도 그리기를 쉬게 한다.
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (controller is not null && controller.IsVisible != IsEffectivelyVisible) controller.IsVisible = IsEffectivelyVisible;
    }

    private void OnScalingChanged(object? sender, EventArgs e) => Resize();
}
