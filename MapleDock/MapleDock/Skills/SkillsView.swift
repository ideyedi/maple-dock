import MapleDockCore
import SwiftUI

struct SkillGroup: Identifiable {
    let title: String
    let skills: [Skill]

    var id: String { title }
}

/// 차수마다 스킬 아이콘을 늘어놓고, 고른 스킬의 효과를 옆에 보인다.
struct SkillsView: View {
    let groups: [SkillGroup]?
    let isLoading: Bool
    @State private var chosen: Skill?

    var body: some View {
        if let groups, !groups.isEmpty {
            HStack(alignment: .top, spacing: 16) {
                ScrollView {
                    VStack(alignment: .leading, spacing: 24) {
                        ForEach(groups) { group in
                            VStack(alignment: .leading, spacing: 10) {
                                Text(group.title).fontWeight(.semibold)
                                grid(group.skills)
                            }
                        }
                    }
                    .padding(.vertical, 20)
                }
                .frame(width: 7 * SkillCell.size + 6 * 8)
                ScrollView {
                    SkillDetail(skill: chosen ?? groups[0].skills[0]).padding(.vertical, 20)
                }
                .frame(maxWidth: .infinity)
            }
            .padding(.horizontal, 20)
        } else if isLoading {
            ProgressView()
        } else {
            ContentUnavailableView(groups == nil ? "아직 불러온 스킬이 없습니다" : "배운 4차 이상 스킬이 없습니다", systemImage: "sparkle")
        }
    }

    private func grid(_ skills: [Skill]) -> some View {
        LazyVGrid(columns: Array(repeating: GridItem(.fixed(SkillCell.size), spacing: 8), count: 7), spacing: 8) {
            ForEach(Array(skills.enumerated()), id: \.offset) { _, skill in
                SkillCell(skill: skill, isSelected: skill == (chosen ?? groups?.first?.skills.first)) { chosen = skill }
            }
        }
    }
}

private struct SkillCell: View {
    static let size: CGFloat = 60

    let skill: Skill
    let isSelected: Bool
    let select: () -> Void

    var body: some View {
        Button(action: select) {
            SkillIcon(skill: skill)
                .frame(width: 32, height: 32)
                .padding(.bottom, 12)
                .frame(width: Self.size, height: Self.size)
                .overlay(alignment: .bottom) {
                    Text("\(skill.level)").font(.caption2).monospacedDigit().foregroundStyle(.secondary).padding(.bottom, 4)
                }
                .background(isSelected ? Theme.raised : Theme.surface, in: .rect(cornerRadius: 8))
                .overlay {
                    RoundedRectangle(cornerRadius: 8)
                        .strokeBorder(isSelected ? Color.primary : Theme.line, lineWidth: isSelected ? 1.5 : 1)
                }
        }
        .buttonStyle(.plain)
        .help(skill.name)
        .accessibilityLabel("\(skill.name), 레벨 \(skill.level)")
    }
}

private struct SkillIcon: View {
    let skill: Skill

    var body: some View {
        AsyncImage(url: skill.iconURL) { phase in
            if let image = phase.image {
                image.resizable().interpolation(.none).scaledToFit()
            } else if phase.error != nil {
                Text(skill.name.prefix(2)).font(.caption2).foregroundStyle(.secondary)
            } else {
                Color.clear
            }
        }
    }
}

private struct SkillDetail: View {
    let skill: Skill

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 16) {
                SkillIcon(skill: skill)
                    .frame(width: 48, height: 48)
                    .padding(8)
                    .background(Theme.background, in: .rect(cornerRadius: 8))
                    .overlay { RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line) }
                VStack(alignment: .leading, spacing: 4) {
                    Text(skill.name).font(.title3.weight(.semibold))
                    Text("Lv. \(skill.level)").monospacedDigit().foregroundStyle(.secondary)
                }
            }
            if let effect = skill.effect {
                Divider()
                Text(effect).textSelection(.enabled)
            }
            if let summary = skill.summary {
                Divider()
                Text(summary).foregroundStyle(.secondary).textSelection(.enabled)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .panel()
    }
}
