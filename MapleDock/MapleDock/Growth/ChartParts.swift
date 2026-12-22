import Charts
import MapleDockCore
import SwiftUI

struct ChartPanel<Content: View>: View {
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
struct AxisText: View {
    let text: String

    init(_ text: String) { self.text = text }

    var body: some View {
        Text(text).monospacedDigit().frame(width: 56, alignment: .leading)
    }
}

struct SelectionRule: ChartContent {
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

func chartPointSize(_ count: Int) -> CGFloat { count > 120 ? 12 : count > 31 ? 28 : 50 }

extension View {
    /// `span` 을 주면 그 날짜들이 차지하는 폭에 맞춘다.
    ///
    /// 날짜 축은 기기의 시간대와 상관없이 한국 날짜로 보인다.
    func historyAxis(_ dates: [Date], span: [Date]? = nil, selection: Binding<Date?>) -> some View {
        chartXAxis {
            // 며칠뿐일 때 자동 눈금은 시간 단위로 나뉘어 같은 날짜가 되풀이된다.
            if dates.count <= 7 {
                AxisMarks(values: dates) { dateMark($0) }
            } else {
                AxisMarks { dateMark($0) }
            }
        }
        .chartXScale(domain: .automatic(dataType: Date.self) { $0 = span ?? dates }, range: .plotDimension(padding: 28))
        .chartXSelection(value: selection)
        .environment(\.calendar, GameDate.calendar)
        .environment(\.timeZone, GameDate.calendar.timeZone)
    }
}

extension Collection {
    /// 차트에서 가리킨 때에 가장 가까운 날.
    func nearest(to date: Date?, by day: (Element) -> GameDate) -> Element? {
        guard let date else { return nil }
        return self.min { abs(day($0).start.timeIntervalSince(date)) < abs(day($1).start.timeIntervalSince(date)) }
    }
}
