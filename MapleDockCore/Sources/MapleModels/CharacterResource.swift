/// 캐릭터별로 조회하는 정보. 날짜별 기록을 남기는 단위이기도 하다.
public struct CharacterResource<Response: Decodable & Sendable>: Sendable {
    package let kind: CharacterResourceKind
    /// 풀렸지만 담긴 것이 없는 응답인지. 접속하지 않은 캐릭터는 모든 값이 비어 올 수 있다.
    package let isEmpty: @Sendable (Response) -> Bool

    init(kind: CharacterResourceKind, isEmpty: @escaping @Sendable (Response) -> Bool = { _ in false }) {
        self.kind = kind
        self.isEmpty = isEmpty
    }
}

package enum CharacterResourceKind: Sendable, Equatable {
    case basic, stat, itemEquipment, linkSkills
    case symbolEquipment, hexaMatrix, hexaMatrixStat
    case petEquipment, cashItemEquipment, scheduler
    /// 전직 차수(0, 1, 1.5, 2, 2.5, 3, 4, 5, 6, hyperpassive, hyperactive)마다 따로 조회한다.
    case skills(grade: String)

    /// 저장할 때 구분하는 이름. 바꾸면 저장해 둔 기록을 찾지 못한다.
    package var name: String {
        switch self {
        case .basic: "basic"
        case .stat: "stat"
        case .itemEquipment: "item-equipment"
        case .linkSkills: "link-skill"
        case .symbolEquipment: "symbol-equipment"
        case .hexaMatrix: "hexamatrix"
        case .hexaMatrixStat: "hexamatrix-stat"
        case .petEquipment: "pet-equipment"
        case .cashItemEquipment: "cashitem-equipment"
        case .scheduler: "scheduler"
        case .skills(let grade): "skill-\(grade)"
        }
    }

    /// 저장할 때 쓴 이름에서 되돌린다. 모르는 이름은 nil.
    package init?(name: String) {
        let skillKeys = ["6", "5", "hyperactive", "hyperpassive", "4", "3", "2.5", "2", "1.5", "1", "0"]
        let kinds: [Self] = [
            .basic, .stat, .itemEquipment, .linkSkills,
            .symbolEquipment, .hexaMatrix, .hexaMatrixStat,
            .petEquipment, .cashItemEquipment, .scheduler,
        ] + skillKeys.map { .skills(grade: $0) }
        guard let kind = kinds.first(where: { $0.name == name }) else { return nil }
        self = kind
    }
}

extension CharacterResource {
    package var name: String { kind.name }
}

extension CharacterResource where Response == CharacterBasic {
    public static var basic: Self { Self(kind: .basic) }
}

extension CharacterResource where Response == CharacterStat {
    public static var stat: Self { Self(kind: .stat) { $0.stats.isEmpty } }
}

extension CharacterResource where Response == ItemEquipment {
    public static var itemEquipment: Self { Self(kind: .itemEquipment) { $0.equipped.isEmpty && $0.presets.allSatisfy(\.isEmpty) } }
}

extension CharacterResource where Response == CharacterSkills {
    /// `grade` 는 전직 차수(0~6).
    public static func skills(grade: Int) -> Self { Self(kind: .skills(grade: "\(grade)")) { $0.skills.isEmpty } }

    /// `gradeKey` 는 `0`, `1`, `1.5`, `2`, `2.5`, `3`, `4`, `5`, `6`, `hyperpassive`, `hyperactive`.
    public static func skills(gradeKey: String) -> Self { Self(kind: .skills(grade: gradeKey)) { $0.skills.isEmpty } }
}

extension CharacterResource where Response == LinkSkills {
    public static var linkSkills: Self { Self(kind: .linkSkills) { $0.received.isEmpty && $0.own == nil } }
}

extension CharacterResource where Response == SymbolEquipment {
    public static var symbolEquipment: Self { Self(kind: .symbolEquipment) { $0.symbols.isEmpty } }
}

extension CharacterResource where Response == HexaMatrix {
    public static var hexaMatrix: Self { Self(kind: .hexaMatrix) { $0.cores.isEmpty } }
}

extension CharacterResource where Response == HexaMatrixStat {
    public static var hexaMatrixStat: Self { Self(kind: .hexaMatrixStat) { $0.activeCores.isEmpty && $0.presetCores.isEmpty } }
}

extension CharacterResource where Response == PetEquipment {
    public static var petEquipment: Self { Self(kind: .petEquipment) { $0.pets.isEmpty } }
}

extension CharacterResource where Response == CashItemEquipment {
    public static var cashItemEquipment: Self { Self(kind: .cashItemEquipment) { $0.base.isEmpty && $0.presets.allSatisfy(\.isEmpty) } }
}

extension CharacterResource where Response == CharacterScheduler {
    public static var scheduler: Self { Self(kind: .scheduler) { $0.isEmpty } }
}
