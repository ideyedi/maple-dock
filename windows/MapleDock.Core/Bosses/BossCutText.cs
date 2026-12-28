namespace MapleDock.Core.Bosses;

/// <summary>보스컷과 함께 보이는 설명. 셈의 한계와 출처(CC BY-NC-SA)가 들어 있어, 보스컷을 보이는 화면에는 모두 함께 둔다.</summary>
public static class BossCutText
{
    public const string Explanation =
        "칸의 숫자는 혼자 20분 안에 잡는 데 필요한 전투력입니다. 보스용 프리셋을 끼고 조회해야 맞습니다. 프리셋을 바꿨다면 15분쯤 뒤에 새로고침하세요.";

    public const string Doping = "노도핑은 물약을 하나도 안 먹었을 때, 흙도핑은 세이람의 영약, 익스트림 레드(블루), 반짝이는 빨간별을 먹었을 때입니다.";

    /// <summary>물약을 고를 수 있는 화면에서 <see cref="Doping"/> 대신 둔다.</summary>
    public const string PickedDoping = "노도핑은 물약을 하나도 안 먹었을 때, 내 도핑은 아래에서 고른 물약을 먹었을 때입니다.";

    /// <summary>함께 고를 수 있는 물약.</summary>
    internal const string PotionChoice =
        "별 물약, 비약, 무기 제련은 합쳐서 두 개까지 고를 수 있습니다(연금술을 배운 기준). 하나 더 고르거나 같이 먹을 수 없는 물약을 고르면 먼저 고른 것이 꺼집니다.";

    public const string PotionRules = PotionChoice + " 세이람의 영약(15분)과 콜렉터의 영약(8분)은 그 시간만큼만 계산합니다.";

    public const string PotionSource =
        "스탯창의 공격력(마력), 데미지, 보공, 크뎀에 물약 효과를 더해 계산했습니다. 공격력%는 받아 올 수 없어 80%로 잡았습니다. 물약 하나로는 데미지가 대개 1~4%(세이람의 영약은 7~9%)만 올라서, 필요한 전투력 숫자가 그대로일 수 있습니다.\n"
        + "콜렉터의 영약과 VIP 버프는 스킬 레벨과 올스탯을 빼고 계산해 실제보다 작게 나옵니다. 콜렉터의 영약은 메디테이션이나 컴뱃 오더스 같은 스킬과 겹치면 효과가 더 작습니다.\n"
        + "물약 효과는 넥슨 공지와 게임 가이드, 커뮤니티 글에서 가져왔습니다(2026년 12월 28일 확인). 패치로 달라졌을 수 있습니다.\n"
        + "고급 대축복, 향상된 물약, 의자 버프는 뺐습니다. 영웅의 메아리는 본인 스킬이라 노도핑에 이미 들어 있습니다. 풀도핑과 고른 물약은 따로 계산한 값이라, 물약을 다 켜도 풀도핑과 같지 않습니다.";

    public const string Rate = "배율은 내 데미지가 그 보스에게 몇 배로 들어가는지입니다. 필요한 전투력에 이미 반영했습니다.";

    /// <summary>실전 예상 DPS(<see cref="BossCutModel.DpsText"/>) 옆의 도움말.</summary>
    public const string Dps =
        "물약 없이, 데미지가 깎이거나 늘지 않고 들어갈 때(배율 1)의 전투 평균입니다. 혼자 잡은 기록에 맞춘 어림값이라 직업, HEXA, 조작의 차이는 반영되지 않습니다.\n"
        + "보스를 피하고 쫓는 시간까지 든 평균이라 허수아비나 연무장에서 잰 값보다 낮게 나옵니다.\n"
        + "보스마다 레벨, 방어율, 포스 배율을 곱해야 그 보스에게 넣는 DPS입니다.";

    public const string Ample = "넉넉함: 혼자 잡을 수 있음";
    public const string Varies = "갈림: 전투력은 되지만 실패할 수도 있음";
    public const string Tight = "빠듯함: 조금 모자람";
    public const string Short = "부족: 많이 모자람";
    public const string Unknown = "어림 못 함: 계산이 실제와 잘 맞지 않는 보스";
    public const string Limit = "데미지만 따집니다. 패턴에 죽는 것은 넣지 않았습니다.";

    /// <summary>셈한 근거와 표의 출처.</summary>
    public const string Source =
        "2026년 6월 18일 패치 뒤 혼자 20분 안에 잡았다는 기록 77건과 실패 기록 16건으로 계산했습니다. 앞 숫자는 잡은 기록만, 뒤 숫자는 실패 기록까지 넣은 값입니다. 앞 숫자는 잡은 사람만 본 값이라 보통은 이보다 더 필요할 수 있습니다.\n"
        + "노도핑은 물약 없이 본인 스킬과 길드 스킬만 쓴 상태입니다. 전투력까지 적은 노도핑 기록이 없어서, 물약이 올려 주는 만큼을 빼서 계산했습니다.\n"
        + "다른 사이트는 대개 풀도핑 기준이라 숫자가 더 낮습니다. 풀도핑일 때의 값은 보스 칸에 마우스를 올리거나 누르면 나옵니다.\n"
        + "기록은 유저가 직접 올린 것이고 셋 중 하나는 레테입니다. 직업, 숙련도, HEXA, 스킬 레벨은 넣지 않았습니다. HEXA를 많이 올렸다면 실제로는 더 쉽습니다.\n"
        + "입장 레벨과 제한 시간은 넥슨 공식 안내, 보스의 HP·방어율·포스는 MapleStory Wiki(CC BY-NC-SA 3.0)의 커뮤니티 추정치입니다. 익스트림 세렌 2페이즈의 HP만 mitemprice.kr 값으로 계산했습니다.";
}
