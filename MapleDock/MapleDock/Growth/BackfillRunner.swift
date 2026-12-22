import MapleOpenAPI
import MapleStorage
import MapleSync
import Observation

/// 과거 기록 채우기. 다른 화면으로 옮겨 가도 이어지도록 앱에서 하나만 두고, 한 번에 한 캐릭터만 채운다.
@Observable
final class BackfillRunner {
    struct Run {
        let ocid: String
        let plan: BackfillPlan
        var progress = BackfillProgress()
    }

    private(set) var run: Run?
    /// 마지막으로 끝난 채우기의 결과. 다 채웠으면 nil.
    private(set) var notice: (ocid: String, text: String)?

    private let access: APIAccess
    private let store: SnapshotStore
    private var task: Task<Void, Never>?

    init(access: APIAccess, store: SnapshotStore) {
        self.access = access
        self.store = store
    }

    func start(_ plan: BackfillPlan, ocid: String) {
        guard run == nil, let client = access.client else { return }
        run = Run(ocid: ocid, plan: plan)
        notice = nil
        let loader = SnapshotLoader(client: client, store: store)
        task = Task {
            var text: String?
            do {
                try await loader.backfill(plan, ocid: ocid) { [weak self] in await self?.update($0) }
                if let skipped = run?.progress.skipped, skipped > 0 { text = "\(skipped)일은 서버에 기록이 없어 건너뛰었습니다." }
            } catch is CancellationError {
                text = "멈췄습니다. 다시 누르면 남은 날부터 이어집니다."
            } catch OpenAPIError.dailyLimitReached {
                text = "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 채울 수 있습니다."
            } catch {
                text = message(for: error) + " 받은 기록은 저장했고, 남은 날부터 이어서 채울 수 있습니다."
            }
            notice = text.map { (ocid, $0) }
            run = nil
        }
    }

    func stop() { task?.cancel() }

    private func update(_ progress: BackfillProgress) { run?.progress = progress }
}
