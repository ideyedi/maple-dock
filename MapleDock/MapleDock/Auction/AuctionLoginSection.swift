import SwiftUI

struct AuctionLoginSection: View {
    let session: AuctionSession
    @State private var isConfirming = false
    @State private var isCleared = false

    var body: some View {
        Section {
            LabeledContent("웹 옥션 로그인") {
                HStack {
                    if isCleared { Text("지웠습니다").foregroundStyle(.secondary) }
                    Button("옥션 로그인 지우기", role: .destructive) { isConfirming = true }
                }
            }
        }
        .confirmationDialog("웹 옥션 로그인을 지울까요?", isPresented: $isConfirming) {
            Button("지우기", role: .destructive) {
                Task {
                    await session.clearLogin()
                    isCleared = true
                }
            }
        } message: {
            Text("이 앱에 저장된 옥션 쿠키와 사이트 자료를 지우고 옥션을 처음 화면으로 되돌립니다.")
        }
    }
}
