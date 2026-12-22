/// 조회한 시점에 적용된 프리셋의 스탯만 온다.
public struct CharacterStat: Sendable, Decodable {
    public let stats: [Stat]

    public struct Stat: Sendable, Decodable {
        public let name: String
        public let value: String

        enum CodingKeys: String, CodingKey {
            case name = "stat_name"
            case value = "stat_value"
        }
    }

    enum CodingKeys: String, CodingKey {
        case stats = "final_stat"
    }

    public subscript(name: String) -> String? {
        stats.first { $0.name == name }?.value
    }

    public var combatPower: Int? { self["전투력"].flatMap(Int.init) }
}
