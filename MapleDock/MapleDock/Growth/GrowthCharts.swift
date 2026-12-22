import Charts
import MapleDockCore
import SwiftUI

/// 전투력은 그날 적용된 프리셋 기준이라, 프리셋이 바뀌어 생긴 변화를 알아볼 수 있게 점으로 구분한다.
struct CombatPowerChart: View {
    let records: [DailyRecord]
    @State private var selection: Date?

    var body: some View {
        let points = records.filter { $0.combatPower != nil }
        ChartPanel(title: "전투력", height: 280, detail: detail(selected(in: points) ?? points.last)) {
            Chart {
                ForEach(points) { record in
                    LineMark(x: .value("날짜", record.date.start), y: .value("전투력", record.combatPower ?? 0))
                        .foregroundStyle(Theme.chartLine)
                        .lineStyle(StrokeStyle(lineWidth: 2))
                }
                ForEach(points) { record in
                    PointMark(x: .value("날짜", record.date.start), y: .value("전투력", record.combatPower ?? 0))
                        .foregroundStyle(by: .value("프리셋", presetName(record)))
                        .symbol(by: .value("프리셋", presetName(record)))
                        .symbolSize(pointSize(points.count))
                }
                if let record = selected(in: points) { SelectionRule(date: record.date) }
            }
            .chartForegroundStyleScale(domain: presetNames(points), range: presetNames(points).map { Theme.preset($0) })
            .chartSymbolScale(domain: presetNames(points), range: presetNames(points).map(symbol))
            .chartLegend(presetNames(points).count > 1 ? .visible : .hidden)
            .chartYScale(domain: .automatic(includesZero: false))
            .chartYAxis {
                AxisMarks { value in
                    AxisGridLine().foregroundStyle(Theme.line)
                    AxisValueLabel { if let number = value.as(Int.self) { AxisText(number.koreanRounded) } }
                }
            }
            .historyAxis(points.map(\.date.start), selection: $selection)
        }
    }

    private func selected(in points: [DailyRecord]) -> DailyRecord? { points.nearest(to: selection) }

    private func detail(_ record: DailyRecord?) -> (String, String)? {
        guard let record, let power = record.combatPower else { return nil }
        return (power.koreanGrouped, "\(record.date.shortText) · \(presetName(record))")
    }

    private func presetName(_ record: DailyRecord) -> String {
        record.preset.map { "프리셋 \($0)" } ?? "프리셋 모름"
    }

    private func presetNames(_ points: [DailyRecord]) -> [String] { Set(points.map(presetName)).sorted() }

    private func symbol(_ name: String) -> BasicChartSymbolShape {
        switch name {
        case "프리셋 1": .circle
        case "프리셋 2": .square
        case "프리셋 3": .triangle
        default: .cross
        }
    }
}

/// 레벨과 경험치 비율을 한 줄로 잇는다. 272 레벨 50% 는 272.5 자리에 찍힌다.
struct LevelChart: View {
    let records: [DailyRecord]
    @State private var selection: Date?

    var body: some View {
        let points = records.filter { $0.level != nil }
        ChartPanel(title: "레벨", height: 150, detail: detail(selected(in: points) ?? points.last)) {
            Chart {
                ForEach(points) { record in
                    LineMark(x: .value("날짜", record.date.start), y: .value("레벨", height(record)))
                        .lineStyle(StrokeStyle(lineWidth: 2))
                    // 날이 많으면 선만으로 충분하다. 하루뿐일 때는 선이 그려지지 않아 점이 필요하다.
                    if points.count <= 31 {
                        PointMark(x: .value("날짜", record.date.start), y: .value("레벨", height(record)))
                            .symbolSize(pointSize(points.count))
                    }
                }
                .foregroundStyle(Theme.maple)
                if let record = selected(in: points) { SelectionRule(date: record.date) }
            }
            .chartYScale(domain: .automatic(includesZero: false))
            .chartYAxis {
                AxisMarks { value in
                    AxisGridLine().foregroundStyle(Theme.line)
                    AxisValueLabel { if let number = value.as(Double.self) { AxisText(axisText(number)) } }
                }
            }
            .historyAxis(points.map(\.date.start), selection: $selection)
        }
    }

