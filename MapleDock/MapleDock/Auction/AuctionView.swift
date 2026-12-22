import SwiftUI
import WebKit

struct AuctionView: View {
    let session: AuctionSession
    var showsTitle = true

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 12) {
                Text(session.host ?? "주소 없음")
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                    .truncationMode(.head)
                    .textSelection(.enabled)
                Spacer()
                Button("옥션 처음으로") { session.goHome() }
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 8)
            Divider()
            AuctionWebView(session: session)
        }
        .padding(.top, 1)
        .navigationTitle(showsTitle ? "웹 옥션" : "")
    }
}

/// 공식 웹 옥션을 띄우기만 한다. 스크립트 주입, 자동 입력, UA 변경, 응답 수집은 하지 않는다.
private struct AuctionWebView: NSViewRepresentable {
    let session: AuctionSession

    func makeNSView(context: Context) -> WKWebView { session.webView }

    func updateNSView(_ webView: WKWebView, context: Context) {}
}
