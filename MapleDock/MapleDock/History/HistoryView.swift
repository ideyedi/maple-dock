import MapleModels
import MapleStorage
import SwiftUI

/// 날짜마다 무엇이 달라졌는지 최근 날짜부터 늘어놓는다.
struct HistoryView: View {
    let runner: BackfillRunner
    let open: (GameDate) -> Void
    @State private var model: HistoryModel

    init(ocid: String, store: SnapshotStore, runner: BackfillRunner, open: @escaping (GameDate) -> Void) {
        self.runner = runner
        self.open = open
        _model = State(initialValue: HistoryModel(ocid: ocid, store: store))
    }

    var body: some View {
        Group {
            if let error = model.error {
                ContentUnavailableView(error, systemImage: "clock")
            } else if let logs = model.logs, logs.isEmpty {
                ContentUnavailableView(
                    "저장된 과거 기록이 없습니다",
                    systemImage: "clock",
                    description: Text("성장 화면에서 기록 채우기를 누르면 날짜별 변화가 나옵니다.")
                )
            } else if let logs = model.logs {
                ScrollView {
                    LazyVStack(spacing: 0) {
                        ForEach(logs) { log in
                            if log.id != logs.first?.id { Divider() }
                            DayRow(log: log) { open(log.record.date) }
                        }
                    }
                    .panel(padding: 0)
                    .padding(20)
                }
            } else {
                ProgressView()
            }
        }
        .task { await model.load() }
        .onChange(of: runner.run == nil) {
            if runner.run == nil { Task { await model.load() } }
        }
    }
}

private struct DayRow: View {
    let log: DayLog
    let open: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .firstTextBaseline, spacing: 16) {
                Text(log.record.date.longText).fontWeight(.semibold)
                    .frame(width: DayRow.labelWidth, alignment: .leading)
                Text(levelText).frame(width: 130, alignment: .leading)
                Text(log.record.combatPower?.koreanGrouped ?? "-")
                if let change = powerChange { Text(change).foregroundStyle(.secondary) }
                Spacer()
                if let gap { Text(gap).foregroundStyle(.tertiary) }
                Button("이날 보기", action: open)
            }
            if let presets = presetChange {
                ChangeLine(label: "적용 프리셋") { Text(presets) }
            }
            ForEach(Array(log.gear.enumerated()), id: \.offset) { GearLine(change: $0.element) }
        }
        .monospacedDigit()
        .padding(.horizontal, 20)
        .padding(.vertical, 14)
    }

    static let labelWidth: CGFloat = 170

    private var levelText: String {
        guard let level = log.record.level else { return "-" }
        let rate = log.record.experienceRate.map { " \($0.formatted(.number.precision(.fractionLength(1))))%" } ?? ""
        return "Lv. \(level)\(rate)"
    }

    /// 전투력은 적용 프리셋 기준이라, 프리셋이 같을 때만 견준다.
    private var powerChange: String? {
        guard let previous = log.previous, previous.preset == log.record.preset,
              let old = previous.combatPower, let new = log.record.combatPower, old != new else { return nil }
        return (new > old ? "+" : "") + (new - old).koreanGrouped
    }

    private var presetChange: String? {
        guard let old = log.previous?.preset, let new = log.record.preset, old != new else { return nil }
        return "\(old) → \(new)"
    }

    private var gap: String? {
        guard let previous = log.previous else { return "첫 기록" }
        return previous.date.adding(days: 1) == log.record.date ? nil : "\(previous.date.shortText) 기록과 비교"
    }
}

private struct ChangeLine<Content: View>: View {
    let label: String
    @ViewBuilder let content: Content

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 16) {
            Text(label).foregroundStyle(.secondary).frame(width: DayRow.labelWidth, alignment: .leading)
            content
        }
    }
}

private struct GearLine: View {
    let change: GearChange

    var body: some View {
        ChangeLine(label: change.slot) {
            VStack(alignment: .leading, spacing: 4) {
                Text(title)
                ForEach(details, id: \.self) { Text($0).foregroundStyle(.secondary) }
            }
            Spacer(minLength: 16)
            if change.presets.count < 3 {
                Text("프리셋 " + change.presets.map(String.init).joined(separator: "·")).foregroundStyle(.tertiary)
            }
        }
    }

    private var title: String {
        switch (change.before, change.after) {
        case (let before?, let after?) where before.name != after.name: "\(name(before)) → \(name(after))"
        case (let before?, nil): "\(name(before)) 해제"
        case (nil, let after?): "\(name(after)) 착용"
        case (_, let after?): after.name
        case (nil, nil): ""
        }
    }

    /// 같은 장비를 강화했을 때 무엇이 올랐는지.
    private var details: [String] {
        guard let before = change.before, let after = change.after, before.name == after.name else { return [] }
        var lines: [String] = []
        if before.starforce != after.starforce { lines.append("스타포스 \(before.starforce) → \(after.starforce)") }
        lines += potential("잠재능력", before.potential, after.potential)
        lines += potential("에디셔널", before.additionalPotential, after.additionalPotential)
        return lines
    }

    private func name(_ item: GearChange.Item) -> String {
        item.starforce > 0 ? "\(item.name) ★\(item.starforce)" : item.name
    }

    private func potential(_ title: String, _ before: EquippedItem.Potential?, _ after: EquippedItem.Potential?) -> [String] {
        if before == after { return [] }
        let options = after.map { $0.lines.joined(separator: ", ") } ?? ""
        let grade = before?.grade == after?.grade
            ? after?.grade ?? ""
            : "\(before?.grade ?? "없음") → \(after?.grade ?? "없음")"
        return ["\(title) \(grade)" + (options.isEmpty ? "" : ": \(options)")]
    }
}
