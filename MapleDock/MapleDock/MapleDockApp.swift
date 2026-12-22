import SwiftUI

@main
struct MapleDockApp: App {
    private let services: Result<AppServices, any Error>

    init() {
        // 이미지가 URL 캐시로 디스크에 남지 않게 메모리에만 둔다.
        URLCache.shared = URLCache(memoryCapacity: 64 * 1024 * 1024, diskCapacity: 0)
        services = Result { try AppServices.live() }
    }

    var body: some Scene {
        Window("MapleDock", id: "main") {
            Group {
                switch services {
                case .success(let services):
                    RootView(services: services)
                case .failure:
                    ContentUnavailableView(
                        "저장소를 열지 못했습니다",
                        systemImage: "externaldrive.badge.xmark",
                        description: Text("디스크 공간을 확인하고 앱을 다시 켜 주세요.")
                    )
                }
            }
            .preferredColorScheme(.dark)
        }
        Settings {
            if case .success(let services) = services {
                SettingsView(access: services.access, update: services.update, auction: services.auction).preferredColorScheme(.dark)
            }
        }
    }
}
