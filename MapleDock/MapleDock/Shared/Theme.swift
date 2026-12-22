import SwiftUI

enum Theme {
    static let background = Color(red: 0.063, green: 0.071, blue: 0.086)
    static let surface = Color(red: 0.094, green: 0.106, blue: 0.129)
    static let raised = Color(red: 0.133, green: 0.149, blue: 0.180)
    static let line = Color.white.opacity(0.08)
    static let chartLine = Color(white: 0.62)

    /// 프리셋 구분 색. 색각 이상에서도 갈리는 조합으로 골랐고, 차트에서는 모양도 함께 다르다.
    static func preset(_ name: String) -> Color {
        switch name {
        case "프리셋 1": Color(red: 0.224, green: 0.529, blue: 0.898)
        case "프리셋 2": Color(red: 0.851, green: 0.349, blue: 0.149)
        case "프리셋 3": Color(red: 0.098, green: 0.620, blue: 0.439)
        default: chartLine
        }
    }

    /// 잠재능력 등급 색. 등급이 없으면 경계선과 같은 색.
    static func grade(_ name: String?) -> Color {
        switch name {
        case "레전드리": Color(red: 0.32, green: 0.78, blue: 0.42)
        case "유니크": Color(red: 0.95, green: 0.70, blue: 0.23)
        case "에픽": Color(red: 0.66, green: 0.49, blue: 0.94)
        case "레어": Color(red: 0.36, green: 0.62, blue: 0.95)
        default: line
        }
    }
}

/// 이름은 왼쪽, 값은 오른쪽 끝에 두는 한 줄.
struct ValueRow: View {
    let label: String
    let value: String

    var body: some View {
        HStack(alignment: .firstTextBaseline) {
            Text(label).foregroundStyle(.secondary)
            Spacer(minLength: 12)
            Text(value).monospacedDigit().textSelection(.enabled)
        }
    }
}

extension View {
    func panel(padding: CGFloat = 16) -> some View {
        self.padding(padding)
            .background(Theme.surface, in: .rect(cornerRadius: 10))
            .overlay { RoundedRectangle(cornerRadius: 10).strokeBorder(Theme.line) }
    }
}
