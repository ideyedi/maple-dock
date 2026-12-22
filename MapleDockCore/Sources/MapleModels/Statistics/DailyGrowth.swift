/// 하루 동안 오른 레벨. 경험치 비율까지 넣어 272 레벨 50% 를 272.5 로 센다.
public struct DailyGrowth: Sendable, Equatable, Identifiable {
    public let date: GameDate
    public let levels: Double
    /// 이날까지 7일의 하루 평균. 그중 값이 있는 날이 나흘이 안 되면 nil.
    public let weeklyAverage: Double?

    public var id: GameDate { date }
}

extension [DailyRecord] {
    /// 날짜순 기록에서 하루 성장량을 구한다. 전날 기록이 없는 날은 며칠치인지 나눌 수 없어 뺀다.
    public var dailyGrowth: [DailyGrowth] {
        var gains: [(date: GameDate, levels: Double)] = []
        for (before, after) in zip(self, dropFirst()) {
            guard before.date.adding(days: 1) == after.date, let old = before.height, let new = after.height else { continue }
            gains.append((after.date, new - old))
        }
        return gains.enumerated().map { index, gain in
            let week = gains[Swift.max(0, index - 6)...index].filter { $0.date > gain.date.adding(days: -7) }
            let average = week.count >= 4 ? week.map(\.levels).reduce(0, +) / Double(week.count) : nil
            return DailyGrowth(date: gain.date, levels: gain.levels, weeklyAverage: average)
        }
    }
}

extension DailyRecord {
    /// 레벨과 경험치 비율을 이은 값. 272 레벨 50% 는 272.5.
    public var height: Double? { level.map { Double($0) + (experienceRate ?? 0) / 100 } }
}
