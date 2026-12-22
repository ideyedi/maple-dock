import MapleDockCore
import SwiftUI

struct ItemDetail: View {
    let slot: String?
    let preset: Int
    let activePreset: Int?
    let presets: [[EquippedItem]]

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                if let item = item(inPreset: preset) {
                    header(item)
                    OptionTable(item: item)
                    if let potential = item.potential { PotentialPanel(title: "잠재능력", potential: potential) }
                    if let potential = item.additionalPotential { PotentialPanel(title: "에디셔널 잠재능력", potential: potential) }
                    if let soul = item.soulName { SoulPanel(name: soul, option: item.soulOption) }
                } else {
                    Text(slot.map { "\($0) 자리가 비어 있습니다." } ?? "장비를 고르면 옵션이 나옵니다.")
                        .foregroundStyle(.secondary)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .panel()
                }
                comparison
            }
            .padding(.vertical, 20)
        }
    }

    private func item(inPreset number: Int) -> EquippedItem? {
        guard presets.indices.contains(number - 1) else { return nil }
        return presets[number - 1].first { $0.slot == slot }
    }

    private func header(_ item: EquippedItem) -> some View {
        HStack(alignment: .top, spacing: 14) {
            ItemIcon(item: item).frame(width: 52, height: 52)
            VStack(alignment: .leading, spacing: 4) {
                Text(item.name).font(.title3.weight(.semibold))
                Text(summary(item)).foregroundStyle(.secondary)
                if let expiry = item.expiry { Text(text(expiry)).foregroundStyle(.secondary) }
            }
            Spacer(minLength: 0)
        }
        .panel()
    }

    private func summary(_ item: EquippedItem) -> String {
        var parts = [item.part]
        if item.starforce > 0 { parts.append("스타포스 \(item.starforce)성") }
        if item.scrollUpgrades > 0 || item.scrollUpgradesLeft > 0 {
            parts.append("주문서 \(item.scrollUpgrades)회(남음 \(item.scrollUpgradesLeft))")
        }
        return parts.joined(separator: " · ")
    }

    private func text(_ expiry: EquippedItem.Expiry) -> String {
        switch expiry {
        case .expired: "기간 만료"
        case .at(let date): date.formatted(.dateTime.year().month().day().hour().minute()) + "까지"
        }
    }

    private var comparison: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("프리셋 비교").fontWeight(.semibold)
            ForEach(1...3, id: \.self) { number in
                let item = item(inPreset: number)
                HStack(spacing: 10) {
                    Text(number == activePreset ? "\(number) 적용 중" : "\(number)")
                        .foregroundStyle(.secondary)
                        .frame(width: 64, alignment: .leading)
                    Text(item?.name ?? "비어 있음").lineLimit(1)
                    Spacer()
                    if let item {
                        if item.starforce > 0 { Text("★\(item.starforce)").monospacedDigit() }
                        if let grade = item.potential?.grade { Text(grade).foregroundStyle(Theme.grade(grade)) }
                    }
                }
            }
        }
        .panel()
    }
}

/// 옵션마다 총합과 그 내역. 0 인 항목은 보이지 않는다.
private struct OptionTable: View {
    let item: EquippedItem

    private static let labels: [(key: ItemOptions.Key, label: String, unit: String)] = [
        (.str, "STR", ""), (.dex, "DEX", ""), (.int, "INT", ""), (.luk, "LUK", ""),
        (.allStat, "올스탯", "%"), (.maxHP, "최대 HP", ""), (.maxMP, "최대 MP", ""),
        (.maxHPRate, "최대 HP", "%"), (.maxMPRate, "최대 MP", "%"),
        (.attackPower, "공격력", ""), (.magicPower, "마력", ""), (.armor, "방어력", ""),
        (.speed, "이동속도", ""), (.jump, "점프력", ""),
        (.bossDamage, "보스 데미지", "%"), (.ignoreArmor, "방어율 무시", "%"), (.damage, "데미지", "%"),
    ]

    var body: some View {
        let rows = Self.labels.filter { item.total[$0.key] != 0 }
        if !rows.isEmpty {
            Grid(alignment: .trailing, horizontalSpacing: 16, verticalSpacing: 8) {
                GridRow {
                    Text("옵션").gridColumnAlignment(.leading)
                    ForEach(["총합", "기본", "추가", "주문서", "스타포스"], id: \.self) { Text($0) }
                }
                .foregroundStyle(.secondary)
                Divider()
                ForEach(rows, id: \.label) { row in
                    GridRow {
                        Text(row.label)
                        Text("+\(item.total[row.key])\(row.unit)").fontWeight(.medium)
                        ForEach(Array([item.base, item.additional, item.scroll, item.starforceBonus].enumerated()), id: \.offset) {
                            let value = $0.element[row.key]
                            Text(value == 0 ? "" : "\(value)\(row.unit)").foregroundStyle(.secondary)
                        }
                    }
                }
            }
            .monospacedDigit()
            .frame(maxWidth: .infinity, alignment: .leading)
            .panel()
        }
    }
}

private struct PotentialPanel: View {
    let title: String
    let potential: EquippedItem.Potential

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text(title).fontWeight(.semibold)
                Spacer()
                Text(potential.grade).foregroundStyle(Theme.grade(potential.grade))
            }
            ForEach(Array(potential.lines.enumerated()), id: \.offset) { Text($0.element) }
        }
        .panel()
    }
}

private struct SoulPanel: View {
    let name: String
    let option: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("소울").fontWeight(.semibold)
            Text(name)
            if let option { Text(option).foregroundStyle(.secondary) }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .panel()
    }
}
