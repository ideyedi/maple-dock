import Foundation
import Testing
@testable import MapleDockCore

struct StatisticsTests {
    private let first = GameDate("2026-12-01")!

    private func record(_ offset: Int, _ height: Double?) -> DailyRecord {
        DailyRecord(
            date: first.adding(days: offset),
            level: height.map { Int($0) },
            experienceRate: height.map { ($0 - $0.rounded(.down)) * 100 },
            combatPower: nil,
            preset: nil
        )
    }

    @Test func 레벨이_오른_날도_이어서_센다() {
        let growth = [record(0, 270.75), record(1, 271.25)].dailyGrowth
        #expect(growth == [DailyGrowth(date: first.adding(days: 1), levels: 0.5, weeklyAverage: nil)])
    }

    @Test func 빈_날과_빈_값은_뺀다() {
        let records = [record(0, 270), record(2, 271), record(3, nil), record(4, 272), record(5, 272.5)]
        #expect(records.dailyGrowth.map(\.date) == [first.adding(days: 5)])
    }

    @Test func 평균은_최근_7일만_본다() {
        // 첫날에 10, 그 뒤로 하루 1씩 오른다.
        let records = [record(0, 200)] + (1...9).map { record($0, 209 + Double($0)) }
        let growth = records.dailyGrowth
        #expect(growth[2].weeklyAverage == nil)
        #expect(growth[3].weeklyAverage == 13.0 / 4)
        #expect(growth[6].weeklyAverage == 16.0 / 7)
        #expect(growth[7].weeklyAverage == 1)
    }

    @Test func 장비를_구간과_등급으로_센다() throws {
        func item(_ star: Int, _ potential: String?, _ additional: String?) throws -> EquippedItem {
            let grades = [("potential_option_grade", potential), ("additional_potential_option_grade", additional)]
                .compactMap { key, grade in grade.map { #","\#(key)":"\#($0)""# } }.joined()
            let json = #"{"item_equipment_slot":"무기","item_equipment_part":"검","item_name":"검","starforce":"\#(star)"\#(grades)}"#
            return try JSONDecoder().decode(EquippedItem.self, from: Data(json.utf8))
        }
        let statistics = EquipmentStatistics(items: [
            try item(22, "레전드리", "에픽"), try item(17, "레전드리", nil), try item(18, "유니크", "에픽"), try item(0, nil, nil),
        ])
        #expect(statistics.totalStarforce == 57)
        #expect(statistics.starforce.map(\.count) == [1, 1, 1, 0, 0])
        #expect(statistics.grades.map(\.potential) == [2, 1, 0, 0])
        #expect(statistics.grades.map(\.additionalPotential) == [0, 0, 2, 0])
    }
}
