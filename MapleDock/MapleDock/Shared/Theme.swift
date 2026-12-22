import SwiftUI

/// 바탕은 무채색으로 두고, 메이플 주황은 경험치 바와 선택처럼 눈이 가야 할 곳에만 쓴다.
/// 선택 배경처럼 흰 글자가 올라가는 자리는 대비를 맞춘 어두운 주황(AccentColor 에셋)을 쓴다.
enum Theme {
    static let background = Color(red: 0.078, green: 0.078, blue: 0.082)
    static let surface = Color(red: 0.106, green: 0.106, blue: 0.114)
    static let raised = Color(red: 0.153, green: 0.153, blue: 0.161)
    static let line = Color.white.opacity(0.09)

    /// 공식 웹 옥션과 홈페이지가 쓰는 주황(#F68600).
    static let maple = Color(red: 0.965, green: 0.525, blue: 0)
    static let star = Color(red: 0.98, green: 0.80, blue: 0.30)
    static let chartLine = Color(white: 0.5)

    /// 잠재능력 등급 색. 등급이 없으면 경계선과 같은 색.
    static func grade(_ name: String?) -> Color {
        switch name {
        case "레전드리": Color(red: 0.42, green: 0.80, blue: 0.36)
        case "유니크": Color(red: 0.93, green: 0.78, blue: 0.24)
        case "에픽": Color(red: 0.66, green: 0.49, blue: 0.94)
        case "레어": Color(red: 0.36, green: 0.70, blue: 0.92)
        default: line
        }
    }

    /// 프리셋 구분 색. 색각 이상에서도 갈리는 조합이고, 차트에서는 점의 모양도 함께 다르다.
    static func preset(_ name: String) -> Color {
        switch name {
        case "프리셋 1": Color(red: 0.851, green: 0.463, blue: 0)
        case "프리셋 2": Color(red: 0.224, green: 0.529, blue: 0.898)
        case "프리셋 3": Color(red: 0.098, green: 0.620, blue: 0.439)
        default: chartLine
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
    func panel(padding: CGFloat = 20) -> some View {
        self.padding(padding)
            .background(Theme.surface, in: .rect(cornerRadius: 12))
            .overlay { RoundedRectangle(cornerRadius: 12).strokeBorder(Theme.line) }
    }
}
