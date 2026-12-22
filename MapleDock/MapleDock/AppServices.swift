import Foundation
import MapleOpenAPI
import MapleStorage
import MapleUpdate

/// 앱이 떠 있는 동안 함께 쓰는 것들을 한곳에서 만든다.
final class AppServices {
    let access: APIAccess
    let store: SnapshotStore
    let library: CharacterLibrary
    let backfill: BackfillRunner
    let dailyRefresh: DailyRefresher
    let enhancement: EnhancementModel
    let update: UpdateModel
    let auction = AuctionSession()

    init(access: APIAccess, store: SnapshotStore, update: UpdateModel) {
        self.access = access
        self.store = store
        self.update = update
        library = CharacterLibrary(access: access, store: store)
        backfill = BackfillRunner(access: access, store: store)
        dailyRefresh = DailyRefresher(access: access, store: store)
        enhancement = EnhancementModel(access: access, store: store)
    }

    static func live() throws -> AppServices {
        AppServices(
            access: APIAccess(keyStore: SecurityToolKeyStore(), usageStore: UserDefaultsCallUsageStore()),
            store: try SnapshotStore(fileURL: .applicationSupportDirectory.appending(path: "MapleDock/snapshots.sqlite")),
            update: UpdateModel(current: bundleVersion, latest: ReleaseChecker(assetName: "MapleDock-mac.zip").latest)
        )
    }

    private static var bundleVersion: AppVersion {
        let text = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String
        return text.flatMap(AppVersion.init) ?? AppVersion("0")!
    }
}
