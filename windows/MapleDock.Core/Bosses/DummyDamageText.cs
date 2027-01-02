namespace MapleDock.Core.Bosses;

/// <summary>허수딜 기록에서 데스크톱과 웹이 함께 쓰는 글.</summary>
public static class DummyDamageText
{
    public const string Title = "허수딜 기록";
    public const string Subtitle = "노도핑으로 잰 DPS와 도핑했을 때의 DPS";
    public const string Guide = "무릉도장의 안개 숲 수련장에서 노도핑으로 잰 전투 분석 값을 적어 주세요. 물약과 무기 제련의 효과는 수련장에 들어가도 남습니다.";
    public const string SettingsLabel = "수련장 설정";
    public const string DamageLabel = "총 피해량 (노도핑)";
    public const string DamageExample = "1조 2345억";
    public const string TimeLabel = "측정 시간";
    public const string TimeExample = "5:40";
    public const string OtherSettings = "설정이나 시간이 다르면";
    // 시간이 두 줄로 나뉘지 않게 안쪽은 줄을 바꾸지 않는 빈칸이다.
    public const string OtherSettingsNote = "도핑 적용 값은 이 설정에 맞춰 계산해, 다르게 쟀으면 맞지 않습니다. 시간은 흔히 5분\u00a040초를 잽니다. 시간이 다르면 극딜의 비중이 달라 서로 견줄 수 없습니다.";
    public const string Empty = "피해량과 시간을 적으면 DPS가 나옵니다.";
    public const string PerSecondLabel = "노도핑 DPS";
    public const string PotionChoice = "물약 고르기";

    /// <summary>한 칸에 적을 수 있는 글자 수.</summary>
    public const int MaxDamageLength = 40;
    public const int MaxTimeLength = 20;

    /// <param name="place">"이 기기"나 "이 브라우저".</param>
    public static string Storage(string place) => $"{place}에만 저장하고, 같은 날 다시 재면 그날 기록을 바꿉니다. 나중에 전투력이 달라지면 개요에서는 그만큼 고쳐 보입니다.";
}
