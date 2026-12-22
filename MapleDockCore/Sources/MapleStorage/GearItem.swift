import MapleModels

/// 하루치 장비에서 변화를 찾는 데 쓰는 값. 여러 프리셋이 같은 장비를 쓰면 하나로 묶는다.
struct GearItem: Codable, Equatable {
    struct Potential: Codable, Hashable, Sendable {
        let grade: String
        let lines: [String]
    }

    struct State: Codable, Hashable, Sendable {
        let name: String
        let starforce: Int
        let potential: Potential?
        let additionalPotential: Potential?
    }

    let slot: String
    let state: State
    let presets: [Int]
}

extension GearItem {
    /// 같은 장비면 늘 같은 순서가 되게 해, 묶은 결과끼리 그대로 비교할 수 있다.
    static func grouped(_ presets: [[(slot: String, state: State)]]) -> [GearItem] {
        struct Key: Hashable { let slot: String, state: State }
        var numbers: [Key: [Int]] = [:]
        for (index, items) in presets.enumerated() {
            for item in items { numbers[Key(slot: item.slot, state: item.state), default: []].append(index + 1) }
        }
        return numbers
            .map { GearItem(slot: $0.key.slot, state: $0.key.state, presets: $0.value) }
            .sorted { ($0.slot, $0.presets[0]) < ($1.slot, $1.presets[0]) }
    }

    fileprivate static func states(_ items: [GearItem], inPreset preset: Int) -> [String: State] {
        Dictionary(items.filter { $0.presets.contains(preset) }.map { ($0.slot, $0.state) }) { first, _ in first }
    }
}

/// 한 자리에서 바뀐 장비. 여러 프리셋이 똑같이 바뀌었으면 하나로 묶는다.
public struct GearChange: Sendable, Equatable {
    public struct Item: Sendable, Equatable {
        public let name: String
        public let starforce: Int
        public let potential: EquippedItem.Potential?
        public let additionalPotential: EquippedItem.Potential?
    }

    public let slot: String
    /// 바뀐 프리셋 번호.
    public let presets: [Int]
    /// 비어 있던 자리면 nil.
    public let before: Item?
    /// 벗었으면 nil.
    public let after: Item?

    /// 같은 번호의 프리셋끼리 비교한다. 적용 중인 장비끼리 비교하면 프리셋을 바꾼 날 전부 바뀐 것으로 나온다.
    static func between(_ old: [GearItem], _ new: [GearItem]) -> [GearChange] {
        struct Key: Hashable { let slot: String, before: GearItem.State?, after: GearItem.State? }
        var numbers: [Key: [Int]] = [:]
        for preset in 1...3 {
            let (before, after) = (GearItem.states(old, inPreset: preset), GearItem.states(new, inPreset: preset))
            // 처음 채우거나 통째로 비운 프리셋은 장비를 바꾼 것으로 보지 않는다.
            if before.isEmpty || after.isEmpty { continue }
            for slot in Set(before.keys).union(after.keys) where before[slot] != after[slot] {
                numbers[Key(slot: slot, before: before[slot], after: after[slot]), default: []].append(preset)
            }
        }
        return numbers
            .map { GearChange(slot: $0.slot, presets: $1, before: $0.before.map(Item.init), after: $0.after.map(Item.init)) }
            .sorted { ($0.slot, $0.presets[0]) < ($1.slot, $1.presets[0]) }
    }
}

private extension GearChange.Item {
    init(_ state: GearItem.State) {
        self.init(
            name: state.name,
            starforce: state.starforce,
            potential: state.potential.map { .init(grade: $0.grade, lines: $0.lines) },
            additionalPotential: state.additionalPotential.map { .init(grade: $0.grade, lines: $0.lines) }
        )
    }
}
