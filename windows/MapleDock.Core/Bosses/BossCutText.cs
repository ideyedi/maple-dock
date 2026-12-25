namespace MapleDock.Core.Bosses;

/// <summary>보스컷과 함께 보이는 설명. 셈의 한계와 출처(CC BY-NC-SA)가 들어 있어, 보스컷을 보이는 화면에는 모두 함께 둔다.</summary>
public static class BossCutText
{
    public const string Explanation =
        "칸의 숫자는 이 캐릭터의 레벨·방어율 무시·포스로 혼자(솔플) 20분 안에 잡는 데 필요한 전투력입니다. 솔플 가능 구간은 넉넉함과 갈림입니다. 보스 프리셋으로 조회한 스탯이어야 맞습니다. 프리셋을 바꿨으면 15분쯤 뒤에 새로고침하세요.";

    public const string Doping = "노도핑: 버프 물약 없이 본인 스킬과 길드 스킬만 · 흙도핑: 세이람의 영약, 익스트림 레드(블루), 반짝이는 빨간별까지";

    public const string Rate = "배율: 이 캐릭터의 데미지가 그 보스에게 몇 배로 들어가는지(레벨 차이 × 방어율 × 포스). 필요 전투력에는 이미 들어 있습니다";

    public const string Ample = "넉넉함: 솔플 가능, 시간이 많이 남음";
    public const string Varies = "갈림: 솔플할 전투력은 되지만 실패할 수도 있음";
    public const string Tight = "빠듯함: 솔플하기에는 조금 모자람";
    public const string Short = "부족: 크게 모자람";
    public const string Unknown = "어림 못 함: 셈이 실제 기록이나 다른 사이트와 맞지 않는 보스";
    public const string Limit = "데미지만 봅니다. 패턴에서 죽는 것은 셈에 없습니다";

    /// <summary>셈한 근거와 표의 출처.</summary>
    public const string Source =
        "2026년 6월 18일 패치 뒤에 혼자 20분 안에 잡았다고 올린 기록 77건과 실패 16건에 맞춘 식입니다. 범위의 앞은 잡은 사람들만, 뒤는 실패까지 넣어 셈한 값입니다. 앞의 값은 20분 안에 잡은 사람만 놓고 셈해, 보통 사람에게는 낮을 수 있습니다.\n"
        + "노도핑은 버프 물약 없이 본인 스킬과 길드 스킬만, 흙도핑은 세이람의 영약·익스트림 레드(블루)·반짝이는 빨간별까지입니다. 노도핑과 전투력을 함께 밝힌 클리어 기록이 없어 도핑의 효과만큼 셈해서 뺐습니다.\n"
        + "다른 사이트의 컷은 대개 풀도핑이 바탕이라 이보다 낮습니다. 필요 전투력이 보이는 칸에 마우스를 올리거나 칸을 누르면 풀도핑일 때의 값도 보입니다.\n"
        + "기록은 스스로 올린 것이고 셋에 하나는 레테입니다. 직업과 숙련도, HEXA와 스킬 레벨은 셈에 없습니다. HEXA를 많이 올렸으면 실제로는 더 쉽습니다.\n"
        + "입장 레벨과 제한 시간은 넥슨 공식 안내, 보스의 HP·방어율·포스는 MapleStory Wiki(CC BY-NC-SA 3.0)의 커뮤니티 추정치입니다. 익스트림 세렌 2페이즈의 HP만 mitemprice.kr의 값으로 셈했습니다.";
}
