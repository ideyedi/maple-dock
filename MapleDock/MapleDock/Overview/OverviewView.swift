import MapleDockCore
import SwiftUI

struct OverviewView: View {
    let basic: CharacterBasic?
    let stat: CharacterStat?

    var body: some View {
        if let basic, let stat {
            ScrollView {
                HStack(alignment: .top, spacing: 16) {
                    ProfilePanel(basic: basic)
                        .frame(width: 240)
                    VStack(spacing: 16) {
                        CombatPowerPanel(stat: stat)
                        LazyVGrid(
                            columns: [GridItem(.adaptive(minimum: 260), spacing: 16, alignment: .top)],
                            spacing: 16
                        ) {
                            ForEach(StatGroup.all) { StatPanel(group: $0, stat: stat) }
                        }
                    }
                }
                .padding(20)
            }
        } else {
            ContentUnavailableView("아직 불러온 정보가 없습니다", systemImage: "person.crop.rectangle")
        }
    }
}

private struct ProfilePanel: View {
    let basic: CharacterBasic

    var body: some View {
        VStack(spacing: 14) {
            AsyncImage(url: basic.imageURL) { image in
                image.resizable().interpolation(.none).scaledToFit()
            } placeholder: {
                Color.clear
            }
            // 원본은 캐릭터 둘레의 여백이 넓어 키운 뒤 잘라 낸다.
            .frame(width: 360, height: 360)
            .offset(y: -28)
            .frame(width: 208, height: 170)
            .clipped()
            VStack(spacing: 4) {
                Text(basic.name).font(.title2.weight(.semibold))
                Text(basic.job).foregroundStyle(.secondary)
            }
            VStack(spacing: 6) {
                HStack {
                    Text("Lv. \(basic.level)").fontWeight(.medium)
                    Spacer()
                    Text("\(basic.experienceRate)%").foregroundStyle(.secondary)
                }
                .monospacedDigit()
                ProgressView(value: min(max(Double(basic.experienceRate) ?? 0, 0), 100), total: 100)
            }
            Divider()
            VStack(spacing: 8) {
                ValueRow(label: "월드", value: basic.world)
                ValueRow(label: "길드", value: basic.guild ?? "없음")
            }
        }
        .panel()
    }
}

private struct CombatPowerPanel: View {
    let stat: CharacterStat

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("전투력").foregroundStyle(.secondary)
            Text(stat.combatPower?.koreanGrouped ?? "-")
                .font(.system(size: 34, weight: .semibold))
                .monospacedDigit()
                .textSelection(.enabled)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .panel()
    }
}

private struct StatPanel: View {
    let group: StatGroup
    let stat: CharacterStat

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(group.title).fontWeight(.semibold)
            ForEach(group.lines, id: \.name) { line in
                ValueRow(label: line.label, value: line.text(from: stat))
            }
        }
        .panel()
    }
}
