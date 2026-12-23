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
        let transport = StubTransport(200, "{}")
        let loader = try loader(transport, SnapshotStore(fileURL: file))
        #expect(try await loader.refreshStale(ocid: "a"))
        #expect(try await !loader.refreshStale(ocid: "a", now: Date() + 14 * 60))
        #expect(transport.requests.withLock(\.count) == 3)
        #expect(try await loader.refreshStale(ocid: "a", now: Date() + 16 * 60))
        #expect(transport.requests.withLock(\.count) == 6)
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
