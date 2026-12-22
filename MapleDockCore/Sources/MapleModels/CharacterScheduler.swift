import Foundation

/// 캐릭터 스케줄러 상태 (`scheduler/character-state`).
public struct CharacterScheduler: Sendable, Decodable {
    public let daily: [SchedulerEntry]
    public let weekly: [SchedulerEntry]
    public let boss: [SchedulerEntry]

    public var isEmpty: Bool { daily.isEmpty && weekly.isEmpty && boss.isEmpty }

    enum CodingKeys: String, CodingKey {
        case dailyContents = "daily_contents"
        case dailyContent = "daily_content"
        case weeklyContents = "weekly_contents"
        case weeklyContent = "weekly_content"
        case boss
        case bossContents = "boss_contents"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        let dailyRows = try container.decodeIfPresent([SchedulerEntry].self, forKey: .dailyContents)
            ?? container.decodeIfPresent([SchedulerEntry].self, forKey: .dailyContent)
            ?? []
        let weeklyRows = try container.decodeIfPresent([SchedulerEntry].self, forKey: .weeklyContents)
            ?? container.decodeIfPresent([SchedulerEntry].self, forKey: .weeklyContent)
            ?? []
        let bossRows = try container.decodeIfPresent([SchedulerEntry].self, forKey: .boss)
            ?? container.decodeIfPresent([SchedulerEntry].self, forKey: .bossContents)
            ?? []
        daily = dailyRows
        weekly = weeklyRows
        boss = bossRows
    }
}

public struct SchedulerEntry: Sendable, Equatable, Decodable, Identifiable {
    public var id: String { difficulty.map { "\(name):\($0)" } ?? name }
    public let name: String
    public let difficulty: String?
    public let isComplete: Bool

    enum CodingKeys: String, CodingKey {
        case contentName = "content_name"
        case bossName = "boss_name"
        case name
        case bossDifficulty = "boss_difficulty"
        case difficulty
        case complete
        case isComplete = "is_complete"
        case clear
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        name = try container.decodeIfPresent(String.self, forKey: .contentName)
            ?? container.decodeIfPresent(String.self, forKey: .bossName)
            ?? container.decodeIfPresent(String.self, forKey: .name)
            ?? ""
        difficulty = try container.decodeIfPresent(String.self, forKey: .bossDifficulty)
            ?? container.decodeIfPresent(String.self, forKey: .difficulty)
        isComplete = Self.decodeFlag(container, forKey: .complete)
            ?? Self.decodeFlag(container, forKey: .isComplete)
            ?? Self.decodeFlag(container, forKey: .clear)
            ?? false
    }

    private static func decodeFlag(_ container: KeyedDecodingContainer<CodingKeys>, forKey key: CodingKeys) -> Bool? {
        guard container.contains(key), (try? container.decodeNil(forKey: key)) == false else { return nil }
        if let value = try? container.decode(Bool.self, forKey: key) { return value }
        if let value = try? container.decode(Int.self, forKey: key) { return value != 0 }
        if let text = try? container.decode(String.self, forKey: key) {
            switch text.trimmingCharacters(in: .whitespaces).lowercased() {
            case "true", "1", "y", "yes": return true
            case "false", "0", "n", "no": return false
            default: return nil
            }
        }
        return nil
    }
}
