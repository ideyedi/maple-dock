namespace MapleDock.Core.Models;

/// <summary>한 프리셋에서 맞춘 세트 하나.</summary>
/// <param name="Count">럭키 아이템까지 더한 수.</param>
public sealed record GearSet(string Name, int Count)
{
    /// <summary>"칠흑 4세트". 줄이 바뀌어도 이름과 수가 갈라지지 않게 줄바꿈 없는 공백을 쓴다.</summary>
    public string Text => $"{Name} {Count}세트".Replace(' ', '\u00A0');
}

/// <summary>
/// 장비 이름으로 세트를 센다. 세트 효과 응답에는 적용 중인 세트만 있고, 장비 응답에는 어느 세트인지가 없다.
/// 새 장비가 나오면 <see cref="All"/> 에 더한다.
/// </summary>
public static class GearSets
{
    /// <summary>럭키 아이템은 제 장비가 이만큼 있는 세트에만 들어간다(넥슨 게임정보 415).</summary>
    private const int LuckyNeeds = 3;

    /// <param name="Name">세트 이름.</param>
    /// <param name="First">첫 효과가 나오는 수.</param>
    /// <param name="Pieces">부위마다 하나. 한 부위는 여럿을 껴도 한 번만 센다.</param>
    private sealed record Definition(string Name, int First, params Piece[] Pieces);

    /// <param name="Slot">럭키 아이템이 대신할 수 있는 자리. 대신할 수 없으면 null.</param>
    private sealed record Piece(string? Slot, Func<EquippedItem, bool> Matches);

    private static readonly Definition[] All =
    [
        new("루타비스", 2, Series("모자", "하이네스"), Series("상의", "이글아이"), Series("하의", "트릭스터"), Series("무기", "파프니르")),
        new("앱솔랩스", 2, Armor("앱솔랩스")),
        new("아케인셰이드", 2, Armor("아케인셰이드")),
        new("에테르넬", 2,
            Series("모자", "에테르넬"), Series("상의", "에테르넬"), Series("하의", "에테르넬"), Series("어깨장식", "에테르넬"),
            Series("신발", "에테르넬"), Series("장갑", "에테르넬"), Series("망토", "에테르넬"), new("무기", IsLiberated)),
        new("보스 장신구", 3,
            Named("응축된 힘의 결정석"),
            Named("아쿠아틱 레터 눈장식", "블랙빈 마크", "파풀라투스 마크"),
            Named("지옥의 불꽃", "데아 시두스 이어링"),
            Named("실버블라썸 링", "고귀한 이피아의 반지", "가디언 엔젤 링"),
            Named("혼테일의 목걸이", "카오스 혼테일의 목걸이", "매커네이터 펜던트", "도미네이터 펜던트"),
            Named("골든 클로버 벨트", "분노한 자쿰의 벨트"),
            Named("로얄 블랙메탈 숄더"),
            Named("핑크빛 성배", "영생의 돌"),
            Named("크리스탈 웬투스 뱃지")),
        new("여명", 2, Named("트와일라이트 마크"), Named("에스텔라 이어링"), Named("여명의 가디언 엔젤 링"), Named("데이브레이크 펜던트")),
        new("칠흑", 2,
            Named("루즈 컨트롤 머신 마크"), Named("마력이 깃든 안대"), Named("커맨더 포스 이어링"), Named("거대한 공포"), Named("고통의 근원"),
            Named("몽환의 벨트"), Named("창세의 뱃지"), Named("블랙 하트", "컴플리트 언더컨트롤"),
            // 마도서는 색마다, 엠블렘은 직업마다 이름이 다르다.
            new(null, item => Key(item.Name) is var name && name.StartsWith("저주받은", StringComparison.Ordinal) && name.EndsWith("마도서", StringComparison.Ordinal)),
            new(null, item => StartsWith(item, "미트라의 분노"))),
        // 반지 둘은 서로 다른 부위로 센다.
        new("광휘", 2,
            Named("근원의 속삭임"), Named("황홀한 악몽"), Named("죽음의 맹세"), Named("불멸의 유산"), Named("오만의 원죄"), Named("굶주리는 핏빛 원혼")),
        new("마이스터", 2, Named("마이스터링"), Named("마이스터 이어링"), Named("마이스터 숄더"), Series("무기", "마이스터")),
        new("칠요", 2, Named("칠요의 뱃지"), Named("칠요의 몬스터파커")),
    ];

    /// <summary>효과를 받는 세트. 많이 맞춘 것이 앞이다.</summary>
    public static IReadOnlyList<GearSet> Of(IReadOnlyList<EquippedItem> items)
    {
        // 기간이 끝난 장비는 효과가 없다.
        var worn = items.Where(item => item.Expiry is not { At: null }).ToList();
        var lucky = worn.Where(IsLucky).Select(item => item.Slot).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. All.Select(set => (Set: set, Count: Count(set, worn, lucky)))
                .Where(counted => counted.Count >= counted.Set.First)
                .OrderByDescending(counted => counted.Count)
                .Select(counted => new GearSet(counted.Set.Name, counted.Count)),
        ];
    }

    /// <summary>제로의 무기는 주문서로 고른 세트에 들어가, 이름으로는 가릴 수 없다.</summary>
    internal static bool HasZeroWeapon(IReadOnlyList<EquippedItem> items) =>
        items.Any(item => item.Slot == "무기" && !IsLiberated(item) && (item.Name.Contains("라즐리", StringComparison.Ordinal) || item.Name.Contains("라피스", StringComparison.Ordinal)));

    private static int Count(Definition set, List<EquippedItem> worn, HashSet<string> lucky)
    {
        var missing = set.Pieces.Where(piece => !worn.Any(piece.Matches)).ToList();
        var own = set.Pieces.Length - missing.Count;
        // 럭키 아이템은 여럿을 껴도 하나만 들어간다.
        return own >= LuckyNeeds && missing.Any(piece => piece.Slot is { } slot && lucky.Contains(slot)) ? own + 1 : own;
    }

    private static bool IsLucky(EquippedItem item) => IsLiberated(item) || (item.Slot == "모자" && Key(item.Name) == Key("카오스 벨룸의 헬름"));

    /// <summary>제네시스와 데스티니 무기. 럭키 아이템이면서 에테르넬 세트의 무기다.</summary>
    private static bool IsLiberated(EquippedItem item) => item.Slot == "무기" && (StartsWith(item, "제네시스") || StartsWith(item, "데스티니"));

    /// <summary>한벌옷은 상의 자리로 온다.</summary>
    private static Piece[] Armor(string series) => [.. new[] { "모자", "상의", "신발", "장갑", "망토", "어깨장식", "무기" }.Select(slot => Series(slot, series))];

    private static Piece Series(string slot, string series) => new(slot, item => item.Slot == slot && StartsWith(item, series));

    private static Piece Named(params string[] names)
    {
        var keys = names.Select(Key).ToHashSet(StringComparer.Ordinal);
        return new(null, item => keys.Contains(Key(item.Name)));
    }

    private static bool StartsWith(EquippedItem item, string start) => Key(item.Name).StartsWith(Key(start), StringComparison.Ordinal);

    /// <summary>띄어쓰기는 견주지 않는다.</summary>
    private static string Key(string name) => name.Replace(" ", "", StringComparison.Ordinal);
}
