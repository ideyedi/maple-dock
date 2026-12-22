import MapleDockCore
import SwiftUI

/// 게임 화면처럼 창 맨 아래를 가로지르는 경험치 바.
struct ExperienceBar: View {
    let basic: CharacterBasic

    var body: some View {
        HStack(spacing: 12) {
            Text("Lv. \(basic.level)").fontWeight(.semibold)
            GeometryReader { proxy in
                ZStack(alignment: .leading) {
                    Rectangle().fill(Theme.raised)
                    Rectangle().fill(Theme.maple).frame(width: proxy.size.width * fraction)
                    ForEach(1..<10) { tenth in
                        Rectangle()
                            .fill(Theme.background)
                            .frame(width: 1)
                            .offset(x: proxy.size.width * CGFloat(tenth) / 10)
                    }
                }
            }
            .frame(height: 8)
            .clipShape(.rect(cornerRadius: 2))
            Text("\(basic.experienceRate)%").foregroundStyle(.secondary)
        }
        .monospacedDigit()
        .padding(.horizontal, 20)
        .frame(height: 36)
        .background(Theme.background)
        .overlay(alignment: .top) { Rectangle().fill(Theme.line).frame(height: 1) }
        .help("경험치 \(basic.experience.koreanGrouped)")
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("레벨 \(basic.level), 경험치 \(basic.experienceRate)퍼센트")
    }

    private var fraction: Double { min(max((Double(basic.experienceRate) ?? 0) / 100, 0), 1) }
}
