import MapleModels
import SwiftUI

/// 일일·주간·보스 스케줄러 현황.
struct SchedulerView: View {
    let scheduler: CharacterScheduler?
    let isLoading: Bool

    var body: some View {
        if let scheduler, !scheduler.isEmpty {
            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    if !scheduler.daily.isEmpty {
                        SchedulerSection(title: "일일 콘텐츠", entries: scheduler.daily)
                    }
                    if !scheduler.weekly.isEmpty {
                        SchedulerSection(title: "주간 콘텐츠", entries: scheduler.weekly)
                    }
                    if !scheduler.boss.isEmpty {
                        SchedulerSection(title: "주간 보스", entries: scheduler.boss)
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
}

private struct SchedulerSection: View {
    let title: String
    let entries: [SchedulerEntry]

    var body: some View {
        let done = entries.count(where: \.isComplete)
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(title).fontWeight(.semibold)
                Spacer()
                Text("\(done) / \(entries.count) 완료")
                    .font(.callout)
                    .monospacedDigit()
                    .foregroundStyle(done == entries.count ? Theme.maple : .secondary)
            }
            ProgressView(value: Double(done), total: Double(max(entries.count, 1)))
                .tint(Theme.maple)
            Divider()
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 10)], spacing: 10) {
                ForEach(entries) { entry in
                    HStack(spacing: 8) {
                        Image(systemName: entry.isComplete ? "checkmark.circle.fill" : "circle")
                            .foregroundStyle(entry.isComplete ? Theme.maple : .secondary)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(entry.name)
                                .foregroundStyle(entry.isComplete ? .secondary : .primary)
                                .lineLimit(1)
                            if let difficulty = entry.difficulty, !difficulty.isEmpty {
                                Text(difficulty).font(.caption2).foregroundStyle(.tertiary)
                            }
                        }
                        Spacer()
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 8)
                    .background(Theme.background, in: .rect(cornerRadius: 8))
                }
            }
        }
        .panel()
    }
}
