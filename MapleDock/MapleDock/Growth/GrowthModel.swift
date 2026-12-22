import Foundation
import MapleModels
import MapleStorage
import Observation

/// 한 캐릭터의 저장된 기록과 비어 있는 날.
@Observable
final class GrowthModel {
    var range = HistoryRange.quarter { didSet { Task { await updatePlan() } } }
    private(set) var plan: BackfillPlan?
    private(set) var isLoading = true
    private(set) var error: String?
    /// 기간을 바꿀 때마다 다시 풀지 않도록 전체를 들고 있는다.
    private var history: [DailyRecord] = []

    let ocid: String
    private let earliest: GameDate
    private let store: SnapshotStore

    init(ocid: String, createdOn: GameDate?, store: SnapshotStore) {
        self.ocid = ocid
        self.store = store
        earliest = max(createdOn ?? .firstRecorded, .firstRecorded)
    }

    var records: [DailyRecord] { history.filter { $0.date >= firstDay } }
    /// 기간의 첫날도 그 전날과 견주도록 전체에서 구한 뒤 자른다.
    var growth: [DailyGrowth] { history.dailyGrowth.filter { $0.date >= firstDay } }

    func load() async {
        do {
            history = try await store.history(ocid: ocid, from: earliest)
            error = nil
        } catch {
            self.error = message(for: error)
        }
        await updatePlan()
        isLoading = false
    }

    private var lastDay: GameDate { .latestRecorded(at: .now) }
    private var firstDay: GameDate { range.firstDay(through: lastDay, earliest: earliest) }

    private func updatePlan() async {
        plan = try? await store.backfillPlan(ocid: ocid, from: firstDay, through: lastDay)
    }
}
