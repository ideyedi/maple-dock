import MapleModels
import SwiftUI

/// 아케인심볼과 어센틱심볼 현황.
struct SymbolsView: View {
    let equipment: SymbolEquipment?
    let isLoading: Bool

    var body: some View {
        if let equipment, !equipment.symbols.isEmpty {
            ScrollView {
                VStack(alignment: .leading, spacing: 24) {
                    section("어센틱심볼", symbols: equipment.symbols.filter(\.isAuthentic))
                    section("아케인심볼", symbols: equipment.symbols.filter { !$0.isAuthentic })
                }
                .padding(20)
            }
        } else if isLoading {
            ProgressView()
        } else {
            ContentUnavailableView(
                equipment == nil ? "아직 불러온 심볼이 없습니다" : "장착한 심볼이 없습니다",
                systemImage: "hexagon"
            )
        }
    }

    @ViewBuilder private func section(_ title: String, symbols: [EquippedSymbol]) -> some View {
        if !symbols.isEmpty {
            let totalForce = symbols.reduce(0) { $0 + $1.force }
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    Text(title).fontWeight(.semibold)
                    Spacer()
                    Text("포스 +\(totalForce)").monospacedDigit().foregroundStyle(.secondary)
                }
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 12)], spacing: 12) {
                    ForEach(symbols) { symbol in SymbolCard(symbol: symbol) }
                }
            }
        }
    }
}

private struct SymbolCard: View {
    let symbol: EquippedSymbol

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 12) {
                AsyncImage(url: symbol.iconURL) { phase in
                    if let image = phase.image {
                        image.resizable().interpolation(.none).scaledToFit()
                    } else {
                        Image(systemName: "hexagon").foregroundStyle(.secondary)
                    }
                }
                .frame(width: 40, height: 40)
                .padding(6)
                .background(Theme.background, in: .rect(cornerRadius: 8))
                .overlay { RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line) }

                VStack(alignment: .leading, spacing: 3) {
                    Text(symbol.name.replacingOccurrences(of: "아케인심볼 : ", with: "").replacingOccurrences(of: "어센틱심볼 : ", with: ""))
                        .fontWeight(.semibold)
                        .lineLimit(1)
                    Text("Lv. \(symbol.level) · 포스 +\(symbol.force)")
                        .font(.callout)
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                }
            }

            if !statText.isEmpty {
                Text(statText)
                    .font(.caption)
                    .monospacedDigit()
                    .foregroundStyle(.secondary)
                    .lineLimit(2)
            }

            VStack(alignment: .leading, spacing: 4) {
                ProgressView(value: symbol.progress)
                    .tint(Theme.maple)
                HStack {
                    Text(symbol.requireGrowthCount > 0 ? "성장 \(symbol.growthCount) / \(symbol.requireGrowthCount)" : "최대 레벨")
                        .font(.caption2)
                        .monospacedDigit()
                        .foregroundStyle(.tertiary)
                    Spacer()
                    if symbol.requireGrowthCount > 0 {
                        Text("\(Int((symbol.progress * 100).rounded()))%")
                            .font(.caption2)
                            .monospacedDigit()
                            .foregroundStyle(.secondary)
                    }
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .panel(padding: 14)
    }

    private var statText: String {
        var parts: [String] = []
        if symbol.str > 0 { parts.append("STR +\(symbol.str)") }
        if symbol.dex > 0 { parts.append("DEX +\(symbol.dex)") }
        if symbol.int > 0 { parts.append("INT +\(symbol.int)") }
        if symbol.luk > 0 { parts.append("LUK +\(symbol.luk)") }
        if symbol.hp > 0 { parts.append("HP +\(symbol.hp)") }
        if symbol.dropRate > 0 { parts.append("드롭 +\(symbol.dropRate)%") }
        if symbol.mesoRate > 0 { parts.append("메소 +\(symbol.mesoRate)%") }
        if symbol.expRate > 0 { parts.append("경험치 +\(symbol.expRate)%") }
        return parts.joined(separator: " · ")
    }
}
