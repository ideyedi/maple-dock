/// 장비 옵션 수치. 옵션 종류마다 오는 항목이 달라 없는 항목은 0 으로 본다.
public struct ItemOptions: Sendable, Equatable {
    public enum Key: String, CodingKey, CaseIterable, Sendable {
        case str, dex, int, luk
        case maxHP = "max_hp"
        case maxMP = "max_mp"
        case maxHPRate = "max_hp_rate"
        case maxMPRate = "max_mp_rate"
        case attackPower = "attack_power"
        case magicPower = "magic_power"
        case armor, speed, jump
        case bossDamage = "boss_damage"
        case ignoreArmor = "ignore_monster_armor"
        case damage
        case allStat = "all_stat"
    }

    private var values: [Key: Int] = [:]

    init() {}

    public subscript(key: Key) -> Int { values[key] ?? 0 }
}

extension ItemOptions: Decodable {
    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: Key.self)
        for key in Key.allCases {
            let value = try container.decodeFlexibleInt(forKey: key) ?? 0
            if value != 0 { values[key] = value }
        }
    }
}
