import Foundation
import Testing
@testable import MapleModels
@testable import MapleOpenAPI
@testable import MapleStorage
@testable import MapleSync

/// 서버가 약속과 다른 응답을 보내도 저장소를 더럽히거나 앱이 죽지 않아야 한다.
struct BrokenResponseTests {
    private let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
    private let day = GameDate("2026-12-21")!

    private func store() throws -> SnapshotStore { try SnapshotStore(fileURL: directory.appending(path: "s.sqlite")) }

    private func loader(_ body: String, _ store: SnapshotStore) throws -> SnapshotLoader {
        let limiter = CallLimiter(limits: CallLimits(perSecond: 1000, perDay: 10), usageStore: MemoryUsageStore())
        return SnapshotLoader(
            client: OpenAPIClient(apiKey: try #require(APIKey("dummy")), limiter: limiter, transport: StubTransport(200, body)),
            store: store
        )
    }

    @Test(arguments: ["<html>점검</html>", "", "[]", "null", "\"점검\"", #"{"character_level":"#])
    func JSON_객체가_아니면_저장하지_않는다(body: String) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        await #expect(throws: (any Error).self) { try await loader(body, store).loadRecord(.basic, ocid: "a", on: day) }
        #expect(try await !store.hasRecord(.basic, ocid: "a", on: day))
        await #expect(throws: (any Error).self) { try await loader(body, store).refresh(.basic, ocid: "a") }
        #expect(try await store.latestFetchDate(.basic, ocid: "a") == nil)
    }

    @Test func 깨진_기록이_있어도_나머지_요약은_다시_만든다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        try await loader(#"{"character_level":250}"#, store()).loadRecord(.basic, ocid: "a", on: day)
        let old = try SQLiteDatabase(path: directory.appending(path: "s.sqlite").path())
        try old.execute("INSERT INTO record (ocid, resource, date, body) VALUES ('a', 'basic', '2026-12-20', x'00FF')")
        try old.execute("PRAGMA user_version = 0")
        #expect(try await store().history(ocid: "a", from: day.adding(days: -1)).map(\.level) == [250])
    }

    @Test func 지나치게_큰_수는_받지_않는다() throws {
        func item(_ star: String) throws -> EquippedItem {
            try JSONDecoder().decode(EquippedItem.self, from: Data(
                #"{"item_equipment_slot":"모자","item_equipment_part":"모자","item_name":"-","starforce":\#(star)}"#.utf8
            ))
        }
        #expect(try item("\"25\"").starforce == 25)
        for star in ["9223372036854775807", "\"9223372036854775807\"", "\"-9223372036854775808\"", "1e30"] {
            #expect(throws: DecodingError.self) { try item(star) }
        }
    }

    /// 그래프와 전날 비교에 쓰는 값은 셈이 넘치지 않는 것만 남긴다.
    @Test(arguments: ["9223372036854775807", "-9223372036854775808"], ["inf", "nan", "1e300", "-5"])
    func 말이_안_되는_값은_요약에서_뺀다(number: String, rate: String) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        try await loader(#"{"character_level":\#(number),"character_exp_rate":"\#(rate)"}"#, store).loadRecord(.basic, ocid: "a", on: day)
        try await loader(#"{"final_stat":[{"stat_name":"전투력","stat_value":"\#(number)"}]}"#, store).loadRecord(.stat, ocid: "a", on: day)
        #expect(try await store.history(ocid: "a", from: day) == [
            DailyRecord(date: day, level: nil, experienceRate: nil, combatPower: nil, preset: nil),
        ])
    }

    @Test func 응답이_상한보다_크면_받다가_멈춘다() async throws {
        func bytes(_ count: Int) -> AsyncStream<UInt8> {
            AsyncStream { continuation in
                for _ in 0..<count { continuation.yield(0) }
                continuation.finish()
            }
        }
        #expect(try await URLSessionTransport.collect(bytes(8), limit: 8).count == 8)
        await #expect(throws: OpenAPIError.malformedResponse) { try await URLSessionTransport.collect(bytes(9), limit: 8) }
    }
}
