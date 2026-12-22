import Foundation
import MapleModels
import MapleOpenAPI
import MapleStorage
import MapleSync
import Observation

/// 계정의 강화 통계. 다른 화면으로 옮겨 가도 받기가 이어지도록 앱에서 하나만 둔다.
@Observable
final class EnhancementModel {
    enum Period: Int, CaseIterable, Identifiable {
        case week = 7
        case month = 30
        case quarter = 90

        var id: Self { self }
        var title: String { "\(rawValue)일" }
    }

    var period = Period.week { didSet { Task { await load() } } }
    /// nil 이면 계정 전체.
    var character: String? { didSet { Task { await load() } } }
    private(set) var characters: [String] = []
    private(set) var statistics: EnhancementStatistics?
    private(set) var plan: EnhancementPlan?
    private(set) var progress: (finished: Int, total: Int)?
    private(set) var notice: String?

    /// 키가 바뀌면 그 계정의 것으로 다시 읽는다.
    var keyRevision: Int { access.keyRevision }

    private let access: APIAccess
    private let store: SnapshotStore
    private var task: Task<Void, Never>?

    init(access: APIAccess, store: SnapshotStore) {
        self.access = access
        self.store = store
    }

    func load() async {
        let last = GameDate.latestRecorded(at: .now)
        let first = last.adding(days: 1 - period.rawValue)
        do {
            guard let account = try await account() else { return clear() }
            let characters = try await store.enhancedCharacters(of: account)
            if let character, !characters.contains(character) { return self.character = nil }
            let plan = try await store.enhancementPlan(for: account, from: first, through: last)
            let statistics = try await store.enhancementStatistics(for: account, from: first, through: last, character: character)
            guard account == access.account else { return }
            (self.characters, self.plan, self.statistics) = (characters, plan, statistics)
        } catch {
            clear()
            notice = message(for: error)
        }
    }

    /// 처음 한 번만 서버에 묻는다.
    private func account() async throws -> AccountID? {
        if let account = access.account { return account }
        guard let client = access.client else { return nil }
        let account = try await SnapshotLoader(client: client, store: store).loadAccount()
        access.confirm(account, for: client)
        return access.account
    }

    private func clear() {
        characters = []
        plan = nil
        statistics = nil
    }

    func fetch() {
        guard progress == nil, let plan, plan.account == access.account, let client = access.client else { return }
        progress = (0, plan.callCount)
        notice = nil
        let loader = SnapshotLoader(client: client, store: store)
        task = Task {
            do {
                try await loader.loadEnhancements(plan) { [weak self] in await self?.update($0) }
            } catch is CancellationError {
                notice = "멈췄습니다. 다시 누르면 남은 날부터 이어집니다."
            } catch OpenAPIError.dailyLimitReached {
                notice = "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 받을 수 있습니다."
            } catch {
                notice = message(for: error) + " 받은 날까지는 저장했습니다."
            }
            // 키를 바꿨으면 화면이 새 계정으로 이미 다시 읽는다.
            if access.client == nil || access.client === client { await load() }
            progress = nil
        }
    }

    func stop() { task?.cancel() }

    private func update(_ finished: Int) { progress?.finished = finished }
}
