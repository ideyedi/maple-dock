import MapleModels
import SwiftUI

/// 일일·주간·보스 스케줄러 현황.
struct SchedulerView: View {
    let scheduler: CharacterScheduler?
    let isLoading: Bool
    @State private var registeredOnly = false
    @State private var bossFilter = BossFilter.all

    fileprivate enum BossFilter: String, CaseIterable {
        case all = "전체"
        case completed = "완료"
        case weekly = "주간"
        case monthly = "월간"
        case daily = "일간"
    }

    var body: some View {
        if let scheduler, !scheduler.isEmpty {
            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    HStack {
                        Toggle("인게임 등록 항목만 보기", isOn: $registeredOnly)
                            .toggleStyle(.checkbox)
                            .font(.callout)
                        Spacer()
                        if let cleared = scheduler.weeklyBossClearCount, let limit = scheduler.weeklyBossClearLimitCount {
                            Text("주간 보스 결정석 \(cleared) / \(limit)")
                                .font(.callout)
                                .monospacedDigit()
                                .foregroundStyle(.secondary)
                        }
                    }

                    let daily = filtered(scheduler.daily)
                    let weekly = filtered(scheduler.weekly)
                    let boss = filteredBosses(scheduler.boss)

                    if !daily.isEmpty {
                        SchedulerSection(title: "일일 콘텐츠", entries: daily)
                    }
                    if !weekly.isEmpty {
                        SchedulerSection(title: "주간 콘텐츠", entries: weekly)
                    }
                    if !scheduler.boss.isEmpty {
                        SchedulerSection(
                            title: "보스",
                            entries: boss,
                            summaryOverride: scheduler.weeklyBossClearCount.flatMap { cleared in
                                scheduler.weeklyBossClearLimitCount.map { (cleared, $0) }
                            },
                            bossFilter: $bossFilter
                        )
                    }
                    if daily.isEmpty && weekly.isEmpty && boss.isEmpty {
                        ContentUnavailableView("조건에 맞는 스케줄러 항목이 없습니다", systemImage: "checklist")
                            .frame(maxWidth: .infinity, minHeight: 200)
                    }
                }
                .padding(20)
            }
        } else if isLoading {
            ProgressView()
        } else {
            ContentUnavailableView(
                scheduler == nil ? "아직 불러온 스케줄러 정보가 없습니다" : "등록된 스케줄러 항목이 없습니다",
                systemImage: "checklist"
            )
        }
    }

    private func filtered(_ entries: [SchedulerEntry]) -> [SchedulerEntry] {
        registeredOnly ? entries.filter(\.isRegistered) : entries
    }

    private func filteredBosses(_ entries: [SchedulerEntry]) -> [SchedulerEntry] {
        let base = registeredOnly ? entries.filter(\.isRegistered) : entries
        return switch bossFilter {
        case .all: base
        case .completed: base.filter(\.isComplete)
        case .weekly: base.filter { $0.cycle == "bossWeekly" }
        case .monthly: base.filter { $0.cycle == "bossMonthly" }
        case .daily: base.filter { $0.cycle == "bossDaily" }
        }
    }
}

fileprivate struct SchedulerSection: View {
    let title: String
    let entries: [SchedulerEntry]
    var summaryOverride: (done: Int, total: Int)?
    var bossFilter: Binding<SchedulerView.BossFilter>?

    var body: some View {
        let done = summaryOverride?.done ?? entries.count(where: \.isComplete)
        let total = summaryOverride?.total ?? entries.count
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(title).fontWeight(.semibold)
                if let bossFilter {
                    HStack(spacing: 4) {
                        ForEach(SchedulerView.BossFilter.allCases, id: \.self) { filter in
                            Button(filter.rawValue) { bossFilter.wrappedValue = filter }
                                .buttonStyle(.bordered)
                                .controlSize(.small)
                                .tint(bossFilter.wrappedValue == filter ? Theme.maple : .secondary)
                        }
                    }
                    .padding(.leading, 8)
                }
                Spacer()
                Text("\(done) / \(total) 완료")
                    .font(.callout)
                    .monospacedDigit()
                    .foregroundStyle(done == total && total > 0 ? Theme.maple : .secondary)
            }
            ProgressView(value: Double(min(done, max(total, 1))), total: Double(max(total, 1)))
                .tint(Theme.maple)
            Divider()
            if entries.isEmpty {
                Text("해당 조건의 항목이 없습니다.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.vertical, 4)
            } else {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 10)], spacing: 10) {
                ForEach(entries) { entry in
                    HStack(spacing: 8) {
                        Image(systemName: entry.isComplete ? "checkmark.circle.fill" : "circle")
                            .foregroundStyle(entry.isComplete ? Theme.maple : .secondary)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(entry.name)
                                .foregroundStyle(entry.isComplete ? .secondary : .primary)
                                .lineLimit(1)
                            let detail = detailText(for: entry)
                            if !detail.isEmpty {
                                Text(detail).font(.caption2).foregroundStyle(.tertiary)
                            }
                        }
                        Spacer()
                        if let count = entry.countText {
                            Text(count)
                                .font(.caption)
                                .monospacedDigit()
                                .foregroundStyle(entry.isComplete ? Theme.maple : .secondary)
                        }
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 8)
                    .background(Theme.background, in: .rect(cornerRadius: 8))
                }
            }
            }
        }
        .panel()
    }

    private func detailText(for entry: SchedulerEntry) -> String {
        var parts: [String] = []
        if let difficulty = entry.difficulty, !difficulty.isEmpty { parts.append(difficulty) }
        if let cycle = entry.cycleLabel { parts.append(cycle) }
        return parts.joined(separator: " · ")
    }
}
