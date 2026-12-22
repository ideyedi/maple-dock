using Avalonia.Media;

namespace MapleDock.App.Shared;

/// <summary>코드에서 쓰는 테마 색. Theme.axaml 과 같은 값을 쓴다.</summary>
internal static class ThemeBrushes
{
    public static readonly IBrush Primary = new SolidColorBrush(Color.Parse("#F2F2F4"));
    public static readonly IBrush Secondary = new SolidColorBrush(Color.Parse("#A6A6AB"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#8A8A90"));
    public static readonly IBrush Surface = new SolidColorBrush(Color.Parse("#1B1B1D"));
    public static readonly IBrush Raised = new SolidColorBrush(Color.Parse("#272729"));
    public static readonly IBrush Line = new SolidColorBrush(Color.Parse("#17FFFFFF"));
    public static readonly IBrush Maple = new SolidColorBrush(Color.Parse("#F68600"));
    public static readonly IBrush Star = new SolidColorBrush(Color.Parse("#FACC4D"));
    public static readonly IBrush ChartLine = new SolidColorBrush(Color.Parse("#808080"));
    public static readonly IBrush SelectedBorder = Primary;
    public static readonly IBrush Preset1 = new SolidColorBrush(Color.Parse("#D97600"));
    public static readonly IBrush Preset2 = new SolidColorBrush(Color.Parse("#3987E5"));
    public static readonly IBrush Preset3 = new SolidColorBrush(Color.Parse("#199E70"));
    public static readonly IBrush Dim = new SolidColorBrush(Color.Parse("#5C5C62"));

    private static readonly IBrush Legendary = new SolidColorBrush(Color.Parse("#6BCC5C"));
    private static readonly IBrush Unique = new SolidColorBrush(Color.Parse("#EDC73D"));
    private static readonly IBrush Epic = new SolidColorBrush(Color.Parse("#A87DF0"));
    private static readonly IBrush Rare = new SolidColorBrush(Color.Parse("#5CB3EB"));

    public static IBrush Grade(string? name) => name switch
    {
        "레전드리" => Legendary,
        "유니크" => Unique,
        "에픽" => Epic,
        "레어" => Rare,
        _ => Line,
    };

    public static IBrush GradeText(string? name) => name switch
    {
        "레전드리" => Legendary,
        "유니크" => Unique,
        "에픽" => Epic,
        "레어" => Rare,
        _ => Secondary,
    };

    public static IBrush Preset(int? number) => number switch
    {
        1 => Preset1,
        2 => Preset2,
        3 => Preset3,
        _ => ChartLine,
    };

    public static IBrush CountBrush(int count) => count == 0 ? Dim : Primary;
}
