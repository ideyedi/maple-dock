import MapleDockCore
import SwiftUI

struct CharacterView: View {
    private enum Page: String, CaseIterable {
        case overview = "개요"
        case equipment = "장비"
        case growth = "성장"
    }

    let services: AppServices
    private let ocid: String
    @State private var model: CharacterModel
    @State private var page = Page.overview

    init(ocid: String, services: AppServices) {
        self.ocid = ocid
        self.services = services
        _model = State(initialValue: CharacterModel(ocid: ocid, access: services.access, store: services.store))
    }

    var body: some View {
        Group {
            switch page {
            case .overview: OverviewView(basic: model.basic?.value, stat: model.stat?.value)
            case .equipment: EquipmentView(equipment: model.equipment?.value)
            case .growth:
                // 생성일을 알아야 없는 날짜까지 부르지 않는다.
                if let basic = model.basic?.value {
                    GrowthView(
                        ocid: ocid,
                        createdOn: basic.createdOn,
                        store: services.store,
                        runner: services.backfill,
                        canFetch: services.access.client != nil
                    )
                } else {
                    ContentUnavailableView("아직 불러온 정보가 없습니다", systemImage: "chart.xyaxis.line")
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        // 스크롤 영역이 막대에 닿으면 영역마다 막대 배경이 따로 생겨 끊겨 보인다.
        .padding(.top, 1)
        .safeAreaInset(edge: .top, spacing: 0) {
            if let text = model.error ?? (model.isUpToDate ? "받은 지 15분이 안 됐습니다. 서버 값도 평균 15분마다 바뀌어 다시 부르지 않았습니다." : nil) {
                Text(text)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 20)
                    .padding(.vertical, 10)
                    .background(Theme.raised)
            }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if let basic = model.basic?.value { ExperienceBar(basic: basic) }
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
                .disabled(model.isRefreshing || services.access.client == nil)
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
