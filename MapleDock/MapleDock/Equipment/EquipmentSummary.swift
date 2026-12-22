import MapleModels
import SwiftUI

/// 보고 있는 프리셋의 스타포스 구간과 잠재능력 등급을 센 표.
struct EquipmentSummary: View {
    let statistics: EquipmentStatistics

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Text("스타포스").fontWeight(.semibold)
                    Spacer()
                    Text("합계 \(statistics.totalStarforce)").foregroundStyle(.secondary)
                }
                let most = max(statistics.starforce.map(\.count).max() ?? 0, 1)
                ForEach(statistics.starforce) { StarforceRow(count: $0, most: most) }
            }
            Divider()
            Grid(alignment: .trailing, horizontalSpacing: 24, verticalSpacing: 8) {
                GridRow {
                    Text("잠재능력 등급").fontWeight(.semibold)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    Text("잠재").foregroundStyle(.secondary)
                    Text("에디셔널").foregroundStyle(.secondary)
                }
                ForEach(statistics.grades) { grade in
                    GridRow {
                        Text(grade.name).foregroundStyle(Theme.grade(grade.name)).gridColumnAlignment(.leading)
                        CountText(grade.potential)
                        CountText(grade.additionalPotential)
                    }
                }
            }
            if !statistics.optionTotals.isEmpty {
                Divider()
                VStack(alignment: .leading, spacing: 8) {
                    Text("주요 옵션 합계").fontWeight(.semibold)
                    LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())], spacing: 6) {
                        ForEach(statistics.optionTotals) { option in
                            HStack(spacing: 4) {
                                Text(option.label).foregroundStyle(.secondary).lineLimit(1)
                                Spacer(minLength: 4)
                                Text("+\(option.value)\(option.unit)")
                                if option.delta != 0 {
                                    Text("(\(option.delta > 0 ? "+" : "")\(option.delta)\(option.unit))")
                                        .font(.caption)
                                        .foregroundStyle(option.delta > 0 ? Theme.maple : .secondary)
                                }
                            }
                            .font(.callout)
                        }
                    }
                }
            }
        }
        .monospacedDigit()
        .panel(padding: 16)
    }
}

private struct StarforceRow: View {
    let count: EquipmentStatistics.Count
    let most: Int

    var body: some View {
        HStack(spacing: 12) {
            Text(count.label).foregroundStyle(.secondary).frame(width: 72, alignment: .leading)
            GeometryReader { geometry in
                RoundedRectangle(cornerRadius: 2)
                    .fill(Theme.star)
                    .frame(width: geometry.size.width * CGFloat(count.count) / CGFloat(most))
            }
            .frame(height: 6)
            CountText(count.count).frame(width: 28, alignment: .trailing)
        }
    }
}

/// 0 은 눈에 덜 띄게 보인다.
private struct CountText: View {
    let count: Int

    init(_ count: Int) { self.count = count }

    var body: some View {
        Text("\(count)").foregroundStyle(count == 0 ? .tertiary : .primary)
    }
}
