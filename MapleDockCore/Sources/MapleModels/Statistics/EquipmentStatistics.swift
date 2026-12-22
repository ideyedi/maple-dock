/// 한 벌의 장비를 스타포스 구간과 잠재능력 등급으로 센 것.
public struct EquipmentStatistics: Sendable, Equatable {
    public struct Count: Sendable, Equatable, Identifiable {
        public let label: String
        public let count: Int

        public var id: String { label }
    }

    public struct Grade: Sendable, Equatable, Identifiable {
        public let name: String
        public let potential: Int
        public let additionalPotential: Int

        public var id: String { name }
    }

    public struct OptionTotal: Sendable, Equatable, Identifiable {
        public let label: String
        public let value: Int
        public let unit: String
        public let delta: Int

        public var id: String { label }
    }

    public let totalStarforce: Int
    /// 높은 구간부터. 스타포스를 올릴 수 없는 장비를 가려낼 수 없어 0성은 세지 않는다.
    public let starforce: [Count]
    /// 높은 등급부터. 잠재능력이 없는 장비는 들어가지 않는다.
    public let grades: [Grade]
    /// 주요 옵션 총합. 비교 대상(`active`)이 다르면 차이(`delta`)를 함께 담는다.
    public let optionTotals: [OptionTotal]

    public init(items: [EquippedItem], comparingWith active: [EquippedItem]? = nil) {
        totalStarforce = items.map(\.starforce).reduce(0, +)
        let ranges: [(String, ClosedRange<Int>)] = [
            ("22성 이상", 22...99), ("18~21성", 18...21), ("17성", 17...17), ("10~16성", 10...16), ("1~9성", 1...9),
        ]
        starforce = ranges.map { label, range in
            Count(label: label, count: items.count { range.contains($0.starforce) })
        }
        grades = ["레전드리", "유니크", "에픽", "레어"].map { name in
            Grade(
                name: name,
                potential: items.count { $0.potential?.grade == name },
                additionalPotential: items.count { $0.additionalPotential?.grade == name }
            )
        }
        let keys: [(ItemOptions.Key, String, String)] = [
            (.str, "STR", ""), (.dex, "DEX", ""), (.int, "INT", ""), (.luk, "LUK", ""),
            (.allStat, "올스탯", "%"), (.attackPower, "공격력", ""), (.magicPower, "마력", ""),
            (.bossDamage, "보스 데미지", "%"), (.ignoreArmor, "방어율 무시", "%"), (.damage, "데미지", "%"),
        ]
        optionTotals = keys.compactMap { key, label, unit in
            let current = items.reduce(0) { $0 + $1.total[key] }
            let baseline = active?.reduce(0) { $0 + $1.total[key] } ?? current
            let delta = current - baseline
            guard current != 0 || delta != 0 else { return nil }
            return OptionTotal(label: label, value: current, unit: unit, delta: delta)
        }
    }
}
