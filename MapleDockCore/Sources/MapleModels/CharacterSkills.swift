import Foundation

public struct Skill: Sendable, Equatable, Decodable {
    public let name: String
    public let level: Int
    public let summary: String?
    /// 지금 레벨의 효과.
    public let effect: String?
    public let iconURL: URL?

    enum CodingKeys: String, CodingKey {
        case name = "skill_name"
        case level = "skill_level"
        case summary = "skill_description"
        case effect = "skill_effect"
        case iconURL = "skill_icon"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        name = (try container.decodeIfPresent(String.self, forKey: .name))?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        level = try container.decodeFlexibleInt(forKey: .level) ?? 0
        summary = try container.decodeIfPresent(String.self, forKey: .summary)
        effect = try container.decodeIfPresent(String.self, forKey: .effect)
        iconURL = try container.decodeOptionalURL(forKey: .iconURL)
    }
}

/// 한 전직 차수의 스킬.
public struct CharacterSkills: Sendable, Decodable {
    public let skills: [Skill]

    enum CodingKeys: String, CodingKey {
        case skills = "character_skill"
    }

    public init(from decoder: any Decoder) throws {
        let decoded = try decoder.container(keyedBy: CodingKeys.self).decodeIfPresent([Skill].self, forKey: .skills) ?? []
        skills = decoded.filter { !$0.name.isEmpty }
    }
}

public struct LinkSkills: Sendable, Decodable {
    /// 다른 캐릭터에게서 받은 링크 스킬.
    public let received: [Skill]
    /// 이 캐릭터의 링크 스킬. Lv.70 미만 등 아직 열리지 않아 비어 오면 nil.
    public let own: Skill?

    enum CodingKeys: String, CodingKey {
        case received = "character_link_skill"
        case own = "character_owned_link_skill"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        let decodedReceived = try container.decodeIfPresent([Skill].self, forKey: .received) ?? []
        received = decodedReceived.filter { !$0.name.isEmpty }
        let decodedOwn = try container.decodeIfPresent(Skill.self, forKey: .own)
        own = decodedOwn?.name.isEmpty == false ? decodedOwn : nil
    }
}
