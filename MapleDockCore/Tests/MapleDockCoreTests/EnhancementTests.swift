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
            let query = URLComponents(url: url, resolvingAgainstBaseURL: false)!.queryItems!
            let date = query.first { $0.name == "date" }?.value, cursor = query.first { $0.name == "cursor" }?.value
            calls.withLock { $0.append("\(url.lastPathComponent) \(cursor ?? date ?? "")") }
            let body = reply(url.lastPathComponent, date, cursor)
            return (Data(body.utf8), HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!)
        }
    }

    private let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
    private let day = GameDate("2026-12-21")!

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

    private func load(_ server: Server, days: Int = 1, perDay: Int = 100, into store: SnapshotStore) async throws {
        let loader = SnapshotLoader(
            client: OpenAPIClient(
                apiKey: try #require(APIKey("dummy")),
                limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: perDay), usageStore: MemoryUsageStore()),
                transport: server
            ),
            store: store
        )
        try await loader.loadEnhancements(store.enhancementPlan(from: day.adding(days: 1 - days), through: day)) { _ in }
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
        let all = try await store.enhancementStatistics(from: day, through: day)
        #expect(all.starforce == [
            .init(star: 18, tries: 1, successes: 0, destroyed: 1), .init(star: 17, tries: 2, successes: 1, destroyed: 0),
        ])
        #expect(all.scrollTries == 1)
        #expect(all.potential == [.init(source: "블랙 큐브", tries: 2, gradeUps: 1)])
        #expect(try await store.enhancedCharacters() == ["가", "나"])
        #expect(try await store.enhancementStatistics(from: day, through: day, character: "나").starforce.isEmpty)
        #expect(try await store.enhancementPlan(from: day, through: day).callCount == 0)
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
        #expect(try await store.enhancementStatistics(from: day.adding(days: -1), through: day).starforce.map(\.tries) == [2])
    }

    @Test func 큐브와_재설정의_번호가_같아도_따로_센다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let server = Server { kind, _, _ in
            kind == "starforce" ? Self.page(kind, []) : Self.page(kind, [Self.cube("1", kind, "에픽", "에픽")])
        }
        let store = try store()
        try await load(server, into: store)
        #expect(try await store.enhancementStatistics(from: day, through: day).potential.map(\.source) == ["cube", "potential"])
    }

    @Test func 날짜가_맞지_않으면_0건으로_저장하지_않는다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { kind, _, _ in Self.page(kind, kind == "starforce" ? [Self.star("1", 1, 2, date: "2026-12-20")] : []) }
        await #expect(throws: DecodingError.self) { try await load(server, into: store) }
        #expect(try await store.enhancementPlan(from: day, through: day).callCount == 3)
    }

    @Test func 한도에_걸리면_남은_것부터_이어진다() async throws {
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try store()
        let server = Server { kind, _, _ in Self.page(kind, []) }
        await #expect(throws: OpenAPIError.dailyLimitReached) { try await load(server, days: 2, perDay: 4, into: store) }
        #expect(try await store.enhancementPlan(from: day.adding(days: -1), through: day).callCount == 2)
    }
}
