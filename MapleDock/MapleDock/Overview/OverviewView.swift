import MapleDockCore
import SwiftUI

struct OverviewView: View {
    let basic: CharacterBasic?
    let stat: CharacterStat?
    let emptyText: String

    var body: some View {
        if let basic, let stat {
            ScrollView {
                VStack(alignment: .leading, spacing: 24) {
                    CharacterHeader(basic: basic, combatPower: stat.combatPower)
                    StatSheet(stat: stat)
                }
                .padding(.horizontal, 20)
                .padding(.vertical, 20)
            }
        } else {
            ContentUnavailableView(emptyText, systemImage: "person.crop.rectangle")
        }
    }
}

private struct CharacterHeader: View {
    let basic: CharacterBasic
    let combatPower: Int?

    var body: some View {
        // 창이 좁으면 직업 그림을 빼서 전투력이 잘리지 않게 한다.
        ViewThatFits(in: .horizontal) {
            HStack(alignment: .bottom, spacing: 28) {
                character
                Spacer(minLength: 0)
                jobImage
            }
            character
        }
    }

    private var character: some View {
        HStack(alignment: .bottom, spacing: 28) {
            AsyncImage(url: basic.imageURL) { image in
                image.resizable().interpolation(.none).scaledToFit()
            } placeholder: {
                Color.clear
            }
            // 원본은 캐릭터 둘레의 여백이 넓어 키운 뒤 잘라 낸다.
            .frame(width: 440, height: 440)
            .offset(y: -44)
            .frame(width: 232, height: 208)
            .clipped()
            VStack(alignment: .leading, spacing: 4) {
                Text(basic.name).font(.title.weight(.semibold))
                HStack(spacing: 6) {
                    WorldIcon(world: basic.world)
                    Text(affiliation).foregroundStyle(.secondary)
                }
                Text("전투력").foregroundStyle(.secondary).padding(.top, 28)
                Text(combatPower?.koreanGrouped ?? "-")
                    .font(.system(size: 48, weight: .semibold))
                    .monospacedDigit()
                    .textSelection(.enabled)
            }
            .padding(.bottom, 20)
        }
    }

    @ViewBuilder private var jobImage: some View {
        if let url = MapleImage.job(basic.job) {
            AsyncImage(url: url) { $0.resizable().scaledToFit() } placeholder: { Color.clear }
                .frame(width: 238, height: 208)
                .accessibilityHidden(true)
        }
    }

    private var affiliation: String {
        [basic.world, basic.job, basic.guild.map { "\($0) 길드" }].compactMap(\.self).joined(separator: " · ")
    }
}

/// 게임의 스탯창처럼 한 장에 모은 스탯.
private struct StatSheet: View {
    let stat: CharacterStat

    var body: some View {
        HStack(alignment: .top, spacing: 20) {
            ForEach(Array(StatGroup.columns.enumerated()), id: \.offset) { index, groups in
                if index > 0 { Divider() }
                VStack(alignment: .leading, spacing: 24) {
                    ForEach(groups) { group in
                        VStack(alignment: .leading, spacing: 10) {
                            Text(group.title).fontWeight(.semibold)
                            ForEach(group.lines, id: \.name) {
                                ValueRow(label: $0.label, value: $0.text(from: stat))
                            }
                        }
                    }
                }
                .frame(maxWidth: .infinity)
            }
        }
        .fixedSize(horizontal: false, vertical: true)
        .panel()
    }
}
