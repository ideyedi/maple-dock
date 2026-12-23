import Foundation
import Synchronization
import Testing
@testable import MapleModels
@testable import MapleOpenAPI
@testable import MapleStorage
@testable import MapleSync

struct DailyRefreshTests {
    /// 캐릭터와 종류를 보고 응답을 정하는 가짜 서버. 주소를 `ocid 종류` 로 적어 둔다.
    private final class Server: HTTPTransport {
        let calls = Mutex<[String]>([])
        private let reply: @Sendable (_ ocid: String, _ resource: String) -> (Int, String)

        init(reply: @escaping @Sendable (String, String) -> (Int, String) = { _, _ in (200, DailyRefreshTests.body(300)) }) { self.reply = reply }

        func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
            let url = request.url!
            let query = URLComponents(url: url, resolvingAgainstBaseURL: false)!.queryItems!
            let ocid = query.first { $0.name == "ocid" }!.value!
            let rest = query.filter { $0.name != "ocid" }.map { " \($0.name)=\($0.value!)" }.joined()
            calls.withLock { $0.append("\(ocid) \(url.lastPathComponent)\(rest)") }
            let (status, body) = reply(ocid, url.lastPathComponent)
            if status == 0 { throw URLError(.notConnectedToInternet) }
            return (Data(body.utf8), HTTPURLResponse(url: url, statusCode: status, httpVersion: nil, headerFields: nil)!)
        }
    }

    private let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
    private let today = GameDate(containing: Date())

    /// 어느 종류로 풀어도 되는 응답.
    private static func body(_ level: Int) -> String {
        #"{"character_name":"가","world_name":"나","character_class":"다","character_level":\#(level),"character_exp":1,"character_exp_rate":"1.0","final_stat":[],"item_equipment":[],"character_skill":[]}"#
    }

    private static func error(_ code: String) -> (Int, String) { (400, #"{"error":{"name":"\#(code)","message":""}}"#) }

    private func store() throws -> SnapshotStore { try SnapshotStore(fileURL: directory.appending(path: "s.sqlite")) }

    private func save<R>(_ resource: CharacterResource<R>, _ ocid: String, daysAgo: Int, in store: SnapshotStore) async throws {
        // 자정 바로 앞뒤에서도 날짜만으로 갈리는지 보도록 그날의 끝에 가까운 시각을 쓴다.
        let time = daysAgo == 0 ? today.start : today.adding(days: 1 - daysAgo).start - 1
        try await store.saveLatest(Data(Self.body(200).utf8), for: resource, ocid: ocid, fetchedAt: time)
    }

    private func run(_ server: Server, _ store: SnapshotStore, perDay: Int = 1000, on day: GameDate? = nil) async throws -> [String] {
        let loader = SnapshotLoader(
            client: OpenAPIClient(
                apiKey: try #require(APIKey("dummy")),
                limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: perDay), usageStore: MemoryUsageStore()),
                transport: server
            ),
            store: store
        )
        let refreshed = Mutex<[String]>([])
        try await loader.refreshOutdated(today: day ?? today) { ocid in refreshed.withLock { $0.append(ocid) } }
        return refreshed.withLock { $0 }
    }

    @Test func 저장된_종류만_오래된_것부터_하루_한_번_받는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        try await save(.basic, "a", daysAgo: 1, in: store)
        try await save(.stat, "a", daysAgo: 3, in: store)
        try await save(.itemEquipment, "a", daysAgo: 0, in: store)
        try await save(.skills(grade: 6), "b", daysAgo: 2, in: store)
        try await save(.linkSkills, "b", daysAgo: 40, in: store)
        try await store.setHidden(true, ocid: "b")
        try await store.save(SavedCharacter(ocid: "조회 안 함", name: "", world: "", job: "", level: 1, origin: .account))

        let server = Server()
        #expect(try await run(server, store) == ["b", "a", "b", "a"])
        #expect(server.calls.withLock { $0 } == ["b link-skill", "a stat", "b skill character_skill_grade=6", "a basic"])
        #expect(try await store.latest(.basic, ocid: "a")?.value.level == 300)
        #expect(try await run(server, store).isEmpty)
        #expect(server.calls.withLock(\.count) == 4)
    }

    @Test(arguments: [error("OPENAPI00003"), error("OPENAPI00004"), error("OPENAPI00009"), (200, "[]"), (200, #"{"character_name":null}"#)])
    func 한_캐릭터의_오류는_다른_캐릭터를_막지_않는다(reply: (Int, String)) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        try await save(.basic, "없음", daysAgo: 3, in: store)
        try await save(.basic, "a", daysAgo: 2, in: store)
        let server = Server { ocid, _ in ocid == "없음" ? reply : (200, Self.body(300)) }
        #expect(try await run(server, store) == ["a"])
        #expect(server.calls.withLock(\.count) == 2)
        // 보이던 값은 그대로 두고, 같은 날에는 다시 부르지 않다가 다음 날 다시 부른다.
        #expect(try await store.latest(.basic, ocid: "없음")?.value.level == 200)
        #expect(try await run(server, store).isEmpty)
        #expect(server.calls.withLock(\.count) == 2)
        #expect(try await store.outdatedLatest(today: today.adding(days: 1)).map(\.ocid) == ["없음", "a"])
    }

    @Test func 식별자가_틀린_캐릭터는_날마다_한_번만_부른다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        try await save(.basic, "없음", daysAgo: 5, in: store)
        try await save(.basic, "a", daysAgo: 4, in: store)
        try await save(.stat, "없음", daysAgo: 3, in: store)
        try await save(.stat, "a", daysAgo: 2, in: store)
        try await save(.itemEquipment, "없음", daysAgo: 1, in: store)
        let server = Server { ocid, _ in ocid == "없음" ? Self.error("OPENAPI00003") : (200, Self.body(300)) }
        #expect(try await run(server, store) == ["a", "a"])
        #expect(server.calls.withLock { $0 } == ["없음 basic", "a basic", "a stat"])
        // 같은 날 다시 켜면 부르지 않고, 다음 날에도 한 번만 부른다. 보이던 값은 남는다.
        #expect(try await run(server, store).isEmpty)
        #expect(server.calls.withLock(\.count) == 3)
        #expect(try await run(server, store, on: today.adding(days: 1)) == ["a", "a"])
        #expect(server.calls.withLock { $0 }.dropFirst(3) == ["없음 basic", "a basic", "a stat"])
        #expect(try await store.latest(.stat, ocid: "없음") != nil)
    }

    @Test func 한_종류가_계속_실패해도_나머지는_날마다_받는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        try await save(.hexaMatrix, "a", daysAgo: 3, in: store)
        try await save(.basic, "a", daysAgo: 2, in: store)
        try await save(.stat, "a", daysAgo: 1, in: store)
        let server = Server { _, resource in resource == "hexamatrix" ? Self.error("OPENAPI00009") : (200, Self.body(300)) }
        #expect(try await run(server, store) == ["a", "a"])
        #expect(server.calls.withLock { $0 } == ["a hexamatrix", "a basic", "a stat"])
        // 같은 날에는 실패한 것도 다시 부르지 않고, 다음 날에는 세 종류를 모두 다시 부른다.
        #expect(try await run(server, store).isEmpty)
        #expect(server.calls.withLock(\.count) == 3)
        #expect(try await store.outdatedLatest(today: today.adding(days: 1)).map(\.kind) == [.hexaMatrix, .basic, .stat])
    }

    @Test func 실패_뒤에_멈췄어도_다시_켜면_나머지_종류를_받는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        try await save(.hexaMatrix, "a", daysAgo: 3, in: store)
        try await save(.basic, "a", daysAgo: 2, in: store)
        try await save(.stat, "a", daysAgo: 1, in: store)
        let stopping = Server { _, resource in resource == "hexamatrix" ? Self.error("OPENAPI00009") : Self.error("OPENAPI00011") }
        await #expect(throws: (any Error).self) { try await run(stopping, store) }
        #expect(stopping.calls.withLock { $0 } == ["a hexamatrix", "a basic"])
        let server = Server()
        #expect(try await run(server, store) == ["a", "a"])
        #expect(server.calls.withLock { $0 } == ["a basic", "a stat"])
    }

    @Test(arguments: ["{}", #"{"symbol":null,"character_hexa_core_equipment":null,"daily_contents":null,"character_skill":null}"#, #"{"final_stat":[],"item_equipment":[]}"#])
    func 빈_응답으로_저장된_값을_덮지_않는다(blank: String) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store(), yesterday = today.start - 1
        func saveFilled<R>(_ resource: CharacterResource<R>, _ body: String) async throws {
            try await store.saveLatest(Data(body.utf8), for: resource, ocid: "a", fetchedAt: yesterday)
            #expect(try await store.latest(resource, ocid: "a").map { !resource.isEmpty($0.value) } == true)
        }
        try await saveFilled(.symbolEquipment, #"{"symbol":[{"symbol_name":"가"}]}"#)
        try await saveFilled(.hexaMatrix, #"{"character_hexa_core_equipment":[{"hexa_core_name":"가"}]}"#)
        try await saveFilled(.hexaMatrixStat, #"{"preset_hexa_stat_core":[{"slot_id":"0"}]}"#)
        try await saveFilled(.petEquipment, #"{"pet_1_name":"가"}"#)
        try await saveFilled(.cashItemEquipment, #"{"cash_item_equipment_preset_1":[{"cash_item_name":"가"}]}"#)
        try await saveFilled(.scheduler, #"{"boss_contents":[{"content_name":"가"}]}"#)
        try await saveFilled(.skills(grade: 6), #"{"character_skill":[{"skill_name":"가"}]}"#)
        try await saveFilled(.linkSkills, #"{"character_owned_link_skill":{"skill_name":"가"}}"#)
        let readsStat = blank.contains("final_stat")
        if readsStat {
            try await saveFilled(.stat, #"{"final_stat":[{"stat_name":"STR","stat_value":"4"}]}"#)
            try await saveFilled(.itemEquipment, #"{"item_equipment":[],"item_equipment_preset_1":[{"item_equipment_slot":"모자","item_equipment_part":"모자","item_name":"가"}]}"#)
        }
        let count = readsStat ? 12 : 10
        // 저장된 것이 풀리지 않거나 비어 있으면 받은 시각을 새로 적는다.
        try await store.saveLatest(Data(blank.utf8), for: .symbolEquipment, ocid: "b", fetchedAt: yesterday)

        try await store.saveLatest(Data(#"{"symbol":1}"#.utf8), for: .symbolEquipment, ocid: "c", fetchedAt: yesterday)

        let server = Server { _, _ in (200, blank) }
        #expect(try await run(server, store).sorted() == ["b", "c"])
        #expect(server.calls.withLock(\.count) == count)
        #expect(try await store.latest(.symbolEquipment, ocid: "c")?.value.symbols.isEmpty == true)
        #expect(try await store.latest(.symbolEquipment, ocid: "a")?.value.symbols.count == 1)
        #expect(try await store.latest(.scheduler, ocid: "a")?.fetchedAt == yesterday)
        #expect(try await run(server, store).isEmpty)
        #expect(server.calls.withLock(\.count) == count)
        #expect(try await store.outdatedLatest(today: today.adding(days: 1)).count == count)
    }

    @Test(arguments: [
        (error("OPENAPI00005"), OpenAPIError.invalidKey), (error("OPENAPI00010"), .underMaintenance),
        ((429, ""), .callLimitExceeded), ((500, ""), .unexpected(status: 500, code: nil)), ((403, ""), .unexpected(status: 403, code: nil)),
        ((0, ""), .network(.notConnectedToInternet)),
    ])
    func 계속해도_소용없는_오류면_멈춘다(reply: (Int, String), expected: OpenAPIError) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        for ocid in ["a", "b", "c"] { try await save(.basic, ocid, daysAgo: 1, in: store) }
        let server = Server { _, _ in reply }
        await #expect(throws: expected) { _ = try await run(server, store) }
        #expect(server.calls.withLock(\.count) == 1)
        // 시도한 것으로 치지 않아 다음에 켜면 처음부터 이어진다.
        #expect(try await store.outdatedLatest(today: today).count == 3)
    }

    @Test func 새로고침_몫을_남기고_멈췄다가_이어진다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        for index in 0..<12 { try await save(.basic, "\(index)", daysAgo: 20 - index, in: store) }
        let first = Server(), second = Server()
        await #expect(throws: OpenAPIError.dailyLimitReached) { _ = try await run(first, store, perDay: 10) }
        #expect(first.calls.withLock { $0 } == (0..<9).map { "\($0) basic" })
        #expect(try await run(second, store) == ["9", "10", "11"])
    }

    @Test func 지난_날짜의_기록은_건드리지_않는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store(), day = GameDate("2026-12-01")!
        try await store.saveRecord(Data(Self.body(100).utf8), for: .basic, ocid: "a", on: day)
        let server = Server()
        #expect(try await run(server, store).isEmpty)
        #expect(server.calls.withLock { $0.isEmpty })
        #expect(try await store.record(.basic, ocid: "a", on: day)?.level == 100)
    }

    @Test func 실패한_날을_적지_않던_저장소를_옮긴다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let old = try SQLiteDatabase(path: directory.appending(path: "s.sqlite").path())
        try old.execute("CREATE TABLE latest (ocid TEXT NOT NULL, resource TEXT NOT NULL, body BLOB NOT NULL, fetched_at REAL NOT NULL, PRIMARY KEY (ocid, resource))")
        try old.execute("INSERT INTO latest VALUES ('a', 'basic', x'00', 0)")
        let store = try store()
        #expect(try await store.outdatedLatest(today: today) == [OutdatedLatest(ocid: "a", kind: .basic)])
        try await store.markRefreshFailed(OutdatedLatest(ocid: "a", kind: .basic), on: today)
        #expect(try await store.outdatedLatest(today: today).isEmpty)
        // 다시 받으면 적어 둔 날이 지워진다.
        try await save(.basic, "a", daysAgo: 1, in: store)
        #expect(try await store.outdatedLatest(today: today).count == 1)
    }
}
