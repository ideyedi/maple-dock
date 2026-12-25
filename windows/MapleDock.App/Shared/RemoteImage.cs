using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace MapleDock.App.Shared;

/// <summary>주소의 그림을 보인다. 받은 그림은 메모리에만 두고 디스크에 남기지 않는다.</summary>
public sealed class RemoteImage : Image
{
    public static readonly StyledProperty<Uri?> AddressProperty = AvaloniaProperty.Register<RemoteImage, Uri?>(nameof(Address));

    public static readonly DirectProperty<RemoteImage, bool> IsMissingProperty =
        AvaloniaProperty.RegisterDirect<RemoteImage, bool>(nameof(IsMissing), image => image.IsMissing);

    private const int MaxBody = 5 * 1024 * 1024;
    /// <summary>카드 한 화면(48명이면 98장쯤)과 한 명의 탭(136장쯤)이 함께 들어간다.</summary>
    private const int MaxCached = 300;

    /// <summary>오래 안 쓴 것이 앞이다. 화면 스레드에서만 만진다.</summary>
    private static readonly OrderedDictionary<Uri, Task<Bitmap?>> Cache = [];

    /// <summary>시험할 때 네트워크를 쓰지 않도록 바꿔 끼운다.</summary>
    internal static HttpClient Client { get; set; } = CreateClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false });

    /// <summary>보스 얼굴이 든 공지 그림이 4MB 를 넘어, 느린 회선에서도 끝나게 1분을 준다.</summary>
    internal static HttpClient CreateClient(HttpMessageHandler handler) =>
        new(handler) { Timeout = TimeSpan.FromMinutes(1), MaxResponseContentBufferSize = MaxBody };

    public Uri? Address
    {
        get => GetValue(AddressProperty);
        set => SetValue(AddressProperty, value);
    }

    /// <summary>주소가 없거나 그림을 받지 못했다. 받는 동안에는 false.</summary>
    public bool IsMissing
    {
        get;
        private set => SetAndRaise(IsMissingProperty, ref field, value);
    } = true;

    // Image 의 스타일을 그대로 쓴다.
    protected override Type StyleKeyOverride => typeof(Image);

    protected override async void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != AddressProperty) return;
        Source = null;
        IsMissing = Address is null;
        if (Address is not { } address) return;
        var bitmap = await Load(address);
        // 받는 사이에 다른 주소로 바뀌었으면 버린다.
        if (Address != address) return;
        Source = bitmap;
        IsMissing = bitmap is null;
    }

    private static async Task<Bitmap?> Load(Uri address)
    {
        if (!Cache.Remove(address, out var loading))
        {
            // 화면에 떠 있는 그림은 화면이 들고 있어 빼도 사라지지 않는다.
            if (Cache.Count >= MaxCached) Cache.RemoveAt(0);
            loading = FetchBitmap(address);
        }
        Cache.Add(address, loading);
        var bitmap = await loading;
        // 실패한 것은 다음에 다시 받는다.
        if (bitmap is null) Cache.Remove(address);
        return bitmap;
    }

    /// <summary>주소는 서버 응답에서 온다. 응답이 잘못돼도 다른 곳에 접속하지 않게 넥슨의 https 주소만 받고, 다른 주소로 돌리는 응답은 따라가지 않는다.</summary>
    internal static async Task<byte[]?> FetchBytes(Uri address)
    {
        if (address.Scheme != Uri.UriSchemeHttps || !IsNexon(address.IdnHost)) return null;
        try
        {
            return await Client.GetByteArrayAsync(address);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static async Task<Bitmap?> FetchBitmap(Uri address)
    {
        if (await FetchBytes(address) is not { } body) return null;
        try
        {
            return new Bitmap(new MemoryStream(body));
        }
        catch (Exception)
        {
            // 그림이 없어도 화면은 그대로 쓸 수 있다.
            return null;
        }
    }

    private static bool IsNexon(string host) => host == "nexon.com" || host.EndsWith(".nexon.com", StringComparison.Ordinal);
}
