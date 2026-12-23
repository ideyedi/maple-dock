using Avalonia;

namespace MapleDock.App.Characters;

/// <summary>글자 크기 1 일 때의 폭. 폭은 크기에 비례한다.</summary>
internal readonly record struct BannerText(double Name, double Affiliation, double CombatPower)
{
    // 이름 앞의 방패와 월드 이름 앞의 아이콘이 차지하는 폭.
    private const double Shield = 43;
    private const double World = 20;

    public double Width(double nameSize, double powerSize) =>
        Math.Max(Shield + Name * nameSize, Math.Max(World + Affiliation * BannerLayout.AffiliationSize, CombatPower * powerSize));
}

/// <summary>
/// 배너에서 글자, 직업 일러스트, 내 캐릭터가 겹치지 않는 자리. 배너 폭과 글자 폭만으로 정한다.
/// 자리가 모자라면 일러스트를 오른쪽 밖으로 밀고, 그다음 내 캐릭터를 줄이거나 숨기고, 그래도 얼굴이 가려지면 위아래로 나눈다.
/// </summary>
internal sealed record BannerLayout
{
    public const double FullHeight = 250;
    public const double ThinHeight = 84;
    public const double AffiliationSize = 14;

    /// <summary>발이 닿는 높이. 배경의 풀밭이다.</summary>
    public const double Ground = 241;

    private const double PictureRatio = 782 / 642.0;
    // 일러스트 왼쪽에서 얼굴이 끝나는 곳까지의 비율. 여기까지는 보여야 한다.
    private const double Face = 0.7;
    // 내 캐릭터가 일러스트의 빈 왼쪽 아래에 겹쳐도 되는 폭과, 글자와의 사이.
    private const double BodyOverlap = 48;
    private const double Gap = 24;
    private const double MaxPush = 90;

    public required double Height { get; init; }
    public required Thickness TextMargin { get; init; }
    public required double NameSize { get; init; }
    public double PowerSize { get; init; }

    /// <summary>얼굴까지 보일 자리가 없으면 null.</summary>
    public required Rect? Illustration { get; init; }

    /// <summary>내 캐릭터가 서는 자리. 자리가 없으면 null.</summary>
    public Rect? Character { get; init; }

    /// <summary>도트가 고르게 보이도록 2배나 1배로만 그린다.</summary>
    public int CharacterZoom { get; init; }

    /// <summary>글자가 끝나는 곳. 흰 막은 여기까지 짙다.</summary>
    public required double TextRight { get; init; }

    /// <summary>일러스트는 위에, 글자는 아래에 두는가. 이때만 흰 막을 일러스트 위에 깐다.</summary>
    public bool IsStacked { get; init; }

    /// <param name="character">내 캐릭터가 차지하는 원본 크기. 그림이 없으면 null.</param>
    public static BannerLayout Full(double width, BannerText text, PixelSize? character)
    {
        var isNarrow = width < 600;
        var powerSize = isNarrow ? 34.0 : 44.0;
        const double textLeft = 28;
        var textRight = textLeft + text.Width(30, powerSize);
        var size = Picture(isNarrow ? 240 : 326);
        var rest = width - 26 - size.Width;
        var left = Math.Max(rest, textRight);
        Rect? place = null;
        var zoom = 2;
        for (; zoom > 0 && character is { } body && !isNarrow; zoom--)
        {
            var drawn = new Size(body.Width * zoom, body.Height * zoom);
            var roomy = Math.Max(rest, textRight + Gap + drawn.Width - BodyOverlap);
            if (drawn.Height > Ground || roomy - rest > MaxPush) continue;
            left = roomy;
            place = new Rect(new Point(Math.Round(Math.Max(textRight + Gap, left - drawn.Width - Gap)), Ground - drawn.Height), drawn);
            break;
        }
        return width < 480 || HidesFace(width, left, size)
            ? Stacked(width, text)
            : new BannerLayout
            {
                Height = FullHeight,
                TextMargin = new Thickness(textLeft, 0, 28, 24),
                NameSize = 30,
                PowerSize = powerSize,
                Illustration = new Rect(new Point(left, isNarrow ? 10 : -22), size),
                Character = place,
                CharacterZoom = zoom,
                TextRight = textRight,
            };
    }

    public static BannerLayout Thin(double width, BannerText text)
    {
        const double textLeft = 22;
        var textRight = Math.Min(textLeft + text.Width(22, 0), width - textLeft);
        var illustration = Beside(270, -48) ?? Beside(200, -26);
        return new BannerLayout
        {
            Height = ThinHeight,
            TextMargin = new Thickness(textLeft, 0, textLeft, 13),
            NameSize = 22,
            Illustration = illustration,
            TextRight = textRight,
        };

        Rect? Beside(double height, double top)
        {
            var size = Picture(height);
            var left = Math.Max(width - 20 - size.Width, textRight);
            return HidesFace(width, left, size) ? null : new Rect(new Point(left, top), size);
        }
    }

    /// <summary>일러스트는 오른쪽 위에, 글자는 아래에 둔다.</summary>
    private static BannerLayout Stacked(double width, BannerText text)
    {
        var size = Picture(200);
        return new BannerLayout
        {
            Height = FullHeight,
            TextMargin = new Thickness(20, 0, 20, 14),
            NameSize = 26,
            PowerSize = Math.Min(34, Math.Max(24, (width - 40) / Math.Max(1, text.CombatPower))),
            Illustration = new Rect(new Point(width - size.Width + 10, -4), size),
            TextRight = width,
            IsStacked = true,
        };
    }

    private static Size Picture(double height) => new(height * PictureRatio, height);

    private static bool HidesFace(double width, double left, Size size) => left + size.Width * Face > width;
}
