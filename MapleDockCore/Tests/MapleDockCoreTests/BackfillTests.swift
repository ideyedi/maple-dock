import Foundation
import Synchronization
import Testing
@testable import MapleModels
@testable import MapleOpenAPI
@testable import MapleStorage
@testable import MapleSync

struct BackfillTests {
    /// 주소를 보고 응답을 정하는 가짜 서버.
    private final class Server: HTTPTransport {
        let calls = Mutex<[String]>([])
        private let reply: @Sendable (_ resource: String, _ date: String) -> (Int, String)

        init(reply: @escaping @Sendable (String, String) -> (Int, String)) { self.reply = reply }

        func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
            let url = request.url!
            let date = URLComponents(url: url, resolvingAgainstBaseURL: false)!.queryItems!.first { $0.name == "date" }!.value!
            calls.withLock { $0.append("\(date) \(url.lastPathComponent)") }
            let (status, body) = reply(url.lastPathComponent, date)
            return (Data(body.utf8), HTTPURLResponse(url: url, statusCode: status, httpVersion: nil, headerFields: nil)!)
        }
    }

    private let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
    private let first = GameDate("2026-12-19")!
    private let last = GameDate("2026-12-21")!

    private func store() throws -> SnapshotStore { try SnapshotStore(fileURL: directory.appending(path: "s.sqlite")) }

    private func loader(_ server: Server, _ store: SnapshotStore, perDay: Int = 100) throws -> SnapshotLoader {
        SnapshotLoader(
            client: OpenAPIClient(
                apiKey: try #require(APIKey("dummy")),
                limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: perDay), usageStore: MemoryUsageStore()),
                transport: server
            ),
            store: store
        )
    }

    private static let bodies = [
        "basic": #"{"character_level":270,"character_exp_rate":"12.500"}"#,
        "stat": #"{"final_stat":[{"stat_name":"전투력","stat_value":"1000"}]}"#,
        "item-equipment": #"{"preset_no":2,"item_equipment":[]}"#,
    ]

    private static func error(_ code: String) -> (Int, String) { (400, #"{"error":{"name":"\#(code)","message":""}}"#) }

    @Test func 최근_날짜부터_채우고_다시_부르지_않는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { resource, _ in (200, Self.bodies[resource]!) }
        let loader = try loader(server, store)
        try await loader.loadRecord(.stat, ocid: "a", on: last)

        let plan = try await store.backfillPlan(ocid: "a", from: first, through: last)
        #expect(plan == BackfillPlan(days: [last, last.adding(days: -1), first], callCount: 8))

        try await loader.backfill(plan, ocid: "a") { _ in }
        let calledDates = server.calls.withLock { $0 }.map { String($0.prefix(10)) }
        #expect(calledDates == [
            "2026-12-21", "2026-12-21", "2026-12-21", "2026-12-20", "2026-12-20", "2026-12-20", "2026-12-19", "2026-12-19", "2026-12-19",
        ])
        #expect(try await store.backfillPlan(ocid: "a", from: first, through: last).days.isEmpty)
        #expect(try await store.history(ocid: "a", from: first).map(\.date) == [first, last.adding(days: -1), last])
        #expect(try await store.history(ocid: "a", from: last) == [
            DailyRecord(date: last, level: 270, experienceRate: 12.5, combatPower: 1000, preset: 2),
        ])
    }

    @Test(arguments: ["OPENAPI00004", "OPENAPI00009"])
    func 기록이_없는_날은_건너뛰고_계속한다(code: String) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { resource, date in date == "2026-12-20" ? Self.error(code) : (200, Self.bodies[resource]!) }
        let progress = Mutex(BackfillProgress())
        let plan = try await store.backfillPlan(ocid: "a", from: first, through: last)
        try await loader(server, store).backfill(plan, ocid: "a", today: last) { value in progress.withLock { $0 = value } }
        let result = progress.withLock { $0 }
        #expect(result.finished == 3)
        #expect(result.skipped == 1)
        #expect(server.calls.withLock(\.count) == 7)
        #expect(try await store.history(ocid: "a", from: first).map(\.date) == [first, last])

        // 갓 지난 날은 나중에 나올 수 있어 다시 부르고, 일주일이 지나면 없는 날로 본다.
        #expect(try await store.backfillPlan(ocid: "a", from: first, through: last).days == [GameDate("2026-12-20")!])
        let later = last.adding(days: 30)
        try await loader(server, store).backfill(plan, ocid: "a", today: later) { _ in }
        #expect(try await store.backfillPlan(ocid: "a", from: first, through: last, today: later).days.isEmpty)
    }

    @Test func 한도에_걸리면_멈추고_남은_날부터_이어진다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { resource, _ in (200, Self.bodies[resource]!) }
        let plan = try await store.backfillPlan(ocid: "a", from: first, through: last)
        await #expect(throws: OpenAPIError.dailyLimitReached) {
            try await loader(server, store, perDay: 4).backfill(plan, ocid: "a") { _ in }
        }
        #expect(try await store.backfillPlan(ocid: "a", from: first, through: last)
            == BackfillPlan(days: [last.adding(days: -1), first], callCount: 5))
    }

    @Test func 요약은_원본에서_다시_만들_수_있다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let server = Server { resource, _ in (200, Self.bodies[resource]!) }
        let plan = try await store().backfillPlan(ocid: "a", from: last, through: last)
        try await loader(server, store()).backfill(plan, ocid: "a") { _ in }
        let old = try SQLiteDatabase(path: directory.appending(path: "s.sqlite").path())
        try old.execute("DROP TABLE daily")
        try old.execute("PRAGMA user_version = 0")
        #expect(try await store().history(ocid: "a", from: last) == [
            DailyRecord(date: last, level: 270, experienceRate: 12.5, combatPower: 1000, preset: 2),
        ])
    }

    @Test func 비어_온_값은_오류가_아니라_nil() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { resource, _ in
            (200, resource == "basic" ? #"{"character_level":null,"character_exp_rate":null}"# : #"{"final_stat":null,"preset_no":null}"#)
        }
        let plan = try await store.backfillPlan(ocid: "a", from: last, through: last)
        try await loader(server, store).backfill(plan, ocid: "a") { _ in }
        #expect(try await store.history(ocid: "a", from: last) == [
            DailyRecord(date: last, level: nil, experienceRate: nil, combatPower: nil, preset: nil),
        ])
    }

    @Test func 시작일이_끝보다_늦으면_채울_것이_없다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        #expect(try await store().backfillPlan(ocid: "a", from: last, through: first).days.isEmpty)
    }

    @Test func 없는_날은_한_달_뒤에_다시_부른다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        try await store.markAbsent(ocid: "a", on: first, checkedOn: last)
        func planned(after days: Int) async throws -> Bool {
            try await store.backfillPlan(ocid: "a", from: first, through: last, today: last.adding(days: days)).days.contains(first)
        }
        #expect(try await !planned(after: 29))
        #expect(try await planned(after: 30))
        try await store.markAbsent(ocid: "a", on: first, checkedOn: last.adding(days: 30))
        #expect(try await !planned(after: 31))
    }

    @Test func 확인한_날이_없던_표를_옮긴다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let old = try SQLiteDatabase(path: directory.appending(path: "s.sqlite").path())
        try old.execute("CREATE TABLE absent (ocid TEXT NOT NULL, date TEXT NOT NULL, PRIMARY KEY (ocid, date))")
        try old.execute("INSERT INTO absent VALUES ('a', '2026-12-19')")
        let store = try store()
        #expect(try await store.backfillPlan(ocid: "a", from: first, through: first).days.isEmpty)
        let later = GameDate(containing: Date()).adding(days: 30)
        #expect(try await store.backfillPlan(ocid: "a", from: first, through: first, today: later).days == [first])
    }
}
