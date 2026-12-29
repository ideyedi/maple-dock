using Avalonia;

namespace MapleDock.App.Characters;

/// <summary>글자 크기 1 일 때의 폭. 폭은 크기에 비례한다.</summary>
/// <param name="Note">앞의 가운뎃점까지 센 조회 시각. 없으면 0.</param>
/// <param name="Dps">전투력 아래의 한 줄. 없으면 0.</param>
internal readonly record struct BannerText(double Name, double Affiliation, double CombatPower, double Note = 0, double Dps = 0)
{
    // 이름 앞의 방패와 월드 이름 앞의 아이콘이 차지하는 폭.
    private const double Shield = 43;
    private const double World = 20;
    // 예상 DPS 옆의 물음표가 차지하는 폭.
    private const double Help = 26;

    public double Width(double nameSize, double powerSize, bool isNoteBelow = false)
    {
        var affiliation = isNoteBelow ? Math.Max(Affiliation, Note) : Affiliation + Note;
        var dps = Dps > 0 ? Dps * BannerLayout.DpsSize + Help : 0;
        return new[] { Shield + Name * nameSize, World + affiliation * BannerLayout.AffiliationSize, CombatPower * powerSize, dps }.Max();
    }
}

/// <summary>
/// 배너에서 글자, 직업 일러스트, 내 캐릭터의 자리. 배너 폭과 글자 폭, 두 그림의 모양으로 정한다.
/// 글자는 아무것도 가리지 않고, 내 캐릭터는 일러스트 앞에 서되 얼굴은 가리지 않는다.
/// 자리가 모자라면 일러스트를 오른쪽 밖으로 밀고, 그다음 조회 시각을 아랫줄로 내리고, 그다음 내 캐릭터를 숨기고, 그래도 일러스트의 얼굴이 잘리면 위아래로 나눈다.
/// </summary>
internal sealed record BannerLayout
{
    public const double FullHeight = 250;
    public const double ThinHeight = 84;
    public const double AffiliationSize = 14;
    public const double DpsSize = 14;

    /// <summary>내 캐릭터의 발이 닿는 높이. 배경의 풀밭이다.</summary>
    public const double Ground = 232;

    /// <summary>내 캐릭터는 도트가 고르게 보이도록 원본의 정확히 2배로만 그린다.</summary>
    public const int CharacterZoom = 2;

    private const double PictureRatio = 782 / 642.0;
    // 얼굴 가운데에서 머리 옆까지의 폭. 일러스트 폭에 대한 비율이다.
    private const double HalfFace = 0.14;
    private const double Gap = 24;
    // 위아래로 나눌 때 얼굴이 이보다 낮으면 흰 막에 가려진다.
    private const double StackedFace = 64;
    // 위아래로 나눈 배너는 글자 위에 얼굴이 있어, 아랫줄에 둔 조회 시각과 DPS 한 줄만큼 높인다.
    private const double NoteLine = 20;
    private const double DpsLineHeight = 22;
    // 내 캐릭터를 세우려고 일러스트를 오른쪽으로 밀 수 있는 폭.
    private const double MaxPush = 120;

    public required double Height { get; init; }
    public required Thickness TextMargin { get; init; }
    public required double NameSize { get; init; }
    public double PowerSize { get; init; }

    /// <summary>얼굴까지 보일 자리가 없으면 null.</summary>
    public required Rect? Illustration { get; init; }

    /// <summary>내 캐릭터의 보이는 부분이 놓이는 자리. 위아래는 배너를 조금 벗어날 수 있다. 자리가 없으면 null.</summary>
    public Rect? Character { get; init; }

    /// <summary>글자가 끝나는 곳. 흰 막은 여기까지 짙다.</summary>
    public required double TextRight { get; init; }

    /// <summary>일러스트는 위에, 글자는 아래에 두는가. 이때만 흰 막을 일러스트 위에 깐다.</summary>
    public bool IsStacked { get; init; }

    /// <summary>조회 시각을 월드와 직업의 아랫줄에 두는가.</summary>
    public bool IsNoteBelow { get; init; }

