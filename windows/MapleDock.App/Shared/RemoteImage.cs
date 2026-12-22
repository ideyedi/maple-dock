using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace MapleDock.App.Shared;

/// <summary>주소의 그림을 보인다. 받은 그림은 메모리에만 두고 디스크에 남기지 않는다.</summary>
public sealed class RemoteImage : Image
{
    public static readonly StyledProperty<Uri?> AddressProperty = AvaloniaProperty.Register<RemoteImage, Uri?>(nameof(Address));

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly Dictionary<Uri, Task<Bitmap?>> Cache = [];

    /// <summary>시험할 때 네트워크를 쓰지 않도록 바꿔 끼운다.</summary>
    internal static Func<Uri, Task<byte[]>> Fetch { get; set; } = address => Client.GetByteArrayAsync(address);

    public Uri? Address
    {
        get => GetValue(AddressProperty);
        set => SetValue(AddressProperty, value);
    }

    // Image 의 스타일을 그대로 쓴다.
    protected override Type StyleKeyOverride => typeof(Image);

    protected override async void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != AddressProperty) return;
        Source = null;
        if (Address is not { } address) return;
        var bitmap = await Load(address);
        // 받는 사이에 다른 주소로 바뀌었으면 버린다.
        if (Address == address) Source = bitmap;
    }

    private static async Task<Bitmap?> Load(Uri address)
    {
        if (!Cache.TryGetValue(address, out var loading)) Cache[address] = loading = FetchBitmap(address);
        var bitmap = await loading;
        // 실패한 것은 다음에 다시 받는다.
        if (bitmap is null) Cache.Remove(address);
        return bitmap;
    }

    private static async Task<Bitmap?> FetchBitmap(Uri address)
    {
        try
        {
            return new Bitmap(new MemoryStream(await Fetch(address)));
        }
        catch (Exception)
        {
            // 그림이 없어도 화면은 그대로 쓸 수 있다.
            return null;
        }
    }
}
