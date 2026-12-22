import Foundation
import MapleOpenAPI
import MapleStorage

/// 앱이 떠 있는 동안 함께 쓰는 것들을 한곳에서 만든다.
final class AppServices {
    let access: APIAccess
    let store: SnapshotStore
    let library: CharacterLibrary
    let backfill: BackfillRunner
    let enhancement: EnhancementModel
    let auction = AuctionSession()

    init(access: APIAccess, store: SnapshotStore) {
        self.access = access
        self.store = store
        library = CharacterLibrary(access: access, store: store)
        backfill = BackfillRunner(access: access, store: store)
        enhancement = EnhancementModel(access: access, store: store)
    }

    static func live() throws -> AppServices {
        AppServices(
            access: APIAccess(keyStore: SecurityToolKeyStore(), usageStore: UserDefaultsCallUsageStore()),
            store: try SnapshotStore(fileURL: .applicationSupportDirectory.appending(path: "MapleDock/snapshots.sqlite"))
        )
    }
}