    /// <param name="face">일러스트에서 얼굴의 가운데(<see cref="Shared.MapleImage.JobFace"/>).</param>
    /// <param name="character">원본에서 내 캐릭터의 보이는 부분. 그림이 없으면 null.</param>
    public static BannerLayout Full(double width, BannerText text, Point face, PixelRect? character)
    {
        if (width < 480) return Stacked(width, text, face);
        var wide = Wide(width, text, face, character, isNoteBelow: false);
        var below = text.Note > 0 ? Wide(width, text, face, character, isNoteBelow: true) : null;
        return (wide?.Character is null && below?.Character is not null ? below : wide ?? below) ?? Stacked(width, text, face);
    }

    /// <summary>글자, 내 캐릭터, 일러스트를 옆으로 나란히 둔다. 일러스트의 얼굴이 잘리면 null.</summary>
    private static BannerLayout? Wide(double width, BannerText text, Point face, PixelRect? character, bool isNoteBelow)
    {
        var isNarrow = width < 600;
        var powerSize = isNarrow ? 34.0 : 44.0;
        const double textLeft = 28;
        var textRight = textLeft + text.Width(30, powerSize, isNoteBelow);
        var size = Picture(isNarrow ? 240 : 326);
        var rest = width - 26 - size.Width;
        var left = Math.Max(rest, textRight);
        Rect? place = null;
        if (character is { } body && !isNarrow)
        {
            var from = textRight + Gap;
            var drawn = new Size(body.Width * CharacterZoom, body.Height * CharacterZoom);
            var roomy = Math.Max(rest, from + drawn.Width - (face.X - HalfFace) * size.Width);
            if (roomy - rest <= MaxPush && !HidesFace(width, roomy, size, face))
            {
                left = Math.Max(roomy, textRight);
                var top = Ground - (CharacterSprite.Feet - body.Y) * CharacterZoom;
                place = new Rect(new Point(Math.Round(Math.Max(from, left - drawn.Width - Gap)), top), drawn);
            }
        }
        return HidesFace(width, left, size, face)
            ? null
            : new BannerLayout
            {
                Height = FullHeight,
                TextMargin = new Thickness(textLeft, 0, 28, 24),
                NameSize = 30,
                PowerSize = powerSize,
                Illustration = new Rect(new Point(left, isNarrow ? 10 : -22), size),
                Character = place,
                TextRight = textRight,
                IsNoteBelow = isNoteBelow,
            };
    }

    public static BannerLayout Thin(double width, BannerText text, Point face)
    {
        const double textLeft = 22;
        var textRight = Math.Min(textLeft + text.Width(22, 0), width - textLeft);
        var illustration = Beside(270) ?? Beside(200);
        return new BannerLayout
        {
            Height = ThinHeight,
            TextMargin = new Thickness(textLeft, 0, textLeft, 13),
            NameSize = 22,
            Illustration = illustration,
            TextRight = textRight,
        };

        Rect? Beside(double height)
        {
            var size = Picture(height);
            var left = Math.Max(width - 20 - size.Width, textRight);
            return HidesFace(width, left, size, face) ? null : new Rect(new Point(left, ThinHeight / 2 - face.Y * height), size);
        }
    }

    /// <summary>일러스트는 오른쪽 위에, 글자는 아래에 둔다.</summary>
    private static BannerLayout Stacked(double width, BannerText text, Point face)
    {
        var size = Picture(200);
        var isNoteBelow = text.Note > 0;
        return new BannerLayout
        {
            Height = FullHeight + (isNoteBelow ? NoteLine : 0) + (text.Dps > 0 ? DpsLineHeight : 0),
            TextMargin = new Thickness(20, 0, 20, 14),
            NameSize = 26,
            PowerSize = Math.Min(34, Math.Max(24, (width - 40) / Math.Max(1, text.CombatPower))),
            Illustration = new Rect(new Point(width - size.Width + 10, Math.Min(-4, StackedFace - face.Y * size.Height)), size),
            TextRight = width,
            IsStacked = true,
            IsNoteBelow = isNoteBelow,
        };
    }

    private static Size Picture(double height) => new(height * PictureRatio, height);

    private static bool HidesFace(double width, double left, Size size, Point face) => left + size.Width * (face.X + HalfFace) > width;
}
