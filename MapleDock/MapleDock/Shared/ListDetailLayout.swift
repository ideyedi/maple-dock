import SwiftUI

/// 목록 옆에 상세를 둔다. 상세가 들어갈 폭이 남지 않으면 상세를 아래 절반으로 내린다.
struct ListDetailLayout<List: View, Detail: View>: View {
    let listWidth: CGFloat
    @ViewBuilder let list: List
    @ViewBuilder let detail: Detail

    private static var spacing: CGFloat { 16 }
    private static var minimumDetailWidth: CGFloat { 240 }

    var body: some View {
        GeometryReader { geometry in
            let isStacked = geometry.size.width < listWidth + Self.spacing + Self.minimumDetailWidth
            // 폭이 바뀌어도 스크롤 자리와 고른 것이 남게 배치만 갈아 끼운다.
            let layout = isStacked
                ? AnyLayout(VStackLayout(spacing: 0))
                : AnyLayout(HStackLayout(alignment: .top, spacing: Self.spacing))
            layout {
                list
                    .frame(minWidth: isStacked ? nil : listWidth, maxWidth: isStacked ? .infinity : listWidth, maxHeight: .infinity)
                detail
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }
}
