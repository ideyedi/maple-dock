import MapleStorage
import SwiftUI

struct RootView: View {
    let services: AppServices
    @State private var selection: Destination?
    @State private var showsAuctionSplit = false
    @AppStorage("character.mainOcid") private var mainCharacterOcid = ""

    var body: some View {
        NavigationSplitView {
            Sidebar(access: services.access, library: services.library, update: services.update, selection: $selection)
                .navigationSplitViewColumnWidth(min: 200, ideal: 230, max: 240)
        } detail: {
            content
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(Theme.background)
                .toolbar {
                    if selection != .auction {
                        ToolbarItem(placement: .automatic) {
                            Toggle(isOn: $showsAuctionSplit) {
                                Label("옥션 분할", systemImage: "sidebar.right")
                            }
                            .toggleStyle(.button)
                            .help("웹 옥션과 나란히 보기")
                        }
                    }
                }
        }
        .frame(minWidth: 1040, minHeight: 680)
        .task {
            await services.library.load()
            await services.access.load()
            if services.access.keyState == .ready, services.library.characters.isEmpty { await services.library.syncAccount() }
            let preferred = services.library.visibleCharacters.first { $0.ocid == mainCharacterOcid }
                ?? services.library.visibleCharacters.first
            selection = preferred.map { .character(ocid: $0.ocid) }
            await services.dailyRefresh.run()
        }
        .task { await services.update.checkAutomatically() }
        // 키를 넣거나 바꾸면 그 계정의 캐릭터로 다시 불러온다.
        .onChange(of: services.access.keyRevision) {
            Task {
                await services.library.syncAccount()
                if case .character(let ocid) = selection, !services.library.characters.contains(where: { $0.ocid == ocid }) {
                    selection = nil
                }
            }
        }
    }

    @ViewBuilder private var content: some View {
        if selection == .auction {
            AuctionView(session: services.auction)
        } else {
            // 나누지 않을 때도 같은 자리에 두어, 켜고 꺼도 보던 탭과 날짜가 남게 한다.
            HSplitView {
                // 가장 작은 창에서 사이드바를 뺀 폭에 둘이 들어가야 한다. 넘치면 화면 전체가 옆으로 밀려 잘린다.
                detail
                    .frame(minWidth: 456, maxWidth: .infinity, maxHeight: .infinity)
                if showsAuctionSplit {
                    AuctionView(session: services.auction, showsTitle: false)
                        .frame(minWidth: 340, maxWidth: .infinity, maxHeight: .infinity)
                }
            }
        }
    }

    @ViewBuilder private var detail: some View {
        switch selection {
        case .character(let ocid):
            CharacterView(ocid: ocid, services: services).id(ocid)
        case .enhancement:
            EnhancementView(model: services.enhancement, canFetch: services.access.client != nil)
        case .auction:
            AuctionView(session: services.auction)
        case nil:
            EmptyGuide(access: services.access, library: services.library)
        }
    }
}

private struct EmptyGuide: View {
    let access: APIAccess
    let library: CharacterLibrary

    var body: some View {
        switch access.keyState {
        case .loading:
            ProgressView()
        case .missing:
            ContentUnavailableView {
                Label("API 키를 넣어 주세요", systemImage: "key")
            } description: {
                Text("NEXON Open API 키가 있으면 계정의 캐릭터를 불러옵니다.")
            } actions: {
                SettingsLink { Text("설정 열기") }
            }
        case .unavailable:
            ContentUnavailableView(
                "키체인을 읽지 못했습니다",
                systemImage: "key.slash",
                description: Text("설정에서 키를 다시 저장해 보세요.")
            )
        case .ready where library.characters.isEmpty && !library.isLoading:
            ContentUnavailableView(
                "캐릭터가 없습니다",
                systemImage: "person.2",
                description: Text("왼쪽 위 버튼으로 계정 캐릭터를 불러오거나 닉네임으로 추가하세요.")
            )
        case .ready:
            ContentUnavailableView("캐릭터를 골라 주세요", systemImage: "person.2")
        }
    }
}
