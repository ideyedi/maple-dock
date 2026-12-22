import Foundation
import Synchronization
import Testing
@testable import MapleModels
@testable import MapleOpenAPI
@testable import MapleStorage
@testable import MapleSync

struct EnhancementTests {
    /// 종류, 날짜, cursor 를 보고 응답을 정하는 가짜 서버.
    private final class Server: HTTPTransport {
        let calls = Mutex<[String]>([])
        private let reply: @Sendable (_ kind: String, _ date: String?, _ cursor: String?) -> String

        init(reply: @escaping @Sendable (String, String?, String?) -> String) { self.reply = reply }

        func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
            let url = request.url!
            let query = URLComponents(url: url, resolvingAgainstBaseURL: false)!.queryItems ?? []
            let date = query.first { $0.name == "date" }?.value, cursor = query.first { $0.name == "cursor" }?.value
            calls.withLock { $0.append("\(url.lastPathComponent) \(cursor ?? date ?? "")") }
            let body = reply(url.lastPathComponent, date, cursor)
            return (Data(body.utf8), HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!)
        }
    }

    private let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
    private let day = GameDate("2026-12-21")!
    private let mine = AccountID(ouid: "mine")!, other = AccountID(ouid: "other")!

    private static func star(
        _ id: String, _ before: Int, _ after: Int, _ result: String = "성공",
        date: String = "2026-12-21", character: String = "가", scroll: String = ""
    ) -> String {
        #"{"id":"\#(id)","item_upgrade_result":"\#(result)","before_starforce_count":\#(before),"after_starforce_count":\#(after),"upgrade_item":"\#(scroll)","character_name":"\#(character)","date_create":"\#(date)T17:28:31.000+09:00"}"#
    }

    private static func cube(_ id: String, _ name: String, _ old: String, _ new: String) -> String {
        #"{"id":"\#(id)","cube_type":"\#(name)","character_name":"나","date_create":"2026-12-21T01:00:00.000+09:00","before_potential_option":[{"value":"a","grade":"\#(old)"}],"after_potential_option":[{"value":"b","grade":"\#(new)"}]}"#
    }

    private static func page(_ kind: String, _ items: [String], next: String? = nil) -> String {
        #"{"count":\#(items.count),"next_cursor":\#(next.map { "\"\($0)\"" } ?? "null"),"\#(kind)_history":[\#(items.joined(separator: ","))]}"#
    }

    private func load(_ server: Server, days: Int = 1, perDay: Int = 100, account: AccountID? = nil, into store: SnapshotStore) async throws {
        let loader = try loader(server, perDay: perDay, store)
        try await loader.loadEnhancements(store.enhancementPlan(for: account ?? mine, from: day.adding(days: 1 - days), through: day)) { _ in }
    }

    private func loader(_ server: Server, perDay: Int, _ store: SnapshotStore) throws -> SnapshotLoader {
        SnapshotLoader(
            client: OpenAPIClient(
                apiKey: try #require(APIKey("dummy")),
                limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: perDay), usageStore: MemoryUsageStore()),
                transport: server
            ),
            store: store
        )
    }

    private func store() throws -> SnapshotStore { try SnapshotStore(fileURL: directory.appending(path: "s.sqlite")) }

    @Test func 단계와_종류별로_세고_다시_부르지_않는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let server = Server { kind, _, _ in
            switch kind {
            case "starforce": Self.page(kind, [
                Self.star("1", 17, 18), Self.star("2", 17, 17, "실패"), Self.star("3", 18, 12, "파괴"), Self.star("4", 0, 17, scroll: "17성 강화권"),
            ])
            case "cube": Self.page(kind, [Self.cube("5", "블랙 큐브", "유니크", "레전드리"), Self.cube("6", "블랙 큐브", "유니크", "유니크")])
            default: Self.page(kind, [])
            }
        }
        let store = try store()
        try await load(server, into: store)
        let all = try await store.enhancementStatistics(for: mine, from: day, through: day)
        #expect(all.starforce == [
            .init(star: 18, tries: 1, successes: 0, destroyed: 1), .init(star: 17, tries: 2, successes: 1, destroyed: 0),
        ])
        #expect(all.scrollTries == 1)
        #expect(all.potential == [.init(source: "블랙 큐브", tries: 2, gradeUps: 1)])
        #expect(try await store.enhancedCharacters(of: mine) == ["가", "나"])
        #expect(try await store.enhancementStatistics(for: mine, from: day, through: day, character: "나").starforce.isEmpty)
        #expect(try await store.enhancementPlan(for: mine, from: day, through: day).callCount == 0)
        #expect(server.calls.withLock(\.count) == 3)
    }

    /// 다음 장이 같은 날에서 끝나는 경우와 앞의 날로 이어지는 경우 모두 그날의 것만 센다.
    @Test(arguments: [false, true]) func 다음_장까지_받고_다른_날은_세지_않는다(crossesDays: Bool) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let server = Server { kind, _, cursor in
            guard kind == "starforce" else { return Self.page(kind, []) }
            if cursor == nil { return Self.page(kind, [Self.star("1", 10, 11)], next: "c1") }
            return crossesDays
                ? Self.page(kind, [Self.star("2", 10, 11), Self.star("3", 10, 11, date: "2026-12-20")], next: "c2")
                : Self.page(kind, [Self.star("2", 10, 11)])
        }
        let store = try store()
        try await load(server, into: store)
        #expect(server.calls.withLock { $0 }.filter { $0.hasPrefix("starforce") } == ["starforce 2026-12-21", "starforce c1"])
        #expect(try await store.enhancementStatistics(for: mine, from: day.adding(days: -1), through: day).starforce.map(\.tries) == [2])
    }

    @Test func 큐브와_재설정의_번호가_같아도_따로_센다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let server = Server { kind, _, _ in
            kind == "starforce" ? Self.page(kind, []) : Self.page(kind, [Self.cube("1", kind, "에픽", "에픽")])
        }
        let store = try store()
        try await load(server, into: store)
        #expect(try await store.enhancementStatistics(for: mine, from: day, through: day).potential.map(\.source) == ["cube", "potential"])
    }

    @Test func 날짜가_맞지_않으면_0건으로_저장하지_않는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { kind, _, _ in Self.page(kind, kind == "starforce" ? [Self.star("1", 1, 2, date: "2026-12-20")] : []) }
        await #expect(throws: DecodingError.self) { try await load(server, into: store) }
        #expect(try await store.enhancementPlan(for: mine, from: day, through: day).callCount == 3)
    }

    @Test func 한도에_걸리면_남은_것부터_이어진다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { kind, _, _ in Self.page(kind, []) }
        await #expect(throws: OpenAPIError.dailyLimitReached) { try await load(server, days: 2, perDay: 4, into: store) }
        #expect(try await store.enhancementPlan(for: mine, from: day.adding(days: -1), through: day).callCount == 2)
    }

    @Test func 계정마다_따로_받고_따로_센다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        // 이력 번호가 계정끼리 겹쳐도 덮어쓰지 않아야 한다.
        try await load(Server { kind, _, _ in Self.page(kind, kind == "starforce" ? [Self.star("1", 10, 11)] : []) }, into: store)
        #expect(try await store.enhancementPlan(for: other, from: day, through: day).callCount == 3)
        #expect(try await store.enhancedCharacters(of: other).isEmpty)

        let second = Server { kind, _, _ in Self.page(kind, kind == "starforce" ? [Self.star("1", 20, 21, character: "나")] : []) }
        try await load(second, account: other, into: store)
        #expect(try await store.enhancementStatistics(for: mine, from: day, through: day).starforce.map(\.star) == [10])
        #expect(try await store.enhancementStatistics(for: other, from: day, through: day).starforce.map(\.star) == [20])
        #expect(try await store.enhancedCharacters(of: other) == ["나"])
    }

    /// 계정 구분이 없던 때 만든 파일을 열어, 주인을 알 수 있는 날만 옮기고 나머지는 남긴다.
    @Test func 예전_기록은_캐릭터로_주인을_찾는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let file = directory.appending(path: "s.sqlite").path(percentEncoded: false)
        do {
            let old = try SQLiteDatabase(path: file)
            for sql in [
                "CREATE TABLE enhancement_page (kind TEXT NOT NULL, date TEXT NOT NULL, page INTEGER NOT NULL, body BLOB NOT NULL, PRIMARY KEY (kind, date, page))",
                "CREATE TABLE starforce_try (id TEXT NOT NULL PRIMARY KEY, date TEXT NOT NULL, character TEXT NOT NULL, before INTEGER NOT NULL, after INTEGER NOT NULL, destroyed INTEGER NOT NULL, scroll TEXT NOT NULL)",
                "CREATE TABLE potential_try (kind TEXT NOT NULL, id TEXT NOT NULL, date TEXT NOT NULL, character TEXT NOT NULL, source TEXT NOT NULL, grade_up INTEGER NOT NULL, PRIMARY KEY (kind, id))",
                "CREATE INDEX starforce_by_date ON starforce_try (date, character, scroll, before, after, destroyed)",
                "INSERT INTO enhancement_page VALUES ('starforce', '2026-12-21', 0, x'00'), ('cube', '2026-12-21', 0, x'00'), ('potential', '2026-12-21', 0, x'00'), ('starforce', '2026-12-20', 0, x'00')",
                // 21일에는 이름이 바뀌거나 지워진 캐릭터도 있다.
                "INSERT INTO starforce_try VALUES ('1', '2026-12-21', '가', 10, 11, 0, ''), ('2', '2026-12-21', '옛이름', 10, 11, 0, ''), ('3', '2026-12-20', '다', 10, 11, 0, '')",
                "INSERT INTO potential_try VALUES ('cube', '1', '2026-12-21', '다', '큐브', 0)",
            ] { try old.execute(sql) }
        }
        let store = try store()
        #expect(try await store.enhancedCharacters(of: mine).isEmpty)

        let server = Server { kind, _, _ in
            kind == "ouid" ? #"{"ouid":"mine"}"#
                : #"{"account_list":[{"account_id":"a","character_list":[]},{"account_id":"b","character_list":[{"ocid":"o","character_name":"가","world_name":"-","character_class":"-","character_level":1}]}]}"#
        }
        #expect(try await loader(server, perDay: 100, store).loadAccount() == mine)
        let first = day.adding(days: -1)
        #expect(try await store.enhancementStatistics(for: mine, from: first, through: day).starforce.map(\.tries) == [2])
        #expect(try await store.enhancementStatistics(for: mine, from: first, through: day).potential.isEmpty)
        #expect(try await store.enhancementPlan(for: mine, from: first, through: day).callCount == 5)
        #expect(try await store.hasUnownedEnhancements())

        // 다른 계정의 키를 넣으면 남은 기록이 제 주인에게 간다.
        try await store.claimEnhancements(for: other, characters: ["다"])
        #expect(try await store.enhancementStatistics(for: other, from: first, through: day).starforce.map(\.tries) == [1])
        #expect(try await store.enhancementStatistics(for: other, from: first, through: day).potential.map(\.tries) == [1])
        #expect(try await store.enhancementStatistics(for: mine, from: first, through: day).starforce.map(\.tries) == [2])
    }

    @Test func 예전_기록이_없으면_계정만_묻는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let server = Server { _, _, _ in #"{"ouid":"mine"}"# }
        #expect(try await loader(server, perDay: 100, store()).loadAccount() == mine)
        #expect(server.calls.withLock { $0 } == ["ouid "])
        let empty = Server { _, _, _ in #"{"ouid":""}"# }
        await #expect(throws: DecodingError.self) { try await loader(empty, perDay: 100, store()).loadAccount() }
    }

    @Test(arguments: ["{}", #"{"count":null}"#, #"{"message":"점검"}"#]) func 건수가_없는_응답은_0건으로_저장하지_않는다(body: String) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        await #expect(throws: DecodingError.self) { try await load(Server { _, _, _ in body }, into: store) }
        #expect(try await store.enhancementPlan(for: mine, from: day, through: day).callCount == 3)
    }

    /// 앞에서 본 cursor 로 돌아가거나 끝없이 이어지면 그날은 저장하지 않고 멈춘다.
    @Test(arguments: [(1, 2), (3, 4), (1000, 50)]) func cursor_가_끝나지_않으면_멈춘다(period: Int, calls: Int) async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let server = Server { kind, _, cursor in
            let step = Int(cursor?.dropFirst() ?? "0")!
            return Self.page(kind, [Self.star("\(step)", 10, 11)], next: "c\(step % period + 1)")
        }
        let store = try store()
        await #expect(throws: OpenAPIError.malformedResponse) { try await load(server, perDay: 500, into: store) }
        #expect(server.calls.withLock(\.count) == calls)
        #expect(try await store.enhancementPlan(for: mine, from: day, through: day).callCount == 3)
    }
}
