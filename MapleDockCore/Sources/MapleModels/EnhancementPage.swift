/// 강화 이력의 종류. 값은 주소에 쓰는 이름이다.
package enum EnhancementKind: String, CaseIterable, Sendable {
    case starforce, cube, potential
}

/// 강화 이력 한 장. 종류마다 목록의 이름만 다르고 나머지 구조는 같다.
package struct EnhancementPage: Sendable, Decodable {
    package let count: Int
    package let nextCursor: String?
    package let starforce: [StarforceTry]
    package let potential: [PotentialTry]

    enum CodingKeys: String, CodingKey {
        case count
        case nextCursor = "next_cursor"
        case starforce = "starforce_history"
        case cube = "cube_history"
        case potential = "potential_history"
    }

    package init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        // 이력이 없는 날도 0 으로 온다. 없으면 강화 이력이 아닌 응답이라 0건으로 보면 안 된다.
        guard let count = try container.decodeFlexibleInt(forKey: .count) else {
            throw DecodingError.valueNotFound(Int.self, .init(codingPath: [CodingKeys.count], debugDescription: "건수가 없음"))
        }
        self.count = count
        // 마지막 장은 null 이나 빈 글자로 온다고 보고 둘 다 끝으로 다룬다.
        nextCursor = try container.decodeIfPresent(String.self, forKey: .nextCursor).flatMap { $0.isEmpty ? nil : $0 }
        starforce = try container.decodeIfPresent([StarforceTry].self, forKey: .starforce) ?? []
        potential = try container.decodeIfPresent([PotentialTry].self, forKey: .cube)
            ?? container.decodeIfPresent([PotentialTry].self, forKey: .potential) ?? []
    }

    package var dates: [String] { starforce.map(\.date) + potential.map(\.date) }
}

package struct StarforceTry: Sendable, Decodable {
    package let id: String
    /// `2026-12-21` 형식의 한국 날짜.
    package let date: String
    package let character: String
    package let before: Int
    package let after: Int
    package let isDestroyed: Bool
    /// 주문서나 특수 재화로 올렸으면 그 이름. 확률이 달라 보통 강화와 섞지 않는다.
    package let scroll: String?

    enum CodingKeys: String, CodingKey {
        case id
        case date = "date_create"
        case character = "character_name"
        case before = "before_starforce_count"
        case after = "after_starforce_count"
        case result = "item_upgrade_result"
        case scroll = "upgrade_item"
    }

    package init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        id = try container.decode(String.self, forKey: .id)
        date = String(try container.decode(String.self, forKey: .date).prefix(10))
        character = try container.decodeIfPresent(String.self, forKey: .character) ?? ""
        before = try container.decodeFlexibleInt(forKey: .before) ?? 0
        after = try container.decodeFlexibleInt(forKey: .after) ?? 0
        isDestroyed = try container.decodeIfPresent(String.self, forKey: .result)?.contains("파괴") ?? false
        scroll = try container.decodeIfPresent(String.self, forKey: .scroll).flatMap { $0.isEmpty ? nil : $0 }
    }
}

package struct PotentialTry: Sendable, Decodable {
    package let id: String
    package let date: String
    package let character: String
    /// 쓴 큐브의 이름이거나, 메소로 재설정한 잠재능력의 종류.
    package let source: String
    package let isGradeUp: Bool

    enum CodingKeys: String, CodingKey {
        case id
        case date = "date_create"
        case character = "character_name"
        case cube = "cube_type"
        case type = "potential_type"
        case before = "before_potential_option"
        case after = "after_potential_option"
        case additionalBefore = "before_additional_potential_option"
        case additionalAfter = "after_additional_potential_option"
    }

    private struct Option: Decodable { let grade: String? }

    package init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        id = try container.decode(String.self, forKey: .id)
        date = String(try container.decode(String.self, forKey: .date).prefix(10))
        character = try container.decodeIfPresent(String.self, forKey: .character) ?? ""
        source = try container.decodeIfPresent(String.self, forKey: .cube)
            ?? container.decodeIfPresent(String.self, forKey: .type).map { "\($0) 재설정" } ?? "알 수 없음"

        // 결과 문구의 형식이 문서에 없어, 앞뒤 옵션의 등급을 직접 견준다.
        func rank(_ key: CodingKeys) throws -> Int {
            let ranks = ["레어": 1, "에픽": 2, "유니크": 3, "레전드리": 4]
            let options = try container.decodeIfPresent([Option].self, forKey: key) ?? []
            return options.compactMap { $0.grade.flatMap { ranks[$0] } }.max() ?? 0
        }
        func rose(_ before: CodingKeys, _ after: CodingKeys) throws -> Bool {
            let old = try rank(before)
            return try old > 0 && rank(after) > old
        }
        isGradeUp = try rose(.before, .after) || rose(.additionalBefore, .additionalAfter)
    }
}
