namespace MapleDock.Core.Models;

/// <summary>하루치 기록에서 추이를 그리는 데 쓰는 값. 서버가 비워 보낸 값은 null 이다.</summary>
/// <param name="ExperienceRate">현재 레벨에서 채운 경험치 비율(%).</param>
/// <param name="Preset">그날 적용돼 있던 장비 프리셋. 전투력은 이 프리셋 기준이다.</param>
/// <param name="Experience">현재 레벨에서 쌓은 경험치. 남기지 않던 때의 기록이면 null.</param>
public sealed record DailyRecord(GameDate Date, int? Level, double? ExperienceRate, long? CombatPower, int? Preset, long? Experience = null);
