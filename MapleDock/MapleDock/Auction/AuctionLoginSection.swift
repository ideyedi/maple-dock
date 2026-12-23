import SwiftUI

struct AuctionLoginSection: View {
    @Bindable var session: AuctionSession
    @State private var isConfirming = false
    @State private var isCleared = false
    @State private var error: String?

    var body: some View {
        Section {
            Toggle("앱을 다시 켜도 로그인 유지", isOn: $session.keepsLogin)
            LabeledContent("웹 옥션 로그인") {
                HStack {
                    if isCleared { Text("지웠습니다").foregroundStyle(.secondary) }
                    Button("옥션 로그인 지우기", role: .destructive) { isConfirming = true }
                }
            }
            if let error = error ?? leftoverError {
                Text(error).foregroundStyle(.red)
            }
        } footer: {
            Text("로그인 정보(넥슨 쿠키)는 이 Mac의 로그인 키체인에만 저장합니다. 이 Mac의 같은 계정에서 실행되는 다른 프로그램도 읽을 수 있습니다. 넥슨이 로그인을 끊으면 다시 로그인해야 합니다.")
                .font(.callout)
                .foregroundStyle(.secondary)
        }
        .confirmationDialog("웹 옥션 로그인을 지울까요?", isPresented: $isConfirming) {
            Button("지우기", role: .destructive, action: clear)
        } message: {
            Text("이 앱에 저장된 옥션 쿠키와 사이트 자료를 지우고 옥션을 처음 화면으로 되돌립니다.")
        }
    }

    private var leftoverError: String? {
        session.hasLeftover ? "저장된 로그인을 키체인에서 지우지 못했습니다. \"옥션 로그인 지우기\"를 눌러 주세요." : nil
    }

    private func clear() {
        Task {
            do {
                try await session.clearLogin()
                error = nil
                isCleared = true
            } catch {
                self.error = "저장된 로그인을 키체인에서 지우지 못했습니다."
                isCleared = false
            }
        }
    }
}
