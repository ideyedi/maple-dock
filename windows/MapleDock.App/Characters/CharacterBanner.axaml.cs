using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using MapleDock.App.Shared;

namespace MapleDock.App.Characters;

public sealed partial class CharacterBanner : UserControl
{
    /// <summary>받은 그림에서 캐릭터가 차지하는 자리. 그림을 받기 전에는 null.</summary>
    private PixelRect? body;

    public CharacterBanner()
    {
        InitializeComponent();
        Character.PropertyChanged += (_, change) =>
        {
            if (change.Property != Image.SourceProperty) return;
            body = Character.Source is Bitmap image ? CharacterSprite.Body(image) : null;
            Arrange(Bounds.Width);
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Arrange(Bounds.Width);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.WidthChanged) Arrange(e.NewSize.Width);
    }

    private void Arrange(double width)
    {
        if (DataContext is not BannerModel model) return;
        // 폭을 알기 전에도 높이를 정해 두어 아래 내용이 밀리지 않게 한다.
        Frame.Height = model.IsFull ? BannerLayout.FullHeight : BannerLayout.ThinHeight;
        if (width <= 0) return;

        var text = new BannerText(UnitWidth(model.Name, NameText), UnitWidth(model.Affiliation, AffiliationText), UnitWidth(model.CombatPower ?? "", CombatPowerText),
            model.Note.Length > 0 ? UnitWidth(Beside(model.Note), NoteText) : 0, UnitWidth(model.Dps?.Text ?? "", DpsText));
        var face = MapleImage.JobFace(model.Job);
        var layout = model.IsFull ? BannerLayout.Full(width, text, face, body) : BannerLayout.Thin(width, text, face);
        Frame.Height = layout.Height;
        Words.Margin = layout.TextMargin;
        NameText.FontSize = layout.NameSize;
        AffiliationText.FontSize = NoteText.FontSize = BannerLayout.AffiliationSize;
        NoteText.IsVisible = model.Note.Length > 0;
        NoteText.Text = layout.IsNoteBelow ? model.Note : Beside(model.Note);
        Grid.SetRow(NoteText, layout.IsNoteBelow ? 1 : 0);
        Grid.SetColumn(NoteText, layout.IsNoteBelow ? 0 : 2);
        Grid.SetColumnSpan(NoteText, layout.IsNoteBelow ? 3 : 1);
        DpsText.FontSize = BannerLayout.DpsSize;
        if (model.IsFull) CombatPowerText.FontSize = layout.PowerSize;

        Illustration.IsVisible = layout.Illustration is not null;
        if (layout.Illustration is { } illustration) Place(Illustration, illustration);
        Character.IsVisible = layout.Character is not null;
        if (layout.Character is { } place && body is { } drawn && Character.Source is Bitmap sprite)
        {
            const int zoom = BannerLayout.CharacterZoom;
            Place(Character, new Rect(place.X - drawn.X * zoom, place.Y - drawn.Y * zoom, sprite.PixelSize.Width * zoom, sprite.PixelSize.Height * zoom));
        }

        // 배경은 폭에 맞추고 아래쪽을 남긴다. 좁으면 높이에 맞춘다.
        var backdrop = model.Backdrop.Size;
        var height = Math.Max(layout.Height, width * backdrop.Height / backdrop.Width);
        Place(Backdrop, new Rect(0, layout.Height - height, width, height));

        Veil.Background = VeilBrush(layout, width);
        Veil.ZIndex = layout.IsStacked ? 1 : 0;
        IllustrationLayer.ZIndex = layout.IsStacked ? 0 : 1;
    }

    /// <summary>월드와 직업의 바로 옆에 이어 쓸 때의 글.</summary>
    private static string Beside(string note) => $" · {note}";

    private static void Place(Control control, Rect place)
    {
        (control.Width, control.Height) = (place.Width, place.Height);
        Canvas.SetLeft(control, place.X);
        Canvas.SetTop(control, place.Y);
    }

    /// <summary>글자 뒤를 밝게 하는 흰 막. 위아래로 나눈 배너에서는 아래에서 위로, 나머지는 왼쪽에서 오른쪽으로 옅어진다.</summary>
    private static ImmutableLinearGradientBrush VeilBrush(BannerLayout layout, double width)
    {
        static ImmutableGradientStop Stop(double offset, double opacity) => new(offset, Color.FromArgb((byte)(opacity * 255), 255, 255, 255));
        if (layout.IsStacked)
        {
            return new ImmutableLinearGradientBrush([Stop(0, 0.9), Stop(0.56, 0.85), Stop(0.74, 0)],
                startPoint: new RelativePoint(0, 1, RelativeUnit.Relative), endPoint: new RelativePoint(0, 0, RelativeUnit.Relative));
        }
        var end = Math.Min(1, layout.TextRight / width);
        return new ImmutableLinearGradientBrush([Stop(0, 0.72), Stop(end, 0.55), Stop(Math.Min(1, end + 0.22), 0)],
            startPoint: new RelativePoint(0, 0, RelativeUnit.Relative), endPoint: new RelativePoint(1, 0, RelativeUnit.Relative));
    }

    private static double UnitWidth(string text, TextBlock like)
    {
        const double size = 100;
        var typeface = new Typeface(like.FontFamily, like.FontStyle, like.FontWeight);
        return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, null).Width / size;
    }

    private void OnWriteDummy(object? sender, RoutedEventArgs e)
    {
        // 닫으면 버튼에 묶인 값이 비어, 명령은 배너의 것을 부른다.
        DpsHelpButton.Flyout?.Hide();
        (DataContext as BannerModel)?.DummyCommand?.Execute(null);
    }

    private async void OnCopySummary(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BannerModel { SummaryText: { } text }) return;
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(text);
        CopySummaryButton.Content = "요약 복사됨";
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        CopySummaryButton.Content = "요약 복사";
    }
}
