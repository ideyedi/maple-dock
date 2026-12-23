using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MapleDock.App.Characters;

/// <summary>내 캐릭터 그림. 원본은 둘레가 넓게 비어 있고 장비에 따라 캐릭터가 차지하는 크기가 달라, 비치지 않는 곳을 재어 쓴다.</summary>
internal static class CharacterSprite
{
    /// <summary>300×300 원본에서 발바닥이 있는 줄. 장비가 달라도 같고, 칼끝이나 날개는 이보다 아래로 내려가기도 한다.</summary>
    public const int Feet = 200;

    // 이보다 옅은 점은 그림자나 번진 가장자리로 본다.
    private const byte Faint = 24;

    /// <summary>캐릭터가 그려진 자리(원본 픽셀). 모두 비치는 그림이면 null.</summary>
    public static PixelRect? Body(Bitmap image)
    {
        var (width, height) = (image.PixelSize.Width, image.PixelSize.Height);
        using var copy = new WriteableBitmap(image.PixelSize, image.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = copy.Lock();
        image.CopyPixels(buffer);
        var row = new byte[width * 4];
        var (left, top, right, bottom) = (width, height, -1, -1);
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes, row, 0, row.Length);
            for (var x = 0; x < width; x++)
            {
                if (row[x * 4 + 3] < Faint) continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x));
                (top, bottom) = (Math.Min(top, y), y);
            }
        }
        return right < 0 ? null : new PixelRect(left, top, right - left + 1, bottom - top + 1);
    }
}
