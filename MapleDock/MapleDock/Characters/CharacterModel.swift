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
            try await loader.refresh(.basic, ocid: ocid)
            try await loader.refresh(.stat, ocid: ocid)
            try await loader.refresh(.itemEquipment, ocid: ocid)
            try await readSaved()
        }
    }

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
