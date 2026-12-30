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
/// 자리가 모자라면 일러스트를 오른쪽 밖으로 밀고, 그다음 조회 시각을 아랫줄로 내리고, 그다음 일러스트와 전투력을 줄이고, 그다음 내 캐릭터를 글자 위에 작게 세운다. 그래도 일러스트의 얼굴이 잘리면 위아래로 나눈다.
/// </summary>
internal sealed record BannerLayout
{
    public const double FullHeight = 250;
    public const double ThinHeight = 84;
    public const double AffiliationSize = 14;
    public const double DpsSize = 14;

    /// <summary>글자 옆에 선 내 캐릭터의 발이 닿는 높이. 배경의 풀밭이다. 배너를 높이면 그만큼 내려간다.</summary>
    public const double Ground = 232;

    private const double PictureRatio = 782 / 642.0;
    // 얼굴 가운데에서 머리 옆까지의 폭. 일러스트 폭에 대한 비율이다.
    private const double HalfFace = 0.14;
    private const double Gap = 24;
    // 위아래로 나눌 때 얼굴이 이보다 낮으면 흰 막에 가려진다.
    private const double StackedFace = 64;
    // 좁은 배너는 글자 위에 얼굴이나 내 캐릭터가 있어, 아랫줄에 둔 조회 시각과 DPS 한 줄만큼 높인다.
    private const double NoteLine = 20;
    private const double DpsLineHeight = 26;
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

    /// <summary>내 캐릭터를 원본의 몇 배로 그리는가. 도트가 고르게 보이도록 정확히 2배이고, 글자 위에 세울 때만 1배다.</summary>
    public int CharacterZoom { get; init; }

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
        if (width < 480) return Stacked(width, text, face, character);
        if (width >= 600)
        {
            var wide = SideBySide(width, text, face, character, isNarrow: false);
            if (wide?.Character is not null || character is null) return wide ?? Stacked(width, text, face, character);
        }
        return SideBySide(width, text, face, character, isNarrow: true) switch
        {
            null => Stacked(width, text, face, character),
            { Character: null } narrow => narrow.WithCharacterAbove(28, 88, face, character),
            var narrow => narrow,
        };
    }

    /// <summary>글자, 내 캐릭터, 일러스트를 옆으로 나란히 둔다. 조회 시각은 아랫줄로 내려야 내 캐릭터나 얼굴의 자리가 날 때만 내린다. 일러스트의 얼굴이 잘리면 null.</summary>
    private static BannerLayout? SideBySide(double width, BannerText text, Point face, PixelRect? character, bool isNarrow)
    {
        var beside = SideBySide(width, text, face, character, isNarrow, isNoteBelow: false);
        var below = text.Note > 0 ? SideBySide(width, text, face, character, isNarrow, isNoteBelow: true) : null;
        return beside?.Character is null && below?.Character is not null ? below : beside ?? below;
    }

    private static BannerLayout? SideBySide(double width, BannerText text, Point face, PixelRect? character, bool isNarrow, bool isNoteBelow)
    {
        var powerSize = isNarrow ? 34.0 : 44.0;
        var lift = isNarrow ? Lift(text, isNoteBelow) : 0;
        const int zoom = 2;
        const double textLeft = 28;
        var textRight = textLeft + text.Width(30, powerSize, isNoteBelow);
        var size = Picture(isNarrow ? 240 : 326);
        var rest = width - 26 - size.Width;
        var left = Math.Max(rest, textRight);
        Rect? place = null;
        if (character is { } body)
        {
            var from = textRight + Gap;
            var drawn = new Size(body.Width * zoom, body.Height * zoom);
            var roomy = Math.Max(rest, from + drawn.Width - (face.X - HalfFace) * size.Width);
            if (roomy - rest <= MaxPush && !HidesFace(width, roomy, size, face))
            {
                left = Math.Max(roomy, textRight);
                var top = Ground + lift - (CharacterSprite.Feet - body.Y) * zoom;
                place = new Rect(new Point(Math.Round(Math.Max(from, left - drawn.Width - Gap)), top), drawn);
            }
        }
        return HidesFace(width, left, size, face)
            ? null
            : new BannerLayout
            {
                Height = FullHeight + lift,
                TextMargin = new Thickness(textLeft, 0, 28, 24),
                NameSize = 30,
                PowerSize = powerSize,
                Illustration = new Rect(new Point(left, isNarrow ? 10 + lift : -22), size),
                Character = place,
                CharacterZoom = zoom,
                TextRight = textRight,
                IsNoteBelow = isNoteBelow,
            };
    }

    /// <summary>글자 위의 빈 곳에 내 캐릭터를 원본 크기로 세운다. 일러스트의 얼굴을 가릴 만큼 넓으면 세우지 않는다.</summary>
    /// <param name="ground">발이 닿는 높이. 글자는 이 아래에 있다.</param>
    private BannerLayout WithCharacterAbove(double left, double ground, Point face, PixelRect? character) =>
        character is not { } body || Illustration is not { } picture || left + body.Width > picture.X + (face.X - HalfFace) * picture.Width
            ? this
            : this with { Character = new Rect(left, ground - (CharacterSprite.Feet - body.Y), body.Width, body.Height), CharacterZoom = 1 };

    /// <summary>좁은 배너를 높이는 만큼.</summary>
    private static double Lift(BannerText text, bool isNoteBelow) => (isNoteBelow ? NoteLine : 0) + (text.Dps > 0 ? DpsLineHeight : 0);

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
    private static BannerLayout Stacked(double width, BannerText text, Point face, PixelRect? character)
    {
        var size = Picture(200);
        var isNoteBelow = text.Note > 0;
        return new BannerLayout
        {
            Height = FullHeight + Lift(text, isNoteBelow),
            TextMargin = new Thickness(20, 0, 20, 14),
            NameSize = 26,
            PowerSize = Math.Min(34, Math.Max(24, (width - 40) / Math.Max(1, text.CombatPower))),
            Illustration = new Rect(new Point(width - size.Width + 10, Math.Min(-4, StackedFace - face.Y * size.Height)), size),
            TextRight = width,
            IsStacked = true,
            IsNoteBelow = isNoteBelow,
        }.WithCharacterAbove(20, 96, face, character);
    }

    private static Size Picture(double height) => new(height * PictureRatio, height);

    private static bool HidesFace(double width, double left, Size size, Point face) => left + size.Width * (face.X + HalfFace) > width;
}
