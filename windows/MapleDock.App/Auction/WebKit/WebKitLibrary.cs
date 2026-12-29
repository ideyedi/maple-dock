using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MapleDock.App.Auction.WebKit;

/// <summary>옥션 웹뷰를 갖고 있는 Swift 라이브러리(`AuctionLibrary.swift`). 모두 화면 스레드에서 부른다.</summary>
[SupportedOSPlatform("macos")]
internal sealed class WebKitLibrary
{
    private const string Library = "MapleDockWeb";

    // 라이브러리가 계속 부르므로 앱이 떠 있는 동안 붙잡아 둔다.
    private readonly MovedCallback moved;
    private readonly ChangedCallback unreachable;
    private readonly ChangedCallback leftover;
    private readonly ClearedCallback cleared = OnCleared;

    /// <param name="cookieService">로그인 쿠키를 보관할 키체인 이름.</param>
    public WebKitLibrary(string cookieService)
    {
        moved = address =>
        {
            // Swift 가 부르는 자리라 여기서 예외가 나면 앱이 꺼진다.
            if (Uri.TryCreate(address, UriKind.Absolute, out var parsed)) Moved?.Invoke(parsed);
        };
        unreachable = value => UnreachableChanged?.Invoke(value);
        leftover = value => LeftoverChanged?.Invoke(value);
        Start(cookieService, moved, unreachable, leftover);
    }

    private delegate void MovedCallback([MarshalAs(UnmanagedType.LPUTF8Str)] string address);
    private delegate void ChangedCallback([MarshalAs(UnmanagedType.U1)] bool value);
    private delegate void ClearedCallback(nint request, [MarshalAs(UnmanagedType.U1)] bool succeeded);

    /// <summary>열린 페이지의 서버가 바뀌었다. 주소에는 로그인 정보가 실릴 수 있어 서버 이름까지만 온다.</summary>
    public event Action<Uri>? Moved;

    /// <summary>연결하지 못해 보일 페이지가 없거나, 페이지가 다시 열렸다.</summary>
    public event Action<bool>? UnreachableChanged;

    /// <summary>로그인 유지를 껐지만 보관한 것이 키체인에 남았거나, 풀렸다.</summary>
    public event Action<bool>? LeftoverChanged;

    /// <summary>넥슨 세션 쿠키를 키체인에 보관할지. 끄면 보관한 것도 지운다.</summary>
    public bool KeepsLogin
    {
        get => IsKeepingLogin();
        set => KeepLogin(value);
    }

    /// <summary>웹뷰(NSView). 라이브러리가 주인이라 놓지 않는다.</summary>
    [DllImport(Library, EntryPoint = "auction_view")]
    public static extern nint View();

    [DllImport(Library, EntryPoint = "auction_open")]
    public static extern void Open([MarshalAs(UnmanagedType.LPUTF8Str)] string address);

    [DllImport(Library, EntryPoint = "auction_back")]
    public static extern void Back();

    [DllImport(Library, EntryPoint = "auction_reload")]
    public static extern void Reload();

    /// <summary>쿠키, 사이트 자료, 키체인에 보관한 로그인을 모두 지운다.</summary>
    public Task ClearAsync()
    {
        var finished = new TaskCompletionSource();
        Clear(GCHandle.ToIntPtr(GCHandle.Alloc(finished)), cleared);
        return finished.Task;
    }

    private static void OnCleared(nint request, bool succeeded)
    {
        var handle = GCHandle.FromIntPtr(request);
        var finished = (TaskCompletionSource)handle.Target!;
        handle.Free();
        if (succeeded) finished.SetResult();
        else finished.SetException(new IOException("보관한 로그인을 키체인에서 지우지 못했습니다."));
    }

    [DllImport(Library, EntryPoint = "auction_keeps_login")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool IsKeepingLogin();

    [DllImport(Library, EntryPoint = "auction_keep_login")]
    private static extern void KeepLogin([MarshalAs(UnmanagedType.U1)] bool keeps);

    [DllImport(Library, EntryPoint = "auction_start")]
    private static extern void Start([MarshalAs(UnmanagedType.LPUTF8Str)] string cookieService, MovedCallback moved, ChangedCallback unreachable, ChangedCallback leftover);

    [DllImport(Library, EntryPoint = "auction_clear")]
    private static extern void Clear(nint request, ClearedCallback done);
}
