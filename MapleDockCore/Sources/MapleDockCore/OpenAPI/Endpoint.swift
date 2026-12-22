import Foundation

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

extension Endpoint where Response == CharacterID {
    public static func characterID(name: String) -> Self {
        Self(path: "id", query: [URLQueryItem(name: "character_name", value: name)])
    }
}

extension Endpoint where Response == EnhancementPage {
    /// 키를 발급받은 계정의 강화 이력. 다음 장은 cursor 로만 부른다.
    static func enhancements(_ kind: EnhancementKind, on date: GameDate, cursor: String?) -> Self {
        Self(path: "history/\(kind.rawValue)", query: [
            URLQueryItem(name: "count", value: "1000"),
            cursor.map { URLQueryItem(name: "cursor", value: $0) } ?? URLQueryItem(name: "date", value: date.description),
        ])
    }
}

/// 캐릭터별로 조회하는 정보. 날짜별 기록을 남기는 단위이기도 하다.
public struct CharacterResource<Response: Decodable & Sendable>: Sendable {
    /// 저장할 때 구분하는 이름.
    let name: String
    let path: String
    let query: [URLQueryItem]

    init(name: String, path: String? = nil, query: [URLQueryItem] = []) {
        self.name = name
        self.path = path ?? name
        self.query = query
    }
}

extension CharacterResource where Response == CharacterBasic {
    public static var basic: Self { Self(name: "basic") }
}

extension CharacterResource where Response == CharacterStat {
    public static var stat: Self { Self(name: "stat") }
}

extension CharacterResource where Response == ItemEquipment {
    public static var itemEquipment: Self { Self(name: "item-equipment") }
}

extension CharacterResource where Response == CharacterSkills {
    /// `grade` 는 전직 차수(4, 5, 6).
    public static func skills(grade: Int) -> Self {
        Self(name: "skill-\(grade)", path: "skill", query: [URLQueryItem(name: "character_skill_grade", value: "\(grade)")])
    }
}

extension CharacterResource where Response == LinkSkills {
    public static var linkSkills: Self { Self(name: "link-skill") }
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
        return Self(path: "character/\(resource.path)", query: query + resource.query)
    }
}
