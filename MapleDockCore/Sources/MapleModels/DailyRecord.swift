/// 하루치 기록에서 추이를 그리는 데 쓰는 값. 서버가 비워 보낸 값은 nil 이다.
public struct DailyRecord: Sendable, Equatable, Identifiable {
    public let date: GameDate
    public let level: Int?
    /// 현재 레벨에서 채운 경험치 비율(%).
    public let experienceRate: Double?
    public let combatPower: Int?
    /// 그날 적용돼 있던 장비 프리셋. 전투력은 이 프리셋 기준이다.
    public let preset: Int?

    public var id: GameDate { date }

    package init(date: GameDate, level: Int?, experienceRate: Double?, combatPower: Int?, preset: Int?) {
        self.date = date
        self.level = level
        self.experienceRate = experienceRate
        self.combatPower = combatPower
        self.preset = preset
    }
}
