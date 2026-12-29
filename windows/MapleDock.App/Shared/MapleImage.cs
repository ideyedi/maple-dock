using Avalonia;

namespace MapleDock.App.Shared;

/// <summary>메이플스토리 홈페이지가 쓰는 월드·직업 그림과 물약 그림. Open API 가 주지 않아 주소로 불러오고, 주소가 없는 물약만 앱에 파일로 둔다.</summary>
internal static class MapleImage
{
    private static readonly Dictionary<string, int> Worlds = new()
    {
        ["핼리오스"] = 2, ["에오스"] = 3, ["오로라"] = 4, ["레드"] = 5, ["이노시스"] = 6, ["유니온"] = 7, ["스카니아"] = 8, ["루나"] = 9,
        ["제니스"] = 10, ["크로아"] = 11, ["베라"] = 12, ["엘리시움"] = 13, ["아케인"] = 14, ["노바"] = 15,
        ["챌린저스"] = 20, ["챌린저스2"] = 21, ["챌린저스3"] = 22, ["챌린저스4"] = 23,
    };

    /// <summary>
    /// 순서가 주소의 번호와 같다. 44번은 비어 있다.
    /// 뒤의 두 수는 전신 그림에서 두 눈 사이의 자리(왼쪽 위에서 잰 %)다. 얼굴이 둘인 제로는 그 가운데, 투구를 쓴 카이저는 투구의 눈구멍이다.
    /// </summary>
    public static readonly (string Name, int FaceX, int FaceY)[] Jobs =
    [
        ("히어로", 40, 31), ("팔라딘", 45, 31), ("다크나이트", 42, 35), ("소울마스터", 50, 34),
        ("미하일", 31, 52), ("블래스터", 35, 35), ("데몬슬레이어", 35, 32), ("데몬어벤져", 37, 48),
        ("아란", 50, 34), ("카이저", 32, 33), ("아델", 50, 27), ("제로", 41, 40),
        ("아크메이지(불,독)", 50, 34), ("아크메이지(썬,콜)", 52, 36), ("비숍", 41, 38), ("플레임위자드", 48, 38),
        ("배틀메이지", 40, 48), ("에반", 42, 35), ("루미너스", 45, 34), ("일리움", 24, 23),
        ("라라", 45, 33), ("키네시스", 44, 41), ("보우마스터", 39, 32), ("신궁", 36, 47),
        ("패스파인더", 53, 40), ("윈드브레이커", 48, 41), ("와일드헌터", 40, 29), ("메르세데스", 47, 37),
        ("카인", 38, 32), ("나이트로드", 34, 48), ("섀도어", 32, 32), ("듀얼블레이드", 40, 50),
        ("나이트워커", 56, 36), ("제논", 40, 43), ("팬텀", 27, 49), ("카데나", 42, 30),
        ("칼리", 41, 27), ("호영", 41, 32), ("바이퍼", 23, 58), ("캡틴", 43, 50),
        ("캐논슈터", 43, 39), ("스트라이커", 34, 45), ("메카닉", 34, 28), ("", 0, 0),
        ("은월", 45, 34), ("엔젤릭버스터", 37, 31), ("아크", 44, 35), ("렌", 35, 49),
        ("레테", 37, 33),
    ];

    /// <summary>홈페이지의 직업 소개와 4차 전직 이름이 다른 직업.</summary>
    private static readonly Dictionary<string, string> JobAliases = new() { ["듀얼블레이더"] = "듀얼블레이드", ["캐논마스터"] = "캐논슈터" };

    /// <summary>익스트림은 레드와 블루 가운데 레드다.</summary>
    private static readonly Dictionary<string, string> Potions = new()
    {
        ["extreme"] = "item/icon/KHPAIGME", ["union"] = "item/icon/KHPAIBIB", ["mashur"] = "item/icon/KAOAKHLG", ["mvp"] = "item/icon/KHPAICKF", ["vip"] = "item/icon/KHPAPGIC",
        ["red-star"] = "item/icon/KHPCICGG", ["blue-star"] = "item/icon/KHPCICGH", ["gold-star"] = "item/icon/KHPCICGC", ["legend"] = "item/icon/KHPCICMH",
        ["boss-killer"] = "item/icon/KHPCICHH", ["penetration"] = "item/icon/KHPCICHJ", ["great-hero"] = "item/icon/KHPCICHG", ["whetstone"] = "skill/icon/KFHCLHMCKD",
    };

    /// <summary>물약의 투명 그림(33×33 아래). 주소가 없으면 null 이고, 그 그림은 `Assets/Potion/{id}.png` 에 있다.</summary>
    public static Uri? Potion(string id) => Potions.TryGetValue(id, out var path) ? new Uri($"https://open.api.nexon.com/static/maplestory/{path}") : null;

    /// <summary>모르는 월드면 null.</summary>
    public static Uri? World(string name)
    {
        // 버닝 월드는 번호가 붙어도 아이콘이 같다.
        var number = name.StartsWith("버닝", StringComparison.Ordinal) ? 16 : Worlds.GetValueOrDefault(name);
        return number == 0 ? null : new Uri($"https://ssl.nexon.com/s2/game/maplestory/renewal/common/world_icon/icon_{number}.png");
    }

    /// <summary>얼굴이 크게 나온 투명 그림(190×166). 왼쪽 위에 계열 방패가 있다. 모르는 직업이면 null.</summary>
    public static Uri? JobCard(string job) => JobNumber(job) is { } number ? new Uri($"https://lwi.nexon.com/maplestory/guide/char_info/char{number}.png") : null;

    /// <summary>흰 바탕의 전신 그림(782×642). 모르는 직업이면 null.</summary>
    public static Uri? JobIllustration(string job) => JobNumber(job) is { } number ? new Uri($"https://lwi.nexon.com/maplestory/guide/char_info/char_view/char{number}.jpg") : null;

    /// <summary>전신 그림에서 얼굴의 가운데. 그림 크기에 대한 비율이다. 모르는 직업이면 흔한 자리.</summary>
    public static Point JobFace(string job) => JobNumber(job) is { } number
        ? new Point(Jobs[number - 1].FaceX / 100.0, Jobs[number - 1].FaceY / 100.0)
        : new Point(0.42, 0.35);

    /// <summary>제논은 도적이자 해적이지만 도적으로 본다.</summary>
    public static JobBranch Branch(string job) => JobNumber(job) switch
    {
        <= 12 or 48 => JobBranch.Warrior,
        <= 22 or 49 => JobBranch.Magician,
        <= 29 => JobBranch.Bowman,
        <= 38 => JobBranch.Thief,
        <= 47 => JobBranch.Pirate,
        _ => JobBranch.Unknown,
    };

    private static int? JobNumber(string job)
    {
        // 응답과 홈페이지의 띄어쓰기가 다르다.
        var name = job.Replace(" ", "");
        // 직업이 비어 오면 빈 44번과 맞아 버린다.
        if (name.Length == 0) return null;
        name = JobAliases.GetValueOrDefault(name, name);
        var index = Array.FindIndex(Jobs, entry => entry.Name == name);
        return index < 0 ? null : index + 1;
    }
}

public enum JobBranch { Unknown, Warrior, Magician, Bowman, Thief, Pirate }
