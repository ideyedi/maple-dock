import Foundation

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

/// 추이는 며칠치를 한꺼번에 읽는다. 그때마다 원본을 풀면 1년에 1초 가까이 걸려, 쓰는 값만 기록할 때 뽑아 둔다.
/// 원본에서 언제든 다시 만들 수 있으므로 뽑는 값이 바뀌면 `summaryVersion` 을 올린다.
extension SnapshotStore {
    private static let summaryVersion = 2

    static let dailyTable = """
        CREATE TABLE IF NOT EXISTS daily (
            ocid TEXT NOT NULL, date TEXT NOT NULL,
            level INTEGER, experience_rate REAL, combat_power INTEGER, preset INTEGER, gear BLOB,
            PRIMARY KEY (ocid, date)
        )
        """

    /// 저장된 기록을 날짜순으로 읽는다. 서버를 부르지 않는다.
    public func history(ocid: String, from first: GameDate) throws -> [DailyRecord] {
        try prepareSummaries()
        return try database.rows(
            """
            SELECT date, level, experience_rate, combat_power, preset FROM daily
            WHERE ocid = ? AND date >= ? ORDER BY date
            """,
            [.text(ocid), .text(first.description)]
        ) { row -> DailyRecord? in
            GameDate(SQLiteDatabase.text(row, 0)).map {
                DailyRecord(
                    date: $0,
                    level: SQLiteDatabase.optionalInteger(row, 1),
                    experienceRate: SQLiteDatabase.optionalReal(row, 2),
                    combatPower: SQLiteDatabase.optionalInteger(row, 3),
                    preset: SQLiteDatabase.optionalInteger(row, 4)
                )
            }
        }.compactMap(\.self)
    }

    /// 요약을 뽑는 방식이 바뀌었으면 원본에서 다시 만든다.
    func prepareSummaries() throws {
        guard !summariesReady else { return }
        let saved = try database.firstRow("PRAGMA user_version", []) { SQLiteDatabase.integer($0, 0) }
        if saved != Self.summaryVersion {
            let keys = try database.rows("SELECT ocid, resource, date FROM record") {
                (SQLiteDatabase.text($0, 0), SQLiteDatabase.text($0, 1), SQLiteDatabase.text($0, 2))
            }
            try database.transaction {
                try database.execute("DROP TABLE daily")
                try database.execute(Self.dailyTable)
                for (ocid, resource, date) in keys {
                    let body = try database.firstRow(
                        "SELECT body FROM record WHERE ocid = ? AND resource = ? AND date = ?",
                        [.text(ocid), .text(resource), .text(date)]
                    ) { try Self.decompress(SQLiteDatabase.blob($0, 0)) }
                    if let body { try saveSummary(of: body, resource: resource, ocid: ocid, date: date) }
                }
                try database.execute("PRAGMA user_version = \(Self.summaryVersion)")
            }
        }
        summariesReady = true
    }

    /// 원본은 따로 남으므로, 풀지 못한 값은 비워 둔다.
    func saveSummary(of body: Data, resource: String, ocid: String, date: String) throws {
        let decoder = JSONDecoder()
        switch resource {
        case CharacterResource.basic.name:
            let basic = try? decoder.decode(HistoryBasic.self, from: body)
            try updateDaily(ocid, date, [
                ("level", .optional(basic?.level)),
                ("experience_rate", .optional(basic?.experienceRate.flatMap(Double.init))),
            ])
        case CharacterResource.stat.name:
            let stat = try? decoder.decode(HistoryStat.self, from: body)
            try updateDaily(ocid, date, [("combat_power", .optional(stat?.combatPower))])
        case CharacterResource.itemEquipment.name:
            let equipment = try? decoder.decode(HistoryEquipment.self, from: body)
            let encoder = JSONEncoder()
            encoder.outputFormatting = .sortedKeys
            try updateDaily(ocid, date, [
                ("preset", .optional(equipment?.preset)),
                ("gear", try equipment?.gear.map { .blob(try encoder.encode($0)) } ?? .null),
            ])
        default:
            break
        }
    }

    private func updateDaily(_ ocid: String, _ date: String, _ values: [(column: String, value: SQLiteDatabase.Value)]) throws {
        let columns = values.map(\.column)
        try database.execute(
            """
            INSERT INTO daily (ocid, date, \(columns.joined(separator: ", ")))
            VALUES (?, ?, \(columns.map { _ in "?" }.joined(separator: ", ")))
            ON CONFLICT (ocid, date) DO UPDATE SET \(columns.map { "\($0) = excluded.\($0)" }.joined(separator: ", "))
            """,
            [.text(ocid), .text(date)] + values.map(\.value)
        )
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

private struct HistoryEquipment: Decodable {
    struct Item: Decodable {
        let slot: String
        let state: GearItem.State

        enum CodingKeys: String, CodingKey {
            case slot = "item_equipment_slot"
            case name = "item_name"
            case starforce
            case potentialGrade = "potential_option_grade"
            case potential1 = "potential_option_1"
            case potential2 = "potential_option_2"
            case potential3 = "potential_option_3"
            case additionalGrade = "additional_potential_option_grade"
            case additional1 = "additional_potential_option_1"
            case additional2 = "additional_potential_option_2"
            case additional3 = "additional_potential_option_3"
        }

        init(from decoder: any Decoder) throws {
            let container = try decoder.container(keyedBy: CodingKeys.self)
            func potential(_ grade: CodingKeys, _ lines: [CodingKeys]) throws -> GearItem.Potential? {
                guard let grade = try container.decodeIfPresent(String.self, forKey: grade) else { return nil }
                return .init(grade: grade, lines: try lines.compactMap { try container.decodeIfPresent(String.self, forKey: $0) })
            }
            slot = try container.decode(String.self, forKey: .slot)
            state = GearItem.State(
                name: try container.decode(String.self, forKey: .name),
                starforce: try container.decodeFlexibleInt(forKey: .starforce) ?? 0,
                potential: try potential(.potentialGrade, [.potential1, .potential2, .potential3]),
                additionalPotential: try potential(.additionalGrade, [.additional1, .additional2, .additional3])
            )
        }
    }

    let preset: Int?
    let preset1: [Item]?
    let preset2: [Item]?
    let preset3: [Item]?

    enum CodingKeys: String, CodingKey {
        case preset = "preset_no"
        case preset1 = "item_equipment_preset_1"
        case preset2 = "item_equipment_preset_2"
        case preset3 = "item_equipment_preset_3"
    }

    /// 프리셋이 하나도 오지 않았으면 nil.
    var gear: [GearItem]? {
        let presets = [preset1, preset2, preset3]
        guard presets.contains(where: { $0?.isEmpty == false }) else { return nil }
        return GearItem.grouped(presets.map { ($0 ?? []).map { ($0.slot, $0.state) } })
    }
}
