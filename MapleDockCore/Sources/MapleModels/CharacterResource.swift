/// 캐릭터별로 조회하는 정보. 날짜별 기록을 남기는 단위이기도 하다.
public struct CharacterResource<Response: Decodable & Sendable>: Sendable {
    package let kind: CharacterResourceKind
}

package enum CharacterResourceKind: Sendable, Equatable {
    case basic, stat, itemEquipment, linkSkills
    case symbolEquipment, hexaMatrix, hexaMatrixStat
    case petEquipment, cashItemEquipment, scheduler
    /// 전직 차수(4, 5, 6)마다 따로 조회한다.
    case skills(grade: Int)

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
        let kinds: [Self] = [
            .basic, .stat, .itemEquipment, .linkSkills,
            .symbolEquipment, .hexaMatrix, .hexaMatrixStat,
            .petEquipment, .cashItemEquipment, .scheduler,
            .skills(grade: 4), .skills(grade: 5), .skills(grade: 6),
        ]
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
    public static var stat: Self { Self(kind: .stat) }
}

extension CharacterResource where Response == ItemEquipment {
    public static var itemEquipment: Self { Self(kind: .itemEquipment) }
}

extension CharacterResource where Response == CharacterSkills {
    /// `grade` 는 전직 차수(4, 5, 6).
    public static func skills(grade: Int) -> Self { Self(kind: .skills(grade: grade)) }
}

extension CharacterResource where Response == LinkSkills {
    public static var linkSkills: Self { Self(kind: .linkSkills) }
}

extension CharacterResource where Response == SymbolEquipment {
    public static var symbolEquipment: Self { Self(kind: .symbolEquipment) }
}

extension CharacterResource where Response == HexaMatrix {
    public static var hexaMatrix: Self { Self(kind: .hexaMatrix) }
}

extension CharacterResource where Response == HexaMatrixStat {
    public static var hexaMatrixStat: Self { Self(kind: .hexaMatrixStat) }
}

extension CharacterResource where Response == PetEquipment {
    public static var petEquipment: Self { Self(kind: .petEquipment) }
}

extension CharacterResource where Response == CashItemEquipment {
    public static var cashItemEquipment: Self { Self(kind: .cashItemEquipment) }
}

extension CharacterResource where Response == CharacterScheduler {
    public static var scheduler: Self { Self(kind: .scheduler) }
}