    private func selected(in points: [DailyRecord]) -> DailyRecord? { points.nearest(to: selection) }

    private func height(_ record: DailyRecord) -> Double {
        Double(record.level ?? 0) + (record.experienceRate ?? 0) / 100
    }

    private func detail(_ record: DailyRecord?) -> (String, String)? {
        guard let record, let level = record.level else { return nil }
        let rate = record.experienceRate.map { " \($0.formatted(.number.precision(.fractionLength(0...3))))%" } ?? ""
        return ("Lv. \(level)\(rate)", record.date.shortText)
    }

    private func axisText(_ value: Double) -> String {
        let level = Int(value.rounded(.down))
        let rate = Int(((value - Double(level)) * 100).rounded())
        return rate == 0 ? "\(level)" : "\(level) \(rate)%"
    }
}

private struct ChartPanel<Content: View>: View {
    let title: String
    let height: CGFloat
    /// 고른 날의 값과 날짜. 고르지 않았으면 마지막 날.
    let detail: (value: String, caption: String)?
    @ViewBuilder let chart: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .firstTextBaseline) {
                Text(title).fontWeight(.semibold)
                Spacer()
                if let detail {
                    Text(detail.value).fontWeight(.semibold).monospacedDigit()
                    Text(detail.caption).foregroundStyle(.secondary).monospacedDigit()
                }
            }
            chart.frame(height: height)
        }
        .panel()
    }
}

/// 두 차트의 날짜가 위아래로 맞도록 세로축 글자 폭을 같게 둔다.
private struct AxisText: View {
    let text: String

    init(_ text: String) { self.text = text }

    var body: some View {
        Text(text).monospacedDigit().frame(width: 56, alignment: .leading)
    }
}

private struct SelectionRule: ChartContent {
    let date: GameDate

    var body: some ChartContent {
        RuleMark(x: .value("날짜", date.start))
            .foregroundStyle(.secondary)
            .lineStyle(StrokeStyle(lineWidth: 1))
    }
}

@AxisMarkBuilder
private func dateMark(_ value: AxisValue) -> some AxisMark {
    AxisGridLine().foregroundStyle(Theme.line)
    AxisValueLabel(anchor: .top, verticalSpacing: 8) {
        if let date = value.as(Date.self) { Text(GameDate(containing: date).shortText) }
    }
}

private func pointSize(_ count: Int) -> CGFloat { count > 120 ? 12 : count > 31 ? 28 : 50 }

private extension View {
    /// 날짜 축은 기기의 시간대와 상관없이 한국 날짜로 보인다.
    func historyAxis(_ dates: [Date], selection: Binding<Date?>) -> some View {
        chartXAxis {
            // 며칠뿐일 때 자동 눈금은 시간 단위로 나뉘어 같은 날짜가 되풀이된다.
            if dates.count <= 7 {
                AxisMarks(values: dates) { dateMark($0) }
            } else {
                AxisMarks { dateMark($0) }
            }
        }
        .chartXScale(range: .plotDimension(padding: 28))
        .chartXSelection(value: selection)
        .environment(\.calendar, GameDate.calendar)
        .environment(\.timeZone, GameDate.calendar.timeZone)
    }
}

private extension [DailyRecord] {
    func nearest(to date: Date?) -> DailyRecord? {
        guard let date else { return nil }
        return self.min { abs($0.date.start.timeIntervalSince(date)) < abs($1.date.start.timeIntervalSince(date)) }
    }
}

private extension GameDate {
    var shortText: String { "\(year % 100).\(month).\(day)" }
}

private extension Int {
    /// 축에 쓰는 짧은 표기. 22505877 → "2251만"
    var koreanRounded: String {
        let (unit, name) = magnitude >= 100_000_000 ? (100_000_000.0, "억") : magnitude >= 10_000 ? (10_000.0, "만") : (1.0, "")
        let digits = name == "억" ? 0...2 : 0...0
        return (Double(self) / unit).formatted(.number.precision(.fractionLength(digits)).grouping(.never)) + name
    }
}
