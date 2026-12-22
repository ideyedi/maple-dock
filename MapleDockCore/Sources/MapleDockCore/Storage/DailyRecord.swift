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
}

extension SnapshotStore {
    /// 저장된 기록을 날짜순으로 읽는다. 서버를 부르지 않는다.
    public func history(ocid: String, from first: GameDate) throws -> [DailyRecord] {
        let basics = try records(HistoryBasic.self, CharacterResource.basic.name, ocid: ocid, from: first)
        let stats = try records(HistoryStat.self, CharacterResource.stat.name, ocid: ocid, from: first)
        let presets = try records(HistoryPreset.self, CharacterResource.itemEquipment.name, ocid: ocid, from: first)
        return Set(basics.keys).union(stats.keys).sorted().map { date in
            DailyRecord(
                date: date,
                level: basics[date]?.level,
                experienceRate: basics[date]?.experienceRate.flatMap(Double.init),
                combatPower: stats[date]?.combatPower,
                preset: presets[date]?.number
            )
        }
    }

    private func records<Value: Decodable>(
        _ type: Value.Type,
        _ resource: String,
        ocid: String,
        from first: GameDate
    ) throws -> [GameDate: Value] {
        let rows = try database.rows(
            "SELECT date, body FROM record WHERE ocid = ? AND resource = ? AND date >= ?",
            [.text(ocid), .text(resource), .text(first.description)]
        ) { (GameDate(SQLiteDatabase.text($0, 0)), try Self.decode(type, from: SQLiteDatabase.blob($0, 1))) }
        return Dictionary(uniqueKeysWithValues: rows.compactMap { date, value in date.map { ($0, value) } })
    }
}

// 접속하지 않은 날 등은 값이 비어 올 수 있다. 화면용 모델과 달리 빠진 값을 오류로 보지 않는다.

private struct HistoryBasic: Decodable {
    let level: Int?
    let experienceRate: String?

    enum CodingKeys: String, CodingKey {
        case level = "character_level"
        case experienceRate = "character_exp_rate"
    }
}

private struct HistoryStat: Decodable {
    struct Stat: Decodable {
        let name: String?
        let value: String?

        enum CodingKeys: String, CodingKey {
            case name = "stat_name"
            case value = "stat_value"
        }
    }

    let stats: [Stat]?

    enum CodingKeys: String, CodingKey {
        case stats = "final_stat"
    }

    var combatPower: Int? { stats?.first { $0.name == "전투력" }?.value.flatMap { Int($0) } }
}

private struct HistoryPreset: Decodable {
    let number: Int?

    enum CodingKeys: String, CodingKey {
        case number = "preset_no"
    }
}
