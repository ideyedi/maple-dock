import MapleStorage
import SwiftUI

struct EnhancementView: View {
    @Bindable var model: EnhancementModel
    let canFetch: Bool

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                controls
                if let notice = model.notice {
                    Text(notice).foregroundStyle(.secondary)
                }
                if let statistics = model.statistics {
                    if statistics.isEmpty {
                        ContentUnavailableView(
                            isComplete ? "이 기간에는 강화하지 않았습니다" : "받아 둔 강화 이력이 없습니다",
                            systemImage: "star",
                            description: isComplete ? nil : Text("위의 이력 받기를 누르면 어제까지의 이력을 받아 옵니다.")
                        )
                        .frame(maxWidth: .infinity, minHeight: 300)
                    } else {
                        HStack(alignment: .top, spacing: 16) {
                            StarforcePanel(statistics: statistics)
                            PotentialPanel(rows: statistics.potential)
                        }
                    }
                }
            }
            .padding(20)
        }
        .padding(.top, 1)
        .navigationTitle("강화 통계")
        .navigationSubtitle("계정 전체의 스타포스, 큐브, 잠재능력 재설정")
        .task(id: model.keyRevision) { await model.load() }
    }

    private var isComplete: Bool { model.plan?.callCount == 0 }

    private var controls: some View {
        HStack(spacing: 12) {
            Picker("기간", selection: $model.period) {
                ForEach(EnhancementModel.Period.allCases) { Text($0.title) }
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
            if model.characters.count > 1 {
                Picker("캐릭터", selection: $model.character) {
                    Text("모든 캐릭터").tag(String?.none)
                    Divider()
                    ForEach(model.characters, id: \.self) { Text($0).tag(String?.some($0)) }
                }
                .labelsHidden()
                .fixedSize()
            }
            Spacer()
            fetchControl
        }
    }

    @ViewBuilder private var fetchControl: some View {
        if let progress = model.progress {
            ProgressView(value: Double(progress.finished), total: Double(max(progress.total, 1)))
                .frame(width: 160)
                .tint(Theme.maple)
            Text("\(progress.finished) / \(progress.total)건").monospacedDigit()
            Button("멈추기") { model.stop() }
        } else if let plan = model.plan {
            if plan.callCount == 0 {
                Text("이 기간의 이력이 모두 있습니다.").foregroundStyle(.secondary)
            } else {
                Text("호출 \(plan.callCount)건 이상").monospacedDigit().foregroundStyle(.secondary)
                Button("이력 받기") { model.fetch() }.disabled(!canFetch)
            }
        }
    }
}

private extension EnhancementStatistics {
    var isEmpty: Bool { starforce.isEmpty && potential.isEmpty && scrollTries == 0 }
}

private struct StarforcePanel: View {
    let statistics: EnhancementStatistics

    var body: some View {
        let rows = statistics.starforce
        let tries = rows.map(\.tries).reduce(0, +)
        VStack(alignment: .leading, spacing: 16) {
            PanelTitle(title: "스타포스", summary: "\(tries)회 시도, 파괴 \(rows.map(\.destroyed).reduce(0, +))회")
            if !rows.isEmpty {
                Grid(alignment: .trailing, horizontalSpacing: 20, verticalSpacing: 8) {
                    GridRow {
                        Text("단계").frame(maxWidth: .infinity, alignment: .leading)
                        ForEach(["시도", "성공", "성공률", "파괴"], id: \.self) { Text($0) }
                    }
                    .foregroundStyle(.secondary)
                    Divider()
                    ForEach(rows) { row in
                        GridRow {
                            Text("\(row.star) → \(row.star + 1)성").gridColumnAlignment(.leading)
                            Text("\(row.tries)")
                            Text("\(row.successes)")
                            Text(rate(row.successes, of: row.tries))
                            Text("\(row.destroyed)").foregroundStyle(row.destroyed == 0 ? .tertiary : .primary)
                        }
                    }
                }
            }
            if statistics.scrollTries > 0 {
                Text("주문서나 특수 재화로 올린 \(statistics.scrollTries)회는 표에서 뺐습니다.").foregroundStyle(.secondary)
            }
        }
        .monospacedDigit()
        .panel()
    }
}

private struct PotentialPanel: View {
    let rows: [EnhancementStatistics.Potential]

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            PanelTitle(title: "큐브와 잠재능력 재설정", summary: "\(rows.map(\.tries).reduce(0, +))회")
            if !rows.isEmpty {
                Grid(alignment: .trailing, horizontalSpacing: 20, verticalSpacing: 8) {
                    GridRow {
                        Text("종류").frame(maxWidth: .infinity, alignment: .leading)
                        ForEach(["사용", "등급 상승", "상승률"], id: \.self) { Text($0) }
                    }
                    .foregroundStyle(.secondary)
                    Divider()
                    ForEach(rows) { row in
                        GridRow {
                            Text(row.source).lineLimit(1).gridColumnAlignment(.leading)
                            Text("\(row.tries)")
                            Text("\(row.gradeUps)")
                            Text(rate(row.gradeUps, of: row.tries))
                        }
                    }
                }
            }
        }
        .monospacedDigit()
        .panel()
    }
}

private struct PanelTitle: View {
    let title: String
    let summary: String

    var body: some View {
        HStack {
            Text(title).fontWeight(.semibold)
            Spacer()
            Text(summary).foregroundStyle(.secondary)
        }
    }
}

private func rate(_ count: Int, of total: Int) -> String {
    (Double(count) / Double(max(total, 1))).formatted(.percent.precision(.fractionLength(1)))
}
