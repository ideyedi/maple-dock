using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>개요의 전투력 아래에 두는 한 줄과 그 도움말. 최신 값에만 둔다.</summary>
/// <param name="ActionText">도움말에서 허수딜 기록을 여는 버튼의 글.</param>
public sealed record DpsLine(string Text, string Help, string ActionText)
{
    /// <summary>허수딜 기록이 없을 때. 전투력을 읽지 못했으면 null.</summary>
    public static DpsLine? Expected(long? power) =>
        BossCutModel.DpsText(power) is { } text ? new(text, BossCutText.Dps, "허수딜 적기") : null;

    /// <param name="gear">받아 둔 장비. 없으면 기록에 저장한 공격력%로 셈한다.</param>
    /// <param name="potions">지금 켠 물약.</param>
    public static DpsLine Measured(DummyDamage record, GameDate measuredOn, CharacterStat stat, ItemEquipment? gear, IReadOnlyList<Potion> potions, GameDate today)
    {
        var model = new DummyDamageModel(record);
        var state = DummyState.From(stat, gear).Fill(record.State?.Damage?.AttackPercent);
        return new(model.LineText(measuredOn, stat.CombatPower, today), model.Help(stat.CombatPower, new DummyDoping(potions, state)), "허수딜 고치기");
    }
}
