import MapleModels
import SwiftUI

struct SkillGroup: Identifiable {
    let title: String
    let shortTitle: String
    let skills: [Skill]

    var id: String { title }

    static func labels(forGradeKey gradeKey: String) -> (title: String, shortTitle: String) {
        switch gradeKey {
        case "6": ("6차 스킬", "6차")
        case "5": ("5차 스킬", "5차")
        case "hyperactive": ("하이퍼 액티브", "하이퍼A")
        case "hyperpassive": ("하이퍼 패시브", "하이퍼P")
        case "4": ("4차 스킬", "4차")
        case "3": ("3차 스킬", "3차")
        case "2": ("2차 스킬", "2차")
        case "1": ("1차 스킬", "1차")
        case "0": ("0차 스킬", "0차")
        default: ("\(gradeKey)차 스킬", "\(gradeKey)차")
        }
    }
}

/// 차수마다 스킬 아이콘과 이름을 늘어놓고, 검색·차수 필터와 함께 고른 스킬의 효과를 옆에 보인다.
struct SkillsView: View {
    let groups: [SkillGroup]?
    let isLoading: Bool
    @State private var chosen: Skill?
    @State private var query = ""
    @State private var selectedGroup: String?

    var body: some View {
        if let groups, !groups.isEmpty {
            let visibleGroups = filteredGroups(in: groups)
            let activeSkill = resolvedSelection(in: visibleGroups)
            VStack(alignment: .leading, spacing: 12) {
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: 10) {
                        searchField
                        HStack(spacing: 6) { filterChips(groups) }
                    }
                    VStack(alignment: .leading, spacing: 8) {
                        searchField
                        LazyVGrid(columns: [GridItem(.adaptive(minimum: 60), spacing: 6, alignment: .leading)], alignment: .leading, spacing: 6) {
                            filterChips(groups)
                        }
                    }
                }
                .padding(.top, 16)

                if visibleGroups.isEmpty {
                    ContentUnavailableView("조건에 맞는 스킬이 없습니다", systemImage: "magnifyingglass")
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                } else {
                    ListDetailLayout(listWidth: 6 * SkillCell.width + 5 * 8) {
                        ScrollView {
                            VStack(alignment: .leading, spacing: 24) {
                                ForEach(visibleGroups) { group in
                                    VStack(alignment: .leading, spacing: 10) {
                                        HStack(spacing: 6) {
                                            Text(group.title).fontWeight(.semibold)
                                            Text("\(group.skills.count)개")
                                                .font(.caption)
                                                .monospacedDigit()
                                                .foregroundStyle(.secondary)
                                        }
                                        grid(group.skills, activeSkill: activeSkill)
                                    }
                                }
                            }
                            .padding(.top, 4)
                            .padding(.bottom, 20)
                            .frame(maxWidth: .infinity, alignment: .leading)
                        }
                    } detail: {
                        ScrollView {
                            if let activeSkill {
                                SkillDetail(skill: activeSkill)
                                    .padding(.top, 4)
                                    .padding(.bottom, 20)
                            }
                        }
                    }
                }
            }
            .padding(.horizontal, 20)
        } else if isLoading {
            ProgressView()
        } else {
            ContentUnavailableView(groups == nil ? "아직 불러온 스킬이 없습니다" : "배운 스킬이 없습니다", systemImage: "sparkle")
        }
    }

    private var searchField: some View {
        HStack(spacing: 6) {
            Image(systemName: "magnifyingglass")
                .foregroundStyle(.secondary)
            TextField("스킬 이름·효과 검색", text: $query)
                .textFieldStyle(.plain)
            if !query.isEmpty {
                Button {
                    query = ""
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 6)
        .frame(width: 240)
        .background(Theme.surface, in: .rect(cornerRadius: 8))
        .overlay { RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line) }
    }

    @ViewBuilder private func filterChips(_ groups: [SkillGroup]) -> some View {
        filterChip(title: "전체", isSelected: selectedGroup == nil) { selectedGroup = nil }
        ForEach(groups) { group in
            filterChip(title: group.shortTitle, isSelected: selectedGroup == group.id) {
                selectedGroup = group.id
            }
        }
    }

    private func filterChip(title: String, isSelected: Bool, action: @escaping () -> Void) -> some View {
        Button(title, action: action)
            .buttonStyle(.bordered)
            .controlSize(.small)
            .tint(isSelected ? Theme.maple : .secondary)
    }

    private func filteredGroups(in groups: [SkillGroup]) -> [SkillGroup] {
        let trimmed = query.trimmingCharacters(in: .whitespacesAndNewlines)
        return groups.compactMap { group in
            if let selectedGroup, group.id != selectedGroup { return nil }
            let matched = trimmed.isEmpty ? group.skills : group.skills.filter { matches($0, query: trimmed) }
            guard !matched.isEmpty else { return nil }
            return SkillGroup(title: group.title, shortTitle: group.shortTitle, skills: matched)
        }
    }

    private func matches(_ skill: Skill, query: String) -> Bool {
        if skill.name.localizedCaseInsensitiveContains(query) { return true }
        if let effect = skill.effect, effect.localizedCaseInsensitiveContains(query) { return true }
        if let summary = skill.summary, summary.localizedCaseInsensitiveContains(query) { return true }
        return false
    }

    private func resolvedSelection(in visibleGroups: [SkillGroup]) -> Skill? {
        if let chosen, visibleGroups.contains(where: { $0.skills.contains(chosen) }) {
            return chosen
        }
        return visibleGroups.first?.skills.first
    }

    private func grid(_ skills: [Skill], activeSkill: Skill?) -> some View {
        LazyVGrid(columns: [GridItem(.adaptive(minimum: SkillCell.width, maximum: SkillCell.width), spacing: 8)], alignment: .leading, spacing: 8) {
            ForEach(Array(skills.enumerated()), id: \.offset) { _, skill in
                SkillCell(skill: skill, isSelected: skill == activeSkill) { chosen = skill }
            }
        }
    }
}

private struct SkillCell: View {
    static let width: CGFloat = 76
    static let height: CGFloat = 70

    let skill: Skill
    let isSelected: Bool
    let select: () -> Void

    var body: some View {
        Button(action: select) {
            VStack(spacing: 4) {
                ZStack(alignment: .bottomTrailing) {
                    SkillIcon(skill: skill)
                        .frame(width: 32, height: 32)
                        .frame(maxWidth: .infinity)
                    Text("\(skill.level)")
                        .font(.system(size: 9, weight: .semibold))
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                        .padding(.horizontal, 3)
                        .padding(.vertical, 1)
                        .background(Theme.background.opacity(0.9), in: .rect(cornerRadius: 4))
                }
                Text(skill.name)
                    .font(.caption2)
                    .foregroundStyle(isSelected ? .primary : .secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 4)
            .padding(.vertical, 6)
            .frame(width: Self.width, height: Self.height)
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
