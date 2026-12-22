import MapleModels
import SwiftUI

/// HEXA 코어와 HEXA 스탯 현황.
struct HexaView: View {
    let matrix: HexaMatrix?
    let stat: HexaMatrixStat?
    let isLoading: Bool

    private static let typeOrder = ["스킬 코어", "마스터리 코어", "강화 코어", "공용 코어"]

    var body: some View {
        let hasCores = matrix.map { !$0.cores.isEmpty } ?? false
        let hasStats = stat.map { !$0.activeCores.isEmpty || !$0.presetCores.isEmpty } ?? false

        if hasCores || hasStats {
            ScrollView {
                VStack(alignment: .leading, spacing: 24) {
                    if let stat, !stat.activeCores.isEmpty {
                        statSection("적용 중인 HEXA 스탯", cores: stat.activeCores)
                    }
                    if let matrix, !matrix.cores.isEmpty {
                        ForEach(grouped(matrix.cores), id: \.title) { group in
                            coreSection(group.title, cores: group.cores)
                        }
                    }
                    if let stat, !stat.presetCores.isEmpty {
                        statSection("프리셋 HEXA 스탯", cores: stat.presetCores)
                    }
                }
                .padding(20)
            }
        } else if isLoading {
            ProgressView()
        } else {
            ContentUnavailableView(
                matrix == nil && stat == nil ? "아직 불러온 HEXA 정보가 없습니다" : "활성화된 HEXA 코어가 없습니다",
                systemImage: "cube"
            )
        }
    }

    private func grouped(_ cores: [HexaCore]) -> [(title: String, cores: [HexaCore])] {
        let known = Self.typeOrder.compactMap { type -> (String, [HexaCore])? in
            let items = cores.filter { $0.type == type }
            return items.isEmpty ? nil : (type, items)
        }
        let others = cores.filter { !Self.typeOrder.contains($0.type) }
        return others.isEmpty ? known : known + [("기타", others)]
    }

    private func coreSection(_ title: String, cores: [HexaCore]) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(title).fontWeight(.semibold)
                Spacer()
                Text("\(cores.count)개").monospacedDigit().foregroundStyle(.secondary)
            }
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 12)], spacing: 12) {
                ForEach(cores) { core in
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Text(core.name).fontWeight(.medium).lineLimit(1)
                            Spacer()
                            Text("Lv. \(core.level)")
                                .monospacedDigit()
                                .foregroundStyle(core.level >= 30 ? Theme.star : .secondary)
                        }
                        ProgressView(value: min(Double(core.level) / 30.0, 1.0))
                            .tint(core.level >= 30 ? Theme.star : Theme.maple)
                    }
                    .panel(padding: 14)
                }
            }
        }
    }

    private func statSection(_ title: String, cores: [HexaStatCore]) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(title).fontWeight(.semibold)
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 260), spacing: 12)], spacing: 12) {
                ForEach(cores) { core in
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Text("슬롯 \(core.slotID)").fontWeight(.semibold)
                            Spacer()
                            if core.statGrade > 0 {
                                Text("등급 \(core.statGrade)").font(.caption).foregroundStyle(.secondary)
                            }
                        }
                        Divider()
                        ValueRow(label: "메인 · \(core.mainStatName)", value: "Lv. \(core.mainStatLevel)")
                        if !core.subStatName1.isEmpty {
                            ValueRow(label: "부가 · \(core.subStatName1)", value: "Lv. \(core.subStatLevel1)")
                        }
                        if !core.subStatName2.isEmpty {
                            ValueRow(label: "부가 · \(core.subStatName2)", value: "Lv. \(core.subStatLevel2)")
                        }
                    }
                    .panel(padding: 14)
                }
            }
        }
    }
}
