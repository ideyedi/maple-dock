using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace MapleDock.App.Shared;

/// <summary>보스 얼굴. Open API 가 주지 않아 메이플스토리 홈페이지의 공지 그림에서 얼굴만 잘라 쓴다. 파일은 앱에 넣지 않는다.</summary>
internal static class BossArt
{
    /// <summary>챌린저스 시즌2 공지(2025-10-23). 게임의 보스 창 아이콘 22개가 40픽셀 간격으로 놓여 있다. 금색 테두리 안쪽만 쓴다.</summary>
    private const string Board = "2025/1023_board/3780C16A9F9A95C7.png";

    private static readonly string[] BoardOrder =
    [
        "시그너스", "자쿰", "힐라", "핑크빈", "피에르", "반반",
        "블러디퀸", "매그너스", "벨룸", "파풀라투스", "스우", "데미안",
        "가디언 엔젤 슬라임", "루시드", "윌", "더스크", "진 힐라", "듄켈",
        "검은 마법사", "선택받은 세렌", "감시자 칼로스", "카링",
    ];

    /// <summary>위의 공지 뒤에 나온 보스는 저마다의 소개 그림에서 자른다.</summary>
    private static readonly Dictionary<string, (Uri Address, PixelRect Face)> Faces = new()
    {
        ["최초의 대적자"] = (At("2026/0212_destiny_DC8F1EFC4D0338C6/card_1_37195f44ca28722b.png"), new(115, 85, 130, 130)),
        ["림보"] = (At("2026/0212_destiny_DC8F1EFC4D0338C6/card_2_9bffd781cf0838c0.png"), new(97, 140, 220, 220)),
        ["발드릭스"] = (At("2026/0212_destiny_DC8F1EFC4D0338C6/card_3_4dc4d3f1dd4db0b7.png"), new(225, 75, 190, 190)),
        ["찬란한 흉성"] = (At("2025/1218_boss_E525CE871AA24A86/tab2/_cha2_9c3cd7c91df09d8f.png"), new(340, 350, 220, 220)),
        ["유피테르"] = (At("2025/1218_boss_E525CE871AA24A86/exception/_meta.jpg"), new(85, 90, 210, 210)),
        ["벨로나"] = (At("2026/0820_intro_102C2309E87231A2/exception/meta.jpg"), new(150, 60, 170, 170)),
        ["시즌 보스 힐데"] = (At("2026/1217_newBoss_AA60FF8DA2C9AD22/exception/meta.jpg"), new(130, 75, 170, 170)),
    };

    private static readonly Dictionary<Uri, Task<Dictionary<PixelRect, Bitmap>?>> Cache = [];

    static BossArt()
    {
        for (var index = 0; index < BoardOrder.Length; index++)
        {
            Faces[BoardOrder[index]] = (At(Board), new(319 + 40 * (index % 6), 9702 + 40 * (index / 6), 30, 30));
        }
    }

    private static Uri At(string path) => new($"https://lwi.nexon.com/maplestory/{path}");

    /// <summary>그림이 없는 보스면 null.</summary>
    public static (Uri Address, PixelRect Face)? Find(string boss) => Faces.TryGetValue(boss, out var art) ? art : null;

    /// <summary>그림이 없거나 받지 못하면 null. 한 그림에 든 얼굴은 한 번에 잘라 두고 원본은 버린다. 화면 스레드에서 부른다.</summary>
    public static async Task<Bitmap?> Load(string boss)
    {
        if (Find(boss) is not { } art) return null;
        if (!Cache.TryGetValue(art.Address, out var loading)) Cache[art.Address] = loading = Fetch(art.Address);
        var faces = await loading;
        // 받지 못한 것은 다음에 다시 받는다. 받았는데 자를 수 없으면 비워 두고, 큰 그림을 되풀이해 받지 않는다.
        if (faces is null) Cache.Remove(art.Address);
        return faces?.GetValueOrDefault(art.Face);
    }

    private static async Task<Dictionary<PixelRect, Bitmap>?> Fetch(Uri address)
    {
        PixelRect[] faces = [.. Faces.Values.Where(art => art.Address == address).Select(art => art.Face)];
        if (await RemoteImage.FetchBytes(address) is not { } body) return null;
        var cut = await Task.Run(() => Cut(body, faces));
        return cut?.ToDictionary(face => face.Key, face => ToBitmap(face.Key.Size, face.Value)) ?? [];
    }

    private static Bitmap ToBitmap(PixelSize size, byte[] pixels)
    {
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, pinned.AddrOfPinnedObject(), size, new Vector(96, 96), size.Width * 4);
        }
        finally
        {
            pinned.Free();
        }
    }

    /// <summary>얼굴마다 BGRA 픽셀. 공지 그림은 세로로 3만 픽셀이 넘어 다 풀면 100MB 를 쓴다. PNG 는 얼굴이 있는 줄만 남긴다.</summary>
    internal static Dictionary<PixelRect, byte[]>? Cut(byte[] body, IReadOnlyList<PixelRect> faces)
    {
        try
        {
            using var data = SKData.CreateCopy(body);
            using var codec = SKCodec.Create(data);
            // 같은 주소의 그림이 다른 것으로 바뀌었으면 자를 자리가 없을 수 있다.
            if (codec is null || faces.Any(face => face.Right > codec.Info.Width || face.Bottom > codec.Info.Height)) return null;
            var (top, bottom) = (faces.Min(face => face.Y), faces.Max(face => face.Bottom));
            var whole = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var rows = new SKBitmap(whole.WithSize(whole.Width, bottom - top));
            var result = codec.StartIncrementalDecode(whole, rows.GetPixels(), rows.RowBytes, new SKCodecOptions(new SKRectI(0, top, whole.Width, bottom)));
            if (result == SKCodecResult.Success) return codec.IncrementalDecode() == SKCodecResult.Success ? Copy(rows, top) : null;

            // JPEG 는 줄을 골라 풀지 못한다. 작은 그림만 쓰므로 다 푼다.
            if (result != SKCodecResult.Unimplemented || (long)whole.Width * whole.Height > 4_000_000) return null;
            using var full = new SKBitmap(whole);
            return codec.GetPixels(whole, full.GetPixels()) == SKCodecResult.Success ? Copy(full, 0) : null;
        }
        catch (Exception)
        {
            // 그림이 없어도 화면은 그대로 쓸 수 있다.
            return null;
        }

        Dictionary<PixelRect, byte[]> Copy(SKBitmap source, int skipped) => faces.ToDictionary(face => face, face =>
        {
            var pixels = new byte[face.Width * face.Height * 4];
            for (var row = 0; row < face.Height; row++)
            {
                source.GetPixelSpan().Slice((face.Y - skipped + row) * source.RowBytes + face.X * 4, face.Width * 4).CopyTo(pixels.AsSpan(row * face.Width * 4));
            }
            return pixels;
        });
    }
}
