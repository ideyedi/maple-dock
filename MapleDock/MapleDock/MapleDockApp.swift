import MapleDockCore
import SwiftUI

@main
struct MapleDockApp: App {
    private let access = APIAccess(keyStore: SecurityToolKeyStore(), usageStore: UserDefaultsCallUsageStore())

    var body: some Scene {
        Window("MapleDock", id: "main") {
            ContentView()
                .preferredColorScheme(.dark)
                .task { await access.load() }
        }
        Settings {
            SettingsView(access: access).preferredColorScheme(.dark)
        }
    }
}
