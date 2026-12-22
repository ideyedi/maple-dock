import Foundation

public struct CharacterBasic: Sendable, Decodable {
    public let name: String
    public let world: String
    public let job: String
    public let level: Int
    public let experience: Int
    /// 현재 레벨에서 채운 경험치 비율(%). 응답 그대로의 문자열이다.
    public let experienceRate: String
    public let guild: String?
    public let imageURL: URL?
    /// 생성일. 응답은 `2026-12-17T00:00+09:00` 형식이다.
    public let createdOn: GameDate?

    enum CodingKeys: String, CodingKey {
        case name = "character_name"
        case world = "world_name"
        case job = "character_class"
        case level = "character_level"
        case experience = "character_exp"
        case experienceRate = "character_exp_rate"
        case guild = "character_guild_name"
        case imageURL = "character_image"
        case createdOn = "character_date_create"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        name = try container.decode(String.self, forKey: .name)
        world = try container.decode(String.self, forKey: .world)
        job = try container.decode(String.self, forKey: .job)
        level = try container.decode(Int.self, forKey: .level)
        experience = try container.decode(Int.self, forKey: .experience)
        experienceRate = try container.decode(String.self, forKey: .experienceRate)
        guild = try container.decodeIfPresent(String.self, forKey: .guild)
        imageURL = try container.decodeIfPresent(URL.self, forKey: .imageURL)
        createdOn = try container.decodeIfPresent(String.self, forKey: .createdOn).flatMap { GameDate(String($0.prefix(10))) }
    }
}
