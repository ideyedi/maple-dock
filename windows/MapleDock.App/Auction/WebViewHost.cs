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
    /// <summary>이 시간 안에 이만큼 넘게 되살려야 하면 그만두고 알린다.</summary>
    private static readonly TimeSpan RecoveryWindow = TimeSpan.FromMinutes(1);
    private const int MaxRecoveries = 3;

    private readonly List<DateTimeOffset> recoveries = [];
    private TaskCompletionSource<CoreWebView2> ready = new();
    private CoreWebView2Controller? controller;
    private IntPtr parent;
    private Uri? current;
    private Window? window;
    private bool isDestroyed;

    public Control View => this;

    public event Action<Uri>? Moved;

    /// <summary>연결하지 못하면 WebView2 의 기본 오류 페이지가 보이므로 알리지 않는다.</summary>
    public event Action<bool>? UnreachableChanged { add { } remove { } }

    /// <summary>WebView2 를 만들지 못했거나, 되살려도 거듭 멈춘다.</summary>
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

    /// <summary>브라우저 프로세스. 시험에서 멈춘 상황을 만들 때 쓴다.</summary>
    internal uint? BrowserProcessId => controller?.CoreWebView2.BrowserProcessId;

    public async Task ClearDataAsync() => await (await ready.Task).Profile.ClearBrowsingDataAsync();

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var handle = base.CreateNativeControlCore(parent);
        this.parent = handle.Handle;
        _ = PrepareAsync(ready);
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

    /// <param name="ready">이번에 만드는 것을 기다리는 쪽. 되살릴 때마다 새것이다.</param>
    /// <param name="attempts">멈춘 브라우저가 자료 폴더를 아직 놓지 않았으면 잠깐 뒤에 다시 만든다.</param>
    private async Task PrepareAsync(TaskCompletionSource<CoreWebView2> ready, int attempts = 1)
    {
        try
        {
            CoreWebView2Controller created;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var environment = await CoreWebView2Environment.CreateAsync(null, dataFolder);
                    created = await environment.CreateCoreWebView2ControllerAsync(parent);
                    break;
                }
                catch (Exception) when (attempt < attempts && !isDestroyed)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(400 * attempt));
                }
            }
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
            // 옥션에는 받을 파일이 없다. Mac 의 웹뷰도 내려받지 않는다.
            web.DownloadStarting += (_, download) => download.Cancel = true;
            // 로그인한 페이지에 코드를 붙여 넣게 하는 속임수를 막는다.
            web.Settings.AreDevToolsEnabled = false;
            web.SourceChanged += (_, _) =>
            {
                current = new Uri(web.Source);
                Moved?.Invoke(current);
            };
            web.ProcessFailed += OnProcessFailed;
            created.IsVisible = IsEffectivelyVisible;
            Resize();
            ready.TrySetResult(web);
        }
        catch (Exception error)
        {
            ready.TrySetException(error);
        }
    }

    /// <summary>브라우저나 페이지 프로세스가 죽으면 화면이 빈 채로 남는다. 보던 주소로 되살린다.</summary>
    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs failure)
    {
        if (isDestroyed) return;
        var restarts = failure.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited;
        // 그 밖의 프로세스(GPU 등)는 WebView2 가 스스로 다시 띄운다.
        // 멈춘 페이지는 건드리지 않는다. 잠깐 멈춘 것일 수 있고, 새로 고치면 쓰던 내용이 사라진다. 도구 막대의 새로고침이 있다.
        if (!restarts && failure.ProcessFailedKind != CoreWebView2ProcessFailedKind.RenderProcessExited) return;

        var now = DateTimeOffset.UtcNow;
        recoveries.RemoveAll(time => now - time > RecoveryWindow);
        recoveries.Add(now);
        if (recoveries.Count > MaxRecoveries)
        {
            // 닫은 컨트롤러는 건드리면 예외가 난다. 배치나 창 이동이 다시 부르지 않게 놓는다.
            if (restarts)
            {
                controller?.Close();
                controller = null;
            }
            Failed?.Invoke(new InvalidOperationException("WebView2 가 거듭 멈췄습니다."));
            return;
        }
        if (!restarts)
        {
            controller?.CoreWebView2.Reload();
            return;
        }

        // 브라우저가 죽으면 컨트롤러를 닫고 새로 만들어야 한다. 로그인은 자료 폴더에 남아 있다.
        var address = current;
        controller?.Close();
        controller = null;
        ready = new();
        _ = PrepareAsync(ready, attempts: 4);
        if (address is not null) Open(address);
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
