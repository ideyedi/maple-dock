/// 캐릭터별로 조회하는 정보. 날짜별 기록을 남기는 단위이기도 하다.
public struct CharacterResource<Response: Decodable & Sendable>: Sendable {
    package let kind: CharacterResourceKind
}

package enum CharacterResourceKind: Sendable {
    case basic, stat, itemEquipment, linkSkills
    /// 전직 차수(4, 5, 6)마다 따로 조회한다.
    case skills(grade: Int)

    /// 저장할 때 구분하는 이름. 바꾸면 저장해 둔 기록을 찾지 못한다.
    package var name: String {
        switch self {
        case .basic: "basic"
        case .stat: "stat"
        case .itemEquipment: "item-equipment"
        case .linkSkills: "link-skill"
        case .skills(let grade): "skill-\(grade)"
        }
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
