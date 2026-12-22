import Foundation
import Testing
@testable import MapleModels
@testable import MapleStorage

struct DayLogTests {
    private let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
    private let day = GameDate("2026-12-20")!

    private func item(_ slot: String, _ name: String, star: Int = 0, grade: String? = nil, line: String = "STR +9%") -> String {
        let potential = grade.map { #","potential_option_grade":"\#($0)","potential_option_1":"\#(line)""# } ?? ""
        return #"{"item_equipment_slot":"\#(slot)","item_name":"\#(name)","starforce":"\#(star)"\#(potential)}"#
    }

    private func body(preset: Int = 1, _ presets: [[String]]) -> Data {
        let lists = presets.enumerated().map { #""item_equipment_preset_\#($0.offset + 1)":[\#($0.element.joined(separator: ","))]"# }
        return Data(#"{"preset_no":\#(preset),\#(lists.joined(separator: ","))}"#.utf8)
    }

    private func logs(_ days: [(GameDate, Data)]) async throws -> [DayLog] {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: directory.appending(path: "s.sqlite"))
        // 채우기는 최근 날짜부터 하므로 저장 순서가 결과를 바꾸면 안 된다.
        for (date, body) in days.reversed() { try await store.saveRecord(body, for: .itemEquipment, ocid: "a", on: date) }
        return try await store.dayLogs(ocid: "a")
    }

    @Test func 같은_변화는_프리셋을_묶고_최근_날짜부터_온다() async throws {
        let old = [item("무기", "검", star: 17), item("모자", "모자")], new = [item("무기", "검", star: 18), item("모자", "모자")]
        let logs = try await logs([(day, body([old, old, old])), (day.adding(days: 1), body([new, new, old]))])
        #expect(logs.map(\.id) == [day.adding(days: 1), day])
        #expect(logs[0].gear.count == 1)
        #expect(logs[0].gear[0].presets == [1, 2])
        #expect(logs[0].gear[0].before?.starforce == 17)
        #expect(logs[0].gear[0].after?.starforce == 18)
        #expect(logs[1].previous == nil)
        #expect(logs[1].gear.isEmpty)
    }

    @Test func 프리셋만_바꾼_날은_장비_변화가_없다() async throws {
        let boss = [item("무기", "보스 검")], hunt = [item("무기", "사냥 검")]
        let logs = try await logs([(day, body(preset: 1, [boss, hunt, []])), (day.adding(days: 1), body(preset: 2, [boss, hunt, []]))])
        #expect(logs[0].gear.isEmpty)
        #expect(logs[0].previous?.preset == 1)
        #expect(logs[0].record.preset == 2)
    }

    @Test func 교체_착용_해제_잠재_변화() async throws {
        let old = [item("무기", "검"), item("모자", "모자"), item("장갑", "장갑", grade: "유니크")]
        let new = [item("무기", "도끼"), item("신발", "신발"), item("장갑", "장갑", grade: "레전드리")]
        let logs = try await logs([(day, body([old])), (day.adding(days: 1), body([new]))])
        let changes = Dictionary(uniqueKeysWithValues: logs[0].gear.map { ($0.slot, $0) })
        #expect(changes["무기"]?.after?.name == "도끼")
        #expect(changes["모자"]?.after == nil)
        #expect(changes["신발"]?.before == nil)
        #expect(changes["장갑"]?.before?.potential?.grade == "유니크")
        #expect(changes["장갑"]?.after?.potential?.grade == "레전드리")
    }

    @Test func 빈_날은_건너뛰고_앞_장비와_견준다() async throws {
        let logs = try await logs([
            (day, body([[item("무기", "검", star: 10)]])),
            (day.adding(days: 1), Data(#"{"preset_no":null,"item_equipment_preset_1":null}"#.utf8)),
            (day.adding(days: 3), body([[item("무기", "검", star: 12)]])),
        ])
        #expect(logs[1].gear.isEmpty)
        #expect(logs[0].gear.first?.before?.starforce == 10)
    }

    @Test func 비어_온_날의_기록은_nil() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: directory.appending(path: "s.sqlite"))
        try await store.saveRecord(Data(#"{"character_name":null}"#.utf8), for: .basic, ocid: "a", on: day)
        #expect(try await store.recordIfComplete(.basic, ocid: "a", on: day) == nil)
        #expect(try await store.recordIfComplete(.stat, ocid: "a", on: day) == nil)
    }
}
