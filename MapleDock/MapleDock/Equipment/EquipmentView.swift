import MapleModels
import SwiftUI

struct EquipmentView: View {
    let equipment: ItemEquipment?
    let emptyText: String

    var body: some View {
        if let equipment {
            EquipmentBoard(equipment: equipment)
        } else {
            ContentUnavailableView(emptyText, systemImage: "shield")
        }
    }
}

private struct EquipmentBoard: View {
    let equipment: ItemEquipment
    /// 고르지 않았으면 적용 중인 프리셋을 본다.
    @State private var chosenPreset: Int?
    @State private var slot: String? = "무기"

    var body: some View {
        HStack(alignment: .top, spacing: 16) {
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    presetPicker
                    grid
                    EquipmentSummary(statistics: EquipmentStatistics(
                        items: equipment.items(inPreset: preset),
                        comparingWith: equipment.activePreset.map { equipment.items(inPreset: $0) }
                    ))
                }
                .padding(.vertical, 20)
            }
            .frame(width: 5 * SlotCell.size + 4 * 8)
            ItemDetail(slot: slot, preset: preset, activePreset: equipment.activePreset, presets: equipment.presets)
                .frame(maxWidth: .infinity)
        }
        .padding(.horizontal, 20)
    }

    private var preset: Int { chosenPreset ?? equipment.activePreset ?? 1 }

    private var presetPicker: some View {
        VStack(alignment: .leading, spacing: 8) {
            Picker("프리셋", selection: Binding(get: { preset }, set: { chosenPreset = $0 })) {
                ForEach(1...3, id: \.self) { number in
                    Text(number == equipment.activePreset ? "프리셋 \(number) 적용 중" : "프리셋 \(number)").tag(number)
                }
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            Text(differenceText)
                .font(.callout)
                .foregroundStyle(.secondary)
        }
    }

    private var grid: some View {
        let items = equipment.items(inPreset: preset)
        let active = equipment.items(inPreset: equipment.activePreset ?? 1)
        return LazyVGrid(
            columns: Array(repeating: GridItem(.fixed(SlotCell.size), spacing: 8), count: EquipmentSlots.columns),
            spacing: 8
        ) {
            ForEach(Array(EquipmentSlots.arranged(for: items).enumerated()), id: \.offset) { _, name in
                if let name {
                    let item = items.first { $0.slot == name }
                    SlotCell(
                        name: name,
                        item: item,
                        isSelected: slot == name,
                        differs: item != active.first { $0.slot == name }
                    ) { slot = name }
                } else {
                    Color.clear.frame(height: SlotCell.size)
                }
            }
        }
    }

    private var differenceText: String {
        guard let active = equipment.activePreset, preset != active else { return "지금 적용 중인 장비입니다." }
        let count = equipment.differingSlots(preset, active).count
        return count == 0 ? "프리셋 \(active)과 같습니다." : "프리셋 \(active)과 다른 자리 \(count)곳을 점으로 표시했습니다."
    }
}

extension ItemEquipment {
    func items(inPreset number: Int) -> [EquippedItem] {
        presets.indices.contains(number - 1) ? presets[number - 1] : []
    }

    func differingSlots(_ a: Int, _ b: Int) -> Set<String> {
        let (left, right) = (items(inPreset: a), items(inPreset: b))
        return Set((left + right).map(\.slot)).filter { slot in
            left.first { $0.slot == slot } != right.first { $0.slot == slot }
        }
    }
}

private struct SlotCell: View {
    static let size: CGFloat = 76

    let name: String
    let item: EquippedItem?
    let isSelected: Bool
    let differs: Bool
    let select: () -> Void

    var body: some View {
        Button(action: select) {
            ZStack {
                RoundedRectangle(cornerRadius: 8)
                    .fill(isSelected ? Theme.raised : Theme.surface)
                if let item {
                    ItemIcon(item: item).frame(width: 44, height: 44)
                } else {
                    Text(name).font(.caption2).foregroundStyle(.tertiary).multilineTextAlignment(.center).padding(4)
                }
            }
            .frame(width: Self.size, height: Self.size)
            .overlay(alignment: .bottomTrailing) {
                if let item, item.starforce > 0 {
                    Text("★\(item.starforce)").font(.caption2).monospacedDigit().foregroundStyle(Theme.star).padding(5)
                }
            }
            .overlay(alignment: .topTrailing) {
                if differs { Circle().fill(Theme.maple).frame(width: 8, height: 8).padding(6) }
            }
            .overlay {
                RoundedRectangle(cornerRadius: 8)
                    .strokeBorder(isSelected ? Color.primary : Theme.grade(item?.potential?.grade), lineWidth: isSelected ? 1.5 : 1)
            }
        }
        .buttonStyle(.plain)
        .help(item.map { "\(name): \($0.name)" } ?? name)
        .accessibilityLabel(item.map { "\(name), \($0.name), 스타포스 \($0.starforce)" } ?? "\(name), 비어 있음")
    }
}

struct ItemIcon: View {
    let item: EquippedItem

    var body: some View {
        AsyncImage(url: item.iconURL) { phase in
            if let image = phase.image {
                image.resizable().interpolation(.none).scaledToFit()
            } else if phase.error != nil {
                // 아이콘을 못 받아도 무엇인지는 알 수 있게 부위 이름을 보인다.
                Text(item.part).font(.caption2).foregroundStyle(.secondary).multilineTextAlignment(.center)
            } else {
                Color.clear
            }
        }
    }
}
