import MapleDockCore
import SwiftUI

struct CharacterView: View {
    private enum Page: String, CaseIterable {
        case overview = "개요"
        case equipment = "장비"
    }

    let access: APIAccess
    @State private var model: CharacterModel
    @State private var page = Page.overview

    init(ocid: String, access: APIAccess, store: SnapshotStore) {
        self.access = access
        _model = State(initialValue: CharacterModel(ocid: ocid, access: access, store: store))
    }

    var body: some View {
        Group {
            switch page {
            case .overview: OverviewView(basic: model.basic?.value, stat: model.stat?.value)
            case .equipment: EquipmentView(equipment: model.equipment?.value)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        // 스크롤 영역이 막대에 닿으면 영역마다 막대 배경이 따로 생겨 끊겨 보인다.
        .padding(.top, 1)
        .safeAreaInset(edge: .top, spacing: 0) {
            if let error = model.error {
                Text(error)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 20)
                    .padding(.vertical, 10)
                    .background(Theme.raised)
            }
        }
        .navigationTitle(model.basic?.value.name ?? "")
        .navigationSubtitle(subtitle)
        .toolbar {
            ToolbarItem(placement: .principal) {
                Picker("화면", selection: $page) {
                    ForEach(Page.allCases, id: \.self) { Text($0.rawValue) }
                }
                .pickerStyle(.segmented)
            }
            ToolbarItem(placement: .primaryAction) {
                Button("새로고침", systemImage: "arrow.clockwise") {
                    Task { await model.refresh() }
                }
                .disabled(model.isRefreshing || access.client == nil)
                .keyboardShortcut("r")
            }
        }
        .task { await model.open() }
    }

    private var subtitle: String {
        if model.isRefreshing { return "불러오는 중" }
        guard let fetchedAt = model.basic?.fetchedAt else { return "" }
        return fetchedAt.formatted(.dateTime.month().day().hour().minute()) + " 조회"
    }
}
