import MapleDockCore
import Observation

/// 한 캐릭터의 최신 값. 저장된 것을 먼저 보여 주고, 없을 때만 저절로 받아 온다.
@Observable
final class CharacterModel {
    private(set) var basic: LatestSnapshot<CharacterBasic>?
    private(set) var stat: LatestSnapshot<CharacterStat>?
    private(set) var equipment: LatestSnapshot<ItemEquipment>?
    private(set) var isRefreshing = false
    private(set) var error: String?
    /// 새로고침했지만 받은 지 얼마 안 돼 다시 부르지 않았다.
    private(set) var isUpToDate = false

    /// 과거 기록을 보는 중이면 그날의 값. nil 이면 최신 값을 본다.
    private(set) var day: DayValues?
    private var recordedDays: [GameDate] = []

    struct DayValues {
        let date: GameDate
        let basic: CharacterBasic?
        let stat: CharacterStat?
        let equipment: ItemEquipment?
    }

    private let ocid: String
    private let access: APIAccess
    private let store: SnapshotStore

    init(ocid: String, access: APIAccess, store: SnapshotStore) {
        self.ocid = ocid
        self.access = access
        self.store = store
    }

    func open() async {
        await capture { try await readSaved() }
        if basic == nil || stat == nil || equipment == nil { await refresh() }
    }

    func refresh() async {
        guard let client = access.client, !isRefreshing else { return }
        isRefreshing = true
        defer { isRefreshing = false }
        let loader = SnapshotLoader(client: client, store: store)
        await capture {
            isUpToDate = try await !loader.refreshStale(ocid: ocid)
            try await readSaved()
        }
    }

    func dismissUpToDate() { isUpToDate = false }

    func show(_ date: GameDate?) async {
        guard let date else { return day = nil }
        await capture {
            recordedDays = try await store.history(ocid: ocid, from: .firstRecorded).map(\.date)
            day = DayValues(
                date: date,
                basic: try await store.recordIfComplete(.basic, ocid: ocid, on: date),
                stat: try await store.recordIfComplete(.stat, ocid: ocid, on: date),
                equipment: try await store.recordIfComplete(.itemEquipment, ocid: ocid, on: date)
            )
        }
    }

    /// 보고 있는 날의 바로 앞뒤 기록.
    var earlierDay: GameDate? { day.flatMap { day in recordedDays.last { $0 < day.date } } }
    var laterDay: GameDate? { day.flatMap { day in recordedDays.first { $0 > day.date } } }

    private func readSaved() async throws {
        basic = try await store.latest(.basic, ocid: ocid)
        stat = try await store.latest(.stat, ocid: ocid)
        equipment = try await store.latest(.itemEquipment, ocid: ocid)
    }

    private func capture(_ action: () async throws -> Void) async {
        do {
            try await action()
            error = nil
        } catch is CancellationError {
            // 다른 캐릭터로 옮겨 가면 취소된다.
        } catch {
            self.error = message(for: error)
        }
    }
}
