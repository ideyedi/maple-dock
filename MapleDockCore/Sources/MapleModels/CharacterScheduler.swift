import Foundation

/// 캐릭터 스케줄러 상태 (`scheduler/character-state`).
public struct CharacterScheduler: Sendable, Decodable {
    public let daily: [SchedulerEntry]
    public let weekly: [SchedulerEntry]
    public let boss: [SchedulerEntry]
    public let weeklyBossClearCount: Int?
    public let weeklyBossClearLimitCount: Int?

    public var isEmpty: Bool { daily.isEmpty && weekly.isEmpty && boss.isEmpty }

    enum CodingKeys: String, CodingKey {
        case dailyContents = "daily_contents"
        case dailyContent = "daily_content"
        case weeklyContents = "weekly_contents"
        case weeklyContent = "weekly_content"
        case boss
        case bossContents = "boss_contents"
        case weeklyBossClearCount = "weekly_boss_clear_count"
        case weeklyBossClearLimitCount = "weekly_boss_clear_limit_count"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        daily = try container.decodeIfPresent([SchedulerEntry].self, forKey: .dailyContents)
            ?? container.decodeIfPresent([SchedulerEntry].self, forKey: .dailyContent)
            ?? []
        weekly = try container.decodeIfPresent([SchedulerEntry].self, forKey: .weeklyContents)
            ?? container.decodeIfPresent([SchedulerEntry].self, forKey: .weeklyContent)
            ?? []
        let bossRows = try container.decodeIfPresent([SchedulerEntry].self, forKey: .bossContents)
            ?? container.decodeIfPresent([SchedulerEntry].self, forKey: .boss)
            ?? []
        boss = bossRows.sorted { ($0.listOrderNo ?? Int.max) < ($1.listOrderNo ?? Int.max) }
        weeklyBossClearCount = try container.decodeFlexibleInt(forKey: .weeklyBossClearCount)
        weeklyBossClearLimitCount = try container.decodeFlexibleInt(forKey: .weeklyBossClearLimitCount)
    }
}

public struct SchedulerEntry: Sendable, Equatable, Decodable, Identifiable {
    public var id: String {
        [name, difficulty ?? "", cycle ?? "", listOrderNo.map(String.init) ?? ""].joined(separator: ":")
    }
    public let name: String
    public let type: String?
    public let difficulty: String?
    public let cycle: String?
    public let listOrderNo: Int?
    public let isRegistered: Bool
    public let nowCount: Int?
    public let maxCount: Int?
    public let questState: String?
    public let isComplete: Bool

    /// `2 / 3` 같은 진행 현황 문구. 횟수 정보가 없으면 nil.
    public var countText: String? {
        guard let maxCount, maxCount > 0 else { return nil }
        return "\(nowCount ?? 0) / \(maxCount)"
    }

    /// API 의 `bossDaily` / `bossWeekly` / `bossMonthly` 를 사람이 읽기 쉬운 말로 바꾼다.
    public var cycleLabel: String? {
        guard let cycle, !cycle.isEmpty else { return nil }
        return switch cycle {
        case "bossDaily": "일간"
        case "bossWeekly": "주간"
        case "bossMonthly": "월간"
        default: cycle
        }
    }

    enum CodingKeys: String, CodingKey {
        case contentName = "content_name"
        case bossName = "boss_name"
        case name
        case type
        case bossDifficulty = "boss_difficulty"
        case difficulty
        case cycle
        case listOrderNo = "list_order_no"
        case registrationFlag = "registration_flag"
        case nowCount = "now_count"
        case maxCount = "max_count"
        case questState = "quest_state"
        case completeFlag = "complete_flag"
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
        type = try container.decodeIfPresent(String.self, forKey: .type)
        difficulty = try container.decodeIfPresent(String.self, forKey: .difficulty)
            ?? container.decodeIfPresent(String.self, forKey: .bossDifficulty)
        cycle = try container.decodeIfPresent(String.self, forKey: .cycle)
        listOrderNo = try container.decodeFlexibleInt(forKey: .listOrderNo)
        isRegistered = Self.decodeFlag(container, forKey: .registrationFlag) ?? true
        nowCount = try container.decodeFlexibleInt(forKey: .nowCount)
        maxCount = try container.decodeFlexibleInt(forKey: .maxCount)
        questState = try container.decodeIfPresent(String.self, forKey: .questState)

        // 공식 스펙: 보스는 `complete_flag`("true"/"false"), 퀘스트는 `quest_state`("2": 완료), 콘텐츠는 `now_count >= max_count`.
        if let flagged = Self.decodeFlag(container, forKey: .completeFlag)
            ?? Self.decodeFlag(container, forKey: .complete)
            ?? Self.decodeFlag(container, forKey: .isComplete)
            ?? Self.decodeFlag(container, forKey: .clear) {
            isComplete = flagged
        } else if type == "quest", let questState {
            isComplete = questState == "2"
        } else if let maxCount, maxCount > 0, let nowCount {
            isComplete = nowCount >= maxCount
        } else if let questState {
            isComplete = questState == "2"
        } else {
            isComplete = false
        }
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
