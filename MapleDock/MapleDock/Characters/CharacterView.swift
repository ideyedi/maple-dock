import MapleModels
import MapleStorage
import SwiftUI

struct CharacterView: View {
    private enum Page: String, CaseIterable {
        case overview = "개요"
        case equipment = "장비"
        case skills = "스킬"
        case growth = "성장"
        case history = "기록"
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
            case .overview: OverviewView(basic: basic, stat: model.day.map(\.stat) ?? model.stat?.value, emptyText: emptyText)
            case .equipment: EquipmentView(equipment: model.day.map(\.equipment) ?? model.equipment?.value, emptyText: emptyText)
            case .skills: SkillsView(groups: model.skills, isLoading: model.isRefreshing)
            case .history:
                HistoryView(ocid: ocid, store: services.store, runner: services.backfill) { date in
                    Task {
                        await model.show(date)
                        page = .overview
                    }
                }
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
            VStack(spacing: 0) {
                if let text = model.error ?? (model.isUpToDate ? "받은 지 15분이 안 돼 다시 부르지 않았습니다. 서버 값도 평균 15분마다 바뀝니다." : nil) {
                    Text(text)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 20)
                        .padding(.vertical, 10)
                        .background(Theme.raised)
                }
                if let day = model.day, page == .overview || page == .equipment {
                    DayBar(date: day.date, model: model)
                }
            }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if let basic { ExperienceBar(basic: basic) }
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
                    Task { await page == .skills ? model.refreshSkills() : model.refresh() }
                }
                .disabled(model.isRefreshing || services.access.client == nil)
                .keyboardShortcut("r")
            }
        }
        .task { await model.open() }
        .onChange(of: services.dailyRefresh.revisions[ocid]) { Task { await model.reload() } }
        .task(id: page) {
            if page == .skills { await model.openSkills() }
        }
        .task(id: model.isUpToDate) {
            guard model.isUpToDate, (try? await Task.sleep(for: .seconds(5))) != nil else { return }
            model.dismissUpToDate()
        }
    }

    /// 과거 기록은 개요와 장비에서만 본다. 성장과 기록은 늘 전체를 다룬다.
    private var basic: CharacterBasic? {
        guard let day = model.day, page == .overview || page == .equipment else { return model.basic?.value }
        return day.basic
    }

    private var emptyText: String { model.day == nil ? "아직 불러온 정보가 없습니다" : "이날의 값은 서버가 비워 보냈습니다" }

    private var subtitle: String {
        if model.isRefreshing { return "불러오는 중" }
        guard let fetchedAt = model.basic?.fetchedAt else { return "" }
        return fetchedAt.formatted(.dateTime.month().day().hour().minute()) + " 조회"
    }
}

/// 과거 기록을 보고 있음을 알리고 앞뒤 기록으로 옮겨 간다.
private struct DayBar: View {
    let date: GameDate
    let model: CharacterModel

    var body: some View {
        HStack(spacing: 8) {
            step("앞 기록", systemImage: "chevron.left", to: model.earlierDay)
            Text("\(date.longText) 기록").fontWeight(.semibold).monospacedDigit()
            step("뒤 기록", systemImage: "chevron.right", to: model.laterDay)
            Spacer()
            Button("최신 값 보기") { Task { await model.show(nil) } }
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 8)
        .background(Theme.raised)
    }

    private func step(_ title: String, systemImage: String, to target: GameDate?) -> some View {
        Button(title, systemImage: systemImage) { Task { await model.show(target) } }
            .labelStyle(.iconOnly)
            .buttonStyle(.borderless)
            .disabled(target == nil)
    }
}
