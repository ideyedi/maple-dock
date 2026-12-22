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

    enum CodingKeys: String, CodingKey {
        case name = "character_name"
        case world = "world_name"
        case job = "character_class"
        case level = "character_level"
        case experience = "character_exp"
        case experienceRate = "character_exp_rate"
        case guild = "character_guild_name"
        case imageURL = "character_image"
    }
}
