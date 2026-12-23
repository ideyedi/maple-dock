import AppKit
import MapleModels
import SwiftUI

struct OverviewView: View {
    let basic: CharacterBasic?
    let stat: CharacterStat?
    let emptyText: String
    var diagnostics: [DiagnosticItem] = []
    var summaryText: String?

    var body: some View {
        if let basic, let stat {
            ScrollView {
                VStack(alignment: .leading, spacing: 24) {
                    CharacterHeader(basic: basic, combatPower: stat.combatPower, summaryText: summaryText)
                    StatSheet(stat: stat)
                    if !diagnostics.isEmpty {
                        DiagnosticsPanel(items: diagnostics)
                    }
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
    let summaryText: String?
    @State private var copied = false

    var body: some View {
        // 창이 좁으면 직업 그림을 빼고, 그래도 좁으면 캐릭터 그림 아래에 적어 전투력이 줄바꿈되지 않게 한다.
        ViewThatFits(in: .horizontal) {
            HStack(alignment: .bottom, spacing: 28) {
                characterImage
                profile
                Spacer(minLength: 0)
                jobImage
            }
            HStack(alignment: .bottom, spacing: 28) {
                characterImage
                profile
            }
            VStack(alignment: .leading, spacing: 0) {
                characterImage
                profile
            }
        }
    }

    private var characterImage: some View {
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
    }

    private var profile: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(basic.name).font(.title.weight(.semibold))
            HStack(spacing: 6) {
                WorldIcon(world: basic.world)
                Text(affiliation).foregroundStyle(.secondary)
            }
            Text("전투력").foregroundStyle(.secondary).padding(.top, 24)
            Text(combatPower?.koreanGrouped ?? "-")
                .font(.system(size: 48, weight: .semibold))
                .monospacedDigit()
                .lineLimit(1)
                .minimumScaleFactor(0.5)
                .textSelection(.enabled)
            if let summaryText {
                Button {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(summaryText, forType: .string)
                    copied = true
                    Task {
                        try? await Task.sleep(for: .seconds(1.5))
                        copied = false
                    }
                } label: {
                    Label(copied ? "요약 복사됨" : "요약 복사", systemImage: copied ? "checkmark" : "doc.on.doc")
                        .font(.caption)
                }
                .buttonStyle(.bordered)
                .controlSize(.small)
                .tint(copied ? Theme.maple : .secondary)
                .padding(.top, 4)
            }
        }
        .padding(.bottom, 20)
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

/// 이미 불러온 정보로 바로 보여 주는 캐릭터 점검 카드.
private struct DiagnosticsPanel: View {
    let items: [DiagnosticItem]

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("캐릭터 점검").fontWeight(.semibold)
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 10)], spacing: 10) {
                ForEach(items) { item in
                    HStack(alignment: .top, spacing: 8) {
                        Image(systemName: icon(for: item.severity))
                            .foregroundStyle(color(for: item.severity))
                            .padding(.top, 2)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(item.title).fontWeight(.medium)
                            Text(item.detail).font(.caption).foregroundStyle(.secondary).lineLimit(2)
                        }
                        Spacer(minLength: 0)
                    }
                    .padding(10)
                    .background(Theme.background, in: .rect(cornerRadius: 8))
                }
            }
        }
        .panel()
    }

    private func icon(for severity: DiagnosticItem.Severity) -> String {
        switch severity {
        case .warning: "exclamationmark.triangle.fill"
        case .info: "info.circle.fill"
        case .ok: "checkmark.circle.fill"
        }
    }

    private func color(for severity: DiagnosticItem.Severity) -> Color {
        switch severity {
        case .warning: Theme.maple
        case .info: .secondary
        case .ok: Color(red: 0.42, green: 0.80, blue: 0.36)
        }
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
