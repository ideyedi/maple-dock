namespace MapleDock.App.Shared;

/// <summary>메이플스토리 홈페이지가 쓰는 월드 아이콘. Open API 가 주지 않아 주소로만 불러오고, 파일은 앱에 넣지 않는다.</summary>
/// <remarks>홈페이지의 직업 카드 그림은 밝은 바탕에 직업군·계열 글자가 박혀 있어 어두운 화면에 맞지 않아 쓰지 않는다(12-23).</remarks>
internal static class MapleImage
{
    private static readonly Dictionary<string, int> Worlds = new()
    {
        ["핼리오스"] = 2, ["에오스"] = 3, ["오로라"] = 4, ["레드"] = 5, ["이노시스"] = 6, ["유니온"] = 7, ["스카니아"] = 8, ["루나"] = 9,
        ["제니스"] = 10, ["크로아"] = 11, ["베라"] = 12, ["엘리시움"] = 13, ["아케인"] = 14, ["노바"] = 15,
        ["챌린저스"] = 20, ["챌린저스2"] = 21, ["챌린저스3"] = 22, ["챌린저스4"] = 23,
    };

    /// <summary>모르는 월드면 null.</summary>
    public static Uri? World(string name)
    {
        // 버닝 월드는 번호가 붙어도 아이콘이 같다.
        var number = name.StartsWith("버닝", StringComparison.Ordinal) ? 16 : Worlds.GetValueOrDefault(name);
        return number == 0 ? null : new Uri($"https://ssl.nexon.com/s2/game/maplestory/renewal/common/world_icon/icon_{number}.png");
    }
}
