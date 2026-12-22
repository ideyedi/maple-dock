import Foundation
import MapleModels

/// 요청 하나와 그 응답 형식. 응답은 원본으로 저장하고 읽을 때 풀기 때문에 호출과 해석을 나눠 둔다.
public struct Endpoint<Response: Decodable & Sendable>: Sendable {
    let path: String
    let query: [URLQueryItem]

    public func decode(_ data: Data) throws -> Response {
        try JSONDecoder().decode(Response.self, from: data)
    }
}

extension Endpoint where Response == CharacterList {
    /// 키를 발급받은 계정의 캐릭터 목록.
    public static var characterList: Self { Self(path: "character/list", query: []) }
}

extension Endpoint where Response == AccountID {
    /// 키를 발급받은 계정.
    package static var accountID: Self { Self(path: "ouid", query: []) }
}

extension Endpoint where Response == CharacterID {
    public static func characterID(name: String) -> Self {
        Self(path: "id", query: [URLQueryItem(name: "character_name", value: name)])
    }
}

extension Endpoint where Response == EnhancementPage {
    /// 키를 발급받은 계정의 강화 이력. 다음 장은 cursor 로만 부른다.
    package static func enhancements(_ kind: EnhancementKind, on date: GameDate, cursor: String?) -> Self {
        Self(path: "history/\(kind.rawValue)", query: [
            URLQueryItem(name: "count", value: "1000"),
            cursor.map { URLQueryItem(name: "cursor", value: $0) } ?? URLQueryItem(name: "date", value: date.description),
        ])
    }
}

extension Endpoint {
    /// 날짜를 생략하면 최신 값이 온다. 오늘 날짜를 넣으면 오류가 난다.
    public static func character(
        _ resource: CharacterResource<Response>,
        ocid: String,
        on date: GameDate? = nil
    ) -> Self {
        var query = [URLQueryItem(name: "ocid", value: ocid)]
        if let date { query.append(URLQueryItem(name: "date", value: date.description)) }
        return Self(path: resource.kind.path, query: query + resource.kind.query)
    }
}

private extension CharacterResourceKind {
    var path: String {
        switch self {
        case .basic: "character/basic"
        case .stat: "character/stat"
        case .itemEquipment: "character/item-equipment"
        case .skills: "character/skill"
        case .linkSkills: "character/link-skill"
        case .symbolEquipment: "character/symbol-equipment"
        case .hexaMatrix: "character/hexamatrix"
        case .hexaMatrixStat: "character/hexamatrix-stat"
        case .petEquipment: "character/pet-equipment"
        case .cashItemEquipment: "character/cashitem-equipment"
        case .scheduler: "scheduler/character-state"
        }
    }

    var query: [URLQueryItem] {
        switch self {
        case .skills(let grade): [URLQueryItem(name: "character_skill_grade", value: "\(grade)")]
        case .basic, .stat, .itemEquipment, .linkSkills,
            .symbolEquipment, .hexaMatrix, .hexaMatrixStat,
            .petEquipment, .cashItemEquipment, .scheduler: []
        }
    }
}
