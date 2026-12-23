import MapleModels
import MapleStorage
import SwiftUI

struct CharacterView: View {
    fileprivate enum Page: String, CaseIterable {
        case overview = "개요"
        case equipment = "장비"
        case skills = "스킬"
        case symbols = "심볼"
        case hexa = "HEXA"
        case growth = "성장"
        case history = "기록"
        case expiration = "만료"
        case scheduler = "일정"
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
            case .overview:
                OverviewView(
                    basic: basic,
                    stat: model.day.map(\.stat) ?? model.stat?.value,
                    emptyText: emptyText,
                    diagnostics: model.day == nil ? model.diagnostics : [],
                    summaryText: model.day == nil ? model.summaryText : nil
                )
            case .equipment: EquipmentView(equipment: model.day.map(\.equipment) ?? model.equipment?.value, emptyText: emptyText)
            case .skills: SkillsView(groups: model.skills, isLoading: model.isRefreshing)
            case .symbols: SymbolsView(equipment: model.symbols?.value, isLoading: model.isRefreshing)
            case .hexa: HexaView(matrix: model.hexaMatrix?.value, stat: model.hexaStat?.value, isLoading: model.isRefreshing)
            case .expiration: ExpirationView(items: model.expirationItems, isLoading: model.isRefreshing)
            case .scheduler: SchedulerView(scheduler: model.scheduler?.value, isLoading: model.isRefreshing)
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
                PageTabBar(selection: $page, urgentExpirationCount: model.urgentExpirationCount)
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
            ToolbarItem(placement: .primaryAction) {
                Button("새로고침", systemImage: "arrow.clockwise") {
                    Task {
                        switch page {
                        case .skills: await model.refreshSkills()
                        case .symbols: await model.refreshSymbols()
                        case .hexa: await model.refreshHexa()
                        case .expiration: await model.refreshExpiration()
                        case .scheduler: await model.refreshScheduler()
                        case .overview, .equipment, .growth, .history: await model.refresh()
                        }
                    }
                }
                .disabled(model.isRefreshing || services.access.client == nil)
                .keyboardShortcut("r")
            }
        }
        .task { await model.open() }
        .onChange(of: services.dailyRefresh.revisions[ocid]) { Task { await model.reload() } }
        .task(id: page) {
            model.clearError()
            switch page {
            case .skills: await model.openSkills()
            case .symbols: await model.openSymbols()
            case .hexa: await model.openHexa()
            case .expiration: await model.openExpiration()
            case .scheduler: await model.openScheduler()
            case .overview, .equipment, .growth, .history: break
            }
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
        guard let fetchedAt else { return "" }
        return fetchedAt.formatted(.dateTime.month().day().hour().minute()) + " 조회"
    }

    /// 보고 있는 탭의 자료를 받은 시각. 여러 건으로 된 탭은 가장 먼저 받은 것을 따른다.
    private var fetchedAt: Date? {
        let dates = switch page {
        case .overview: [model.basic?.fetchedAt, model.stat?.fetchedAt]
        case .equipment: [model.equipment?.fetchedAt]
        case .skills: [model.skillsFetchedAt]
        case .symbols: [model.symbols?.fetchedAt]
        case .hexa: [model.hexaMatrix?.fetchedAt, model.hexaStat?.fetchedAt]
        case .expiration: [model.equipment?.fetchedAt, model.pets?.fetchedAt, model.cash?.fetchedAt]
        case .scheduler: [model.scheduler?.fetchedAt]
        case .growth, .history: [model.basic?.fetchedAt]
        }
        return dates.compactMap(\.self).min()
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

/// 9개 탭을 툴바 세그먼트 대신 전용 막대에 두어 hover·선택·분할 뷰 폭에서도 깔끔하게 동작하게 한다.
fileprivate struct PageTabBar: View {
    @Binding var selection: CharacterView.Page
    let urgentExpirationCount: Int
    @State private var hovered: CharacterView.Page?
    @Namespace private var indicator

    var body: some View {
        VStack(spacing: 0) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 2) {
                    ForEach(CharacterView.Page.allCases, id: \.self) { page in
                        let isSelected = selection == page
                        let isHovered = hovered == page
                        Button {
                            selection = page
                        } label: {
                            VStack(spacing: 0) {
                                HStack(spacing: 4) {
                                    Text(page.rawValue)
                                        .font(.callout.weight(isSelected ? .semibold : .regular))
                                        .foregroundStyle(isSelected || isHovered ? .primary : .secondary)
                                    if page == .expiration && urgentExpirationCount > 0 {
                                        Text("\(urgentExpirationCount)")
                                            .font(.caption2.weight(.semibold))
                                            .monospacedDigit()
                                            .foregroundStyle(Theme.maple)
                                    }
                                }
                                .padding(.horizontal, 14)
                                .padding(.vertical, 9)
                                    .background(
                                        RoundedRectangle(cornerRadius: 6)
                                            .fill(isHovered && !isSelected ? Theme.raised.opacity(0.8) : .clear)
                                            .padding(.horizontal, 2)
                                            .padding(.vertical, 4)
                                    )
                                ZStack {
                                    Color.clear.frame(height: 2)
                                    if isSelected {
                                        Capsule()
                                            .fill(Theme.maple)
                                            .frame(height: 2)
                                            .padding(.horizontal, 10)
                                            .matchedGeometryEffect(id: "active-tab", in: indicator)
                                    }
                                }
                            }
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .onHover { inside in
                            hovered = inside ? page : (hovered == page ? nil : hovered)
                        }
                    }
                }
                .padding(.horizontal, 12)
                .animation(.easeOut(duration: 0.14), value: selection)
            }
            Divider()
        }
        .background(Theme.surface)
    }
}
