import MapleDockCore
import SwiftUI

struct CharacterView: View {
    let access: APIAccess
    @State private var model: CharacterModel

    init(ocid: String, access: APIAccess, store: SnapshotStore) {
        self.access = access
        _model = State(initialValue: CharacterModel(ocid: ocid, access: access, store: store))
    }

    var body: some View {
        OverviewView(basic: model.basic?.value, stat: model.stat?.value)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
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
