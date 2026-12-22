import Charts
import MapleDockCore
import SwiftUI

/// 하루에 오른 레벨을 막대로, 7일 평균을 선으로 보인다.
struct DailyGrowthChart: View {
    let growth: [DailyGrowth]
    /// 위의 차트와 날짜가 맞도록 같은 기간을 쓴다.
    let days: [GameDate]
    @State private var selection: Date?

    var body: some View {
        let chosen = growth.nearest(to: selection, by: \.date)
        let averages = growth.filter { $0.weeklyAverage != nil }
        ChartPanel(title: "하루 성장", height: 150, detail: detail(chosen ?? growth.last)) {
            Chart {
                ForEach(growth) { day in
                    BarMark(x: .value("날짜", day.date.start), y: .value("오른 레벨", day.levels), width: barWidth)
                        .foregroundStyle(by: .value("종류", "하루"))
                }
                ForEach(averages) { day in
                    LineMark(x: .value("날짜", day.date.start), y: .value("오른 레벨", day.weeklyAverage ?? 0))
                        .foregroundStyle(by: .value("종류", "7일 평균"))
                        .lineStyle(StrokeStyle(lineWidth: 2))
                }
                if let chosen { SelectionRule(date: chosen.date) }
            }
            .chartForegroundStyleScale(["하루": Theme.chartLine.opacity(0.7), "7일 평균": Theme.maple])
            .chartLegend(averages.count > 1 ? .visible : .hidden)
            .chartYAxis {
                AxisMarks { value in
                    AxisGridLine().foregroundStyle(Theme.line)
                    AxisValueLabel { if let number = value.as(Double.self) { AxisText(number.formatted()) } }
                }
            }
            .historyAxis(growth.map(\.date.start), span: days.map(\.start), selection: $selection)
        }
    }

    private var barWidth: MarkDimension { .fixed(growth.count > 180 ? 1 : growth.count > 45 ? 4 : 10) }

    private func detail(_ day: DailyGrowth?) -> (String, String)? {
        guard let day else { return nil }
        let average = day.weeklyAverage.map { " · 7일 평균 \(text($0))" } ?? ""
        return ("\(text(day.levels)) 레벨", day.date.shortText + average)
    }

    private func text(_ levels: Double) -> String {
        levels.formatted(.number.precision(.fractionLength(2)).sign(strategy: .always(includingZero: false)))
    }
}
