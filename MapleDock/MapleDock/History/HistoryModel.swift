import MapleDockCore
import Observation

/// 한 캐릭터의 날짜별 변화.
@Observable
final class HistoryModel {
    /// 아직 읽지 않았으면 nil.
    private(set) var logs: [DayLog]?
    private(set) var error: String?

    private let ocid: String
    private let store: SnapshotStore

    init(ocid: String, store: SnapshotStore) {
        self.ocid = ocid
        self.store = store
    }

    func load() async {
        do {
            logs = try await store.dayLogs(ocid: ocid)
            error = nil
        } catch {
            self.error = message(for: error)
        }
    }
}
