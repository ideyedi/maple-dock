using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MapleDock.Core.Bosses;

namespace MapleDock.App.Shared;

/// <summary>코드에서 쓰는 테마 색. Theme.axaml 과 같은 값을 쓴다. 화면 밖 스레드에서 처음 쓰여도 되도록 바뀌지 않는 붓으로 둔다.</summary>
internal static class ThemeBrushes
{
    public static readonly IBrush Primary = new ImmutableSolidColorBrush(Color.Parse("#F2EFE9"));
    public static readonly IBrush Secondary = new ImmutableSolidColorBrush(Color.Parse("#A7AFBD"));
    public static readonly IBrush Surface = new ImmutableSolidColorBrush(Color.Parse("#1E2531"));
    public static readonly IBrush Raised = new ImmutableSolidColorBrush(Color.Parse("#2B3546"));
    public static readonly IBrush Line = new ImmutableSolidColorBrush(Color.Parse("#16FFFFFF"));
    public static readonly IBrush Maple = new ImmutableSolidColorBrush(Color.Parse("#F68600"));
    public static readonly IBrush Star = new ImmutableSolidColorBrush(Color.Parse("#FFCC33"));
    public static readonly IBrush ChartLine = new ImmutableSolidColorBrush(Color.Parse("#7C8594"));
    public static readonly IBrush Preset1 = new ImmutableSolidColorBrush(Color.Parse("#F68600"));
    public static readonly IBrush Preset2 = new ImmutableSolidColorBrush(Color.Parse("#4C96F0"));
    public static readonly IBrush Preset3 = new ImmutableSolidColorBrush(Color.Parse("#2DB383"));
    /// <summary>오른 값과 내린 값.</summary>
    public static readonly IBrush Gain = new ImmutableSolidColorBrush(Color.Parse("#6BCC5C"));
    public static readonly IBrush Loss = new ImmutableSolidColorBrush(Color.Parse("#F2776B"));

    private static readonly IBrush Legendary = new ImmutableSolidColorBrush(Color.Parse("#6BCC5C"));
    private static readonly IBrush Unique = new ImmutableSolidColorBrush(Color.Parse("#EDC73D"));
    private static readonly IBrush Epic = new ImmutableSolidColorBrush(Color.Parse("#A87DF0"));
    private static readonly IBrush Rare = new ImmutableSolidColorBrush(Color.Parse("#5CB3EB"));

    private static readonly IBrush Warrior = new ImmutableSolidColorBrush(Color.Parse("#6FA42F"));
    private static readonly IBrush Magician = new ImmutableSolidColorBrush(Color.Parse("#77AFE6"));
    private static readonly IBrush Bowman = new ImmutableSolidColorBrush(Color.Parse("#E3984D"));
    private static readonly IBrush Thief = new ImmutableSolidColorBrush(Color.Parse("#895FB3"));
    private static readonly IBrush Pirate = new ImmutableSolidColorBrush(Color.Parse("#A83A45"));

    /// <summary>게임의 보스 창에서 난이도를 나누는 색을 어둡게 맞춘 것. 위에 흰 글자를 놓는다.</summary>
    private static readonly IBrush Easy = new ImmutableSolidColorBrush(Color.Parse("#66707F"));
    private static readonly IBrush Normal = new ImmutableSolidColorBrush(Color.Parse("#287C8F"));
    private static readonly IBrush Hard = new ImmutableSolidColorBrush(Color.Parse("#B83C62"));
    private static readonly IBrush Chaos = new ImmutableSolidColorBrush(Color.Parse("#6A4C9C"));
    private static readonly IBrush Extreme = new ImmutableSolidColorBrush(Color.Parse("#8E1F2B"));

    public static IBrush Difficulty(string? name) => name?.ToLowerInvariant() switch
    {
        "normal" => Normal,
        "hard" => Hard,
        "chaos" => Chaos,
        "extreme" => Extreme,
        _ => Easy,
    };

    /// <summary>보스컷의 결과를 적는 글자색. 셈하지 않은 것은 null 로 온다.</summary>
    public static readonly FuncValueConverter<BossVerdict?, IBrush> Verdict = new(verdict => verdict switch
    {
        BossVerdict.Ample => Gain,
        BossVerdict.Varies => Star,
        BossVerdict.Tight => Maple,
        _ => Secondary,
    });

    /// <summary>오르고 내린 값을 적는 글자색.</summary>
    public static readonly FuncValueConverter<long, IBrush> Change = new(change => change > 0 ? Gain : change < 0 ? Loss : Secondary);

    public static IBrush Grade(string? name) => name switch
    {
        "레전드리" => Legendary,
        "유니크" => Unique,
        "에픽" => Epic,
        "레어" => Rare,
        _ => Line,
    };

    /// <summary>등급에서 테두리 색과 글자색으로. 등급이 없으면 null 이나 빈칸으로 온다.</summary>
    public static readonly FuncValueConverter<string?, IBrush> GradeToBorder = new(Grade);
    public static readonly FuncValueConverter<string?, IBrush> GradeToText = new(GradeText);

    public static IBrush GradeText(string? name) => name switch
    {
        "레전드리" => Legendary,
        "유니크" => Unique,
        "에픽" => Epic,
        "레어" => Rare,
        _ => Secondary,
    };

    /// <summary>홈페이지 직업 그림의 계열 방패와 같은 색. 모르는 계열이면 null.</summary>
    public static IBrush? Branch(JobBranch branch) => branch switch
    {
        JobBranch.Warrior => Warrior,
        JobBranch.Magician => Magician,
        JobBranch.Bowman => Bowman,
        JobBranch.Thief => Thief,
        JobBranch.Pirate => Pirate,
        _ => null,
    };

    public static IBrush Preset(int? number) => number switch
    {
        1 => Preset1,
        2 => Preset2,
        3 => Preset3,
        _ => ChartLine,
    };

    public static readonly FuncValueConverter<int?, IBrush> PresetToBrush = new(Preset);

    public static IBrush CountBrush(int count) => count == 0 ? Secondary : Primary;
}
