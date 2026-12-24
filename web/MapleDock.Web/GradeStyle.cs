namespace MapleDock.Web;

internal static class GradeStyle
{
    /// <summary>등급 색의 클래스. 등급이 없거나 모르면 null.</summary>
    public static string? ClassOf(string? grade) => grade switch
    {
        "레전드리" => "legendary",
        "유니크" => "unique",
        "에픽" => "epic",
        "레어" => "rare",
        _ => null,
    };
}
