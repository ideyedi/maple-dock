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

// date 를 생략하면 최신 값이 온다. 오늘 날짜를 넣으면 오류가 난다.
extension Endpoint where Response == CharacterBasic {
    public static func basic(ocid: String, on date: GameDate? = nil) -> Self {
        character("basic", ocid: ocid, on: date)
    }
}

extension Endpoint where Response == CharacterStat {
    public static func stat(ocid: String, on date: GameDate? = nil) -> Self {
        character("stat", ocid: ocid, on: date)
    }
}

extension Endpoint where Response == ItemEquipment {
    public static func itemEquipment(ocid: String, on date: GameDate? = nil) -> Self {
        character("item-equipment", ocid: ocid, on: date)
    }
}

extension Endpoint {
    private static func character(_ name: String, ocid: String, on date: GameDate?) -> Self {
        var query = [URLQueryItem(name: "ocid", value: ocid)]
        if let date { query.append(URLQueryItem(name: "date", value: date.description)) }
        return Self(path: "character/\(name)", query: query)
    }
}
