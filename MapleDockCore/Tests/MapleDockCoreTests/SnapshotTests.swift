import Foundation
import Synchronization
import Testing
@testable import MapleModels
@testable import MapleOpenAPI
@testable import MapleStorage
@testable import MapleSync

struct SnapshotTests {
    private let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
    private var file: URL { directory.appending(path: "new/snapshots.sqlite") }
    private let date = GameDate("2026-12-21")!

    private func loader(_ transport: StubTransport, _ store: SnapshotStore) throws -> SnapshotLoader {
        SnapshotLoader(
            client: OpenAPIClient(
                apiKey: try #require(APIKey("dummy")),
                limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: 100), usageStore: MemoryUsageStore()),
                transport: transport
            ),
            store: store
        )
    }

    private func text(_ name: String) throws -> String { String(decoding: try fixture(name), as: UTF8.self) }

    @Test func 날짜별_기록은_두_번_받지_않는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let transport = StubTransport(200, try text("stat"))
        try await loader(transport, SnapshotStore(fileURL: file)).loadRecord(.stat, ocid: "a", on: date)

        let reopened = try SnapshotStore(fileURL: file)
        try await loader(transport, reopened).loadRecord(.stat, ocid: "a", on: date)
        #expect(transport.requests.withLock(\.count) == 1)
        #expect(try await reopened.record(.stat, ocid: "a", on: date)?.combatPower == 12_345_678)
    }

    @Test func 동시에_불러도_한_번만_받는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let transport = StubTransport(200, try text("stat"))
        let loader = try loader(transport, SnapshotStore(fileURL: file))
        try await withThrowingTaskGroup(of: Void.self) { group in
            for _ in 0..<5 { group.addTask { try await loader.loadRecord(.stat, ocid: "a", on: date) } }
            try await group.waitForAll()
        }
        #expect(transport.requests.withLock(\.count) == 1)
    }

    @Test func 캐릭터_날짜_종류가_다르면_따로_받는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let transport = StubTransport(200, try text("stat"))
        let loader = try loader(transport, SnapshotStore(fileURL: file))
        try await loader.loadRecord(.stat, ocid: "a", on: date)
        try await loader.loadRecord(.stat, ocid: "b", on: date)
        try await loader.loadRecord(.stat, ocid: "a", on: date.adding(days: -1))
        try await loader.loadRecord(.basic, ocid: "a", on: date)
        #expect(transport.requests.withLock(\.count) == 4)
    }

    @Test func 최신_값은_덮어쓰고_기록을_대신하지_않는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: file)
        try await loader(StubTransport(200, try text("item-equipment")), store).refresh(.itemEquipment, ocid: "a")
        #expect(try await store.latest(.itemEquipment, ocid: "a")?.value.equipped.count == 25)
        #expect(try await store.record(.itemEquipment, ocid: "a", on: date) == nil)

        let empty = #"{"preset_no":2,"item_equipment":[]}"#
        try await loader(StubTransport(200, empty), store).refresh(.itemEquipment, ocid: "a")
        #expect(try await store.latest(.itemEquipment, ocid: "a")?.value.activePreset == 2)
    }

    @Test func 오래된_최신_값만_다시_받는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let transport = StubTransport(200, Self.readable)
        let loader = try loader(transport, SnapshotStore(fileURL: file))
        #expect(try await loader.refreshStale(ocid: "a"))
        #expect(try await !loader.refreshStale(ocid: "a", now: Date() + 14 * 60))
        #expect(transport.requests.withLock(\.count) == 3)
        #expect(try await loader.refreshStale(ocid: "a", now: Date() + 16 * 60))
        #expect(transport.requests.withLock(\.count) == 6)
    }

    /// 개요의 세 종류로 모두 풀리는 응답.
    private static let readable = #"{"character_name":"가","world_name":"나","character_class":"다","character_level":300,"character_exp":1,"character_exp_rate":"1","final_stat":[],"item_equipment":[]}"#

    /// 종류마다 응답을 정하는 가짜 서버.
    private final class Server: HTTPTransport {
        let calls = Mutex<[String]>([])
        private let reply: @Sendable (String) -> (Int, String)
        init(reply: @escaping @Sendable (String) -> (Int, String)) { self.reply = reply }

        func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
            let url = request.url!
            let grade = URLComponents(url: url, resolvingAgainstBaseURL: false)!.queryItems!.first { $0.name == "character_skill_grade" }?.value
            let name = url.lastPathComponent + (grade.map { "-\($0)" } ?? "")
            calls.withLock { $0.append(name) }
            let (status, body) = reply(name)
            return (Data(body.utf8), HTTPURLResponse(url: url, statusCode: status, httpVersion: nil, headerFields: nil)!)
        }
    }

    private func loader(_ server: Server, _ store: SnapshotStore) throws -> SnapshotLoader {
        SnapshotLoader(
            client: OpenAPIClient(
                apiKey: try #require(APIKey("dummy")),
                limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: 100), usageStore: MemoryUsageStore()),
                transport: server
            ),
            store: store
        )
    }

    @Test(arguments: [
        (400, #"{"error":{"name":"OPENAPI00003","message":""}}"#), (400, #"{"error":{"name":"OPENAPI00004","message":""}}"#),
        (400, #"{"error":{"name":"OPENAPI00009","message":""}}"#), (200, "[]"), (200, #"{"character_skill":1,"character_hexa_core_equipment":1,"cash_item_equipment_base":1,"final_stat":1}"#),
    ])
    func 한_종류만의_오류면_나머지를_마저_받고_알린다(reply: (Int, String)) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: file)
        let failing = ["stat", "skill-3", "hexamatrix", "cashitem-equipment"]
        let server = Server { failing.contains($0) ? reply : (200, Self.readable) }
        let loader = try loader(server, store)
        try await store.saveLatest(Data(#"{"final_stat":[{"stat_name":"STR","stat_value":"4"}]}"#.utf8), for: .stat, ocid: "a", fetchedAt: .distantPast)

        await #expect(throws: (any Error).self) { try await loader.refreshStale(ocid: "a") }
        await #expect(throws: (any Error).self) { try await loader.refreshStaleSkills(ocid: "a") }
        await #expect(throws: (any Error).self) { try await loader.refreshStaleHexa(ocid: "a") }
        await #expect(throws: (any Error).self) { try await loader.refreshStaleExpiration(ocid: "a") }
        // 개요 3, 스킬 12, HEXA 2, 만료 2(장비는 방금 받았다).
        #expect(server.calls.withLock(\.count) == 19)
        #expect(try await store.latest(.itemEquipment, ocid: "a") != nil)
        #expect(try await store.latest(.skills(gradeKey: "0"), ocid: "a") != nil)
        #expect(try await store.latest(.linkSkills, ocid: "a") != nil)
        #expect(try await store.latest(.hexaMatrixStat, ocid: "a") != nil)
        #expect(try await store.latest(.petEquipment, ocid: "a") != nil)
        #expect(try await store.latest(.hexaMatrix, ocid: "a") == nil)
        #expect(try await store.latest(.stat, ocid: "a")?.value["STR"] == "4")

        // 다시 열면 실패한 것만 부른다.
        server.calls.withLock { $0 = [] }
        await #expect(throws: (any Error).self) { try await loader.refreshStaleSkills(ocid: "a") }
        #expect(server.calls.withLock { $0 } == ["skill-3"])
    }

    @Test(arguments: [(400, "OPENAPI00005"), (400, "OPENAPI00010"), (429, "OPENAPI00007"), (503, "OPENAPI00011"), (500, "OPENAPI00001")])
    func 계속해도_소용없는_오류면_거기서_멈춘다(status: Int, code: String) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: file)
        let server = Server { $0 == "skill-5" ? (status, "{\"error\":{\"name\":\"\(code)\",\"message\":\"\"}}") : (200, "{}") }
        await #expect(throws: (any Error).self) { try await loader(server, store).refreshStaleSkills(ocid: "a") }
        #expect(server.calls.withLock { $0 } == ["skill-6", "skill-5"])
        #expect(try await store.latest(.skills(gradeKey: "6"), ocid: "a") != nil)
    }

    @Test func 일정은_어제_받은_것이면_15분이_안_돼도_다시_받는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let transport = StubTransport(200, "{}"), store = try SnapshotStore(fileURL: file)
        let loader = try loader(transport, store), midnight = date.start
        try await store.saveLatest(Data("{}".utf8), for: .scheduler, ocid: "a", fetchedAt: midnight - 60)
        let saved = try #require(try await store.latest(.scheduler, ocid: "a"))
        #expect(saved.isFetched(on: date.adding(days: -1)))
        #expect(!saved.isFetched(on: date))
        #expect(try await !loader.refreshStaleScheduler(ocid: "a", now: midnight - 1))
        #expect(try await loader.refreshStaleScheduler(ocid: "a", now: midnight + 60))

        try await store.saveLatest(Data("{}".utf8), for: .scheduler, ocid: "a", fetchedAt: midnight)
        #expect(try await !loader.refreshStaleScheduler(ocid: "a", now: midnight + 14 * 60))
        #expect(try await loader.refreshStaleScheduler(ocid: "a", now: midnight + 15 * 60))
        #expect(transport.requests.withLock(\.count) == 2)
    }

    @Test func 스킬은_차수를_나눠_받고_따로_저장한다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let transport = StubTransport(200, #"{"character_skill":[{"skill_name":"불","skill_level":30,"skill_icon":"https://a/b"}],"character_link_skill":null,"character_owned_link_skill":{"skill_name":null,"skill_level":0,"skill_icon":""}}"#)
        let store = try SnapshotStore(fileURL: file)
        #expect(try await loader(transport, store).refreshStaleSkills(ocid: "a"))
        let paths = transport.requests.withLock { $0 }.map { $0.url!.absoluteString.components(separatedBy: "character/")[1] }
        #expect(paths == [
            "skill?ocid=a&character_skill_grade=6",
            "skill?ocid=a&character_skill_grade=5",
            "skill?ocid=a&character_skill_grade=hyperactive",
            "skill?ocid=a&character_skill_grade=hyperpassive",
            "skill?ocid=a&character_skill_grade=4",
            "skill?ocid=a&character_skill_grade=3",
            "skill?ocid=a&character_skill_grade=2.5",
            "skill?ocid=a&character_skill_grade=2",
            "skill?ocid=a&character_skill_grade=1.5",
            "skill?ocid=a&character_skill_grade=1",
            "skill?ocid=a&character_skill_grade=0",
            "link-skill?ocid=a",
        ])
        #expect(try await store.latest(.skills(grade: 5), ocid: "a")?.value.skills.map(\.level) == [30])
        #expect(try await store.latest(.skills(gradeKey: "1.5"), ocid: "a")?.value.skills.map(\.name) == ["불"])
        #expect(try await store.latest(.linkSkills, ocid: "a")?.value.received.isEmpty == true)
        #expect(try await store.latest(.linkSkills, ocid: "a")?.value.own == nil)
    }

    @Test func 실패한_응답은_남기지_않고_다시_받을_수_있다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: file)
        let failing = try loader(StubTransport(429, ""), store)
        await #expect(throws: OpenAPIError.callLimitExceeded) {
            try await failing.loadRecord(.stat, ocid: "a", on: date)
        }
        let transport = StubTransport(200, try text("stat"))
        try await loader(transport, store).loadRecord(.stat, ocid: "a", on: date)
        #expect(transport.requests.withLock(\.count) == 1)
    }

    @Test func 열_수_없는_파일은_오류() throws {
        #expect(throws: SQLiteDatabase.Failure.self) { try SQLiteDatabase(path: "/dev/null/none.sqlite") }
    }
}
