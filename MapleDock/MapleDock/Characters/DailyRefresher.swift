import MapleStorage
import MapleSync
import Observation

/// 앱을 켤 때 저장된 최신 값을 하루에 한 번 뒤에서 다시 받는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.
@Observable
final class DailyRefresher {
    /// 캐릭터마다 갱신한 횟수. 보고 있는 화면이 다시 읽을 때를 안다.
    private(set) var revisions: [String: Int] = [:]

    private let access: APIAccess
    private let store: SnapshotStore

    init(access: APIAccess, store: SnapshotStore) {
        self.access = access
        self.store = store
    }

    func run() async {
        guard let client = access.client else { return }
        try? await SnapshotLoader(client: client, store: store).refreshOutdated { [weak self] in await self?.markRefreshed($0) }
    }

    private func markRefreshed(_ ocid: String) { revisions[ocid, default: 0] += 1 }
}
