import MapleModels
import MapleStorage
import MapleSync
import SwiftUI

struct GrowthView: View {
    let runner: BackfillRunner
    let canFetch: Bool
    @State private var model: GrowthModel

    init(ocid: String, createdOn: GameDate?, store: SnapshotStore, runner: BackfillRunner, canFetch: Bool) {
        self.runner = runner
        self.canFetch = canFetch
        _model = State(initialValue: GrowthModel(ocid: ocid, createdOn: createdOn, store: store))
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                HStack {
                    Picker("기간", selection: $model.range) {
                        ForEach(HistoryRange.allCases) { Text($0.title) }
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .fixedSize()
                    Spacer()
                    BackfillControl(model: model, runner: runner, canFetch: canFetch)
                }
                if let text = model.error ?? notice {
                    Text(text).foregroundStyle(.secondary)
                }
                charts
            }
            .padding(20)
        }
        .task { await model.load() }
        .onChange(of: runner.run == nil) {
            if runner.run == nil { Task { await model.load() } }
        }
    }

    private var notice: String? {
        runner.notice.flatMap { $0.ocid == model.ocid ? $0.text : nil }
    }

    @ViewBuilder private var charts: some View {
        let records = model.records
        if model.isLoading {
            ProgressView().frame(maxWidth: .infinity, minHeight: 300)
        } else if records.isEmpty {
            ContentUnavailableView(
                "저장된 과거 기록이 없습니다",
                systemImage: "chart.xyaxis.line",
                description: Text("위의 기록 채우기를 누르면 어제까지의 기록을 받아 옵니다.")
            )
            .frame(maxWidth: .infinity, minHeight: 300)
        } else {
            CombatPowerChart(records: records)
            LevelChart(records: records)
            let growth = model.growth
            if !growth.isEmpty { DailyGrowthChart(growth: growth, days: records.map(\.date)) }
        }
    }
}

private struct BackfillControl: View {
    let model: GrowthModel
    let runner: BackfillRunner
    let canFetch: Bool

    var body: some View {
        HStack(spacing: 12) {
            if let run = runner.run {
                if run.ocid == model.ocid {
                    ProgressView(value: Double(run.progress.finished), total: Double(max(run.plan.days.count, 1)))
                        .frame(width: 160)
                        .tint(Theme.maple)
                    Text("\(run.progress.finished) / \(run.plan.days.count)일").monospacedDigit()
                    Button("멈추기") { runner.stop() }
                } else {
                    Text("다른 캐릭터의 기록을 채우는 중입니다.").foregroundStyle(.secondary)
                }
            } else if let plan = model.plan {
                if plan.days.isEmpty {
                    Text("이 기간의 기록이 모두 있습니다.").foregroundStyle(.secondary)
                } else {
                    Text("빈 날 \(plan.days.count)일, 호출 \(plan.callCount)건")
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                    Button("기록 채우기") { runner.start(plan, ocid: model.ocid) }
                        .disabled(!canFetch)
                }
            }
        }
    }
}
