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

    public let totalStarforce: Int
    /// 높은 구간부터. 스타포스를 올릴 수 없는 장비를 가려낼 수 없어 0성은 세지 않는다.
    public let starforce: [Count]
    /// 높은 등급부터. 잠재능력이 없는 장비는 들어가지 않는다.
    public let grades: [Grade]

    public init(items: [EquippedItem]) {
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
    }
}
