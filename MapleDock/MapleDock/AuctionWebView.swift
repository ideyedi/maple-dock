import SwiftUI
import WebKit
import os

/// 공식 웹 옥션을 띄우기만 한다. 스크립트 주입, 자동 입력, UA 변경, 응답 수집은 하지 않는다.
struct AuctionWebView: NSViewRepresentable {
    private static let url = URL(string: "https://auction.maplestory.nexon.com/")!

    func makeCoordinator() -> AuctionWebCoordinator { AuctionWebCoordinator() }

    func makeNSView(context: Context) -> WKWebView {
        let webView = WKWebView(frame: .zero, configuration: WKWebViewConfiguration())
        webView.uiDelegate = context.coordinator
        webView.navigationDelegate = context.coordinator
        webView.load(URLRequest(url: Self.url))
        return webView
    }

    func updateNSView(_ webView: WKWebView, context: Context) {}

    static func dismantleNSView(_ webView: WKWebView, coordinator: AuctionWebCoordinator) {
        coordinator.closePopups()
    }
}

/// OTP 가 `window.open` 팝업과 `postMessage` 로 동작하므로 새 창과 페이지의 대화 상자를 네이티브 창으로 받아 준다.
final class AuctionWebCoordinator: NSObject {
    private var popups: [WKWebView: NSWindow] = [:]
    // 주소에는 로그인 정보가 실릴 수 있어 호스트만 남긴다.
    private let log = Logger(subsystem: "com.ideyedi.MapleDock", category: "auction")

    func closePopups() {
        for window in popups.values { window.close() }
    }

    private func name(_ webView: WKWebView) -> String {
        popups[webView] == nil ? "main" : "popup"
    }
}

extension AuctionWebCoordinator: WKUIDelegate {
    func webView(
        _ webView: WKWebView,
        createWebViewWith configuration: WKWebViewConfiguration,
        for navigationAction: WKNavigationAction,
        windowFeatures: WKWindowFeatures
    ) -> WKWebView? {
        // 받은 configuration 을 그대로 써야 window.opener 가 이어진다.
        let popup = WKWebView(frame: .zero, configuration: configuration)
        popup.uiDelegate = self
        popup.navigationDelegate = self

        let size = NSSize(
            width: windowFeatures.width?.doubleValue ?? 500,
            height: windowFeatures.height?.doubleValue ?? 700
        )
        let window = NSWindow(
            contentRect: NSRect(origin: .zero, size: size),
            styleMask: [.titled, .closable, .resizable],
            backing: .buffered,
            defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = popup
        window.delegate = self
        window.title = navigationAction.request.url?.host() ?? "새 창"
        window.center()
        popups[popup] = window
        window.makeKeyAndOrderFront(nil)
        log.notice("popup opened host=\(navigationAction.request.url?.host() ?? "-", privacy: .public)")
        return popup
    }

    func webViewDidClose(_ webView: WKWebView) {
        log.notice("window.close from \(self.name(webView), privacy: .public)")
        popups[webView]?.close()
    }

    func webView(
        _ webView: WKWebView,
        runJavaScriptAlertPanelWithMessage message: String,
        initiatedByFrame frame: WKFrameInfo,
        completionHandler: @escaping @MainActor () -> Void
    ) {
        present(alert(message, from: frame, cancellable: false), over: webView) { _ in completionHandler() }
    }

    func webView(
        _ webView: WKWebView,
        runJavaScriptConfirmPanelWithMessage message: String,
        initiatedByFrame frame: WKFrameInfo,
        completionHandler: @escaping @MainActor (Bool) -> Void
    ) {
        present(alert(message, from: frame, cancellable: true), over: webView, then: completionHandler)
    }

    func webView(
        _ webView: WKWebView,
        runJavaScriptTextInputPanelWithPrompt prompt: String,
        defaultText: String?,
        initiatedByFrame frame: WKFrameInfo,
        completionHandler: @escaping @MainActor (String?) -> Void
    ) {
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 260, height: 24))
        field.stringValue = defaultText ?? ""
        let alert = alert(prompt, from: frame, cancellable: true)
        alert.accessoryView = field
        present(alert, over: webView) { completionHandler($0 ? field.stringValue : nil) }
    }

    private func alert(_ message: String, from frame: WKFrameInfo, cancellable: Bool) -> NSAlert {
        let alert = NSAlert()
        alert.messageText = frame.securityOrigin.host
        alert.informativeText = message
        alert.addButton(withTitle: "확인")
        if cancellable { alert.addButton(withTitle: "취소") }
        return alert
    }

    private func present(_ alert: NSAlert, over webView: WKWebView, then finish: @escaping @MainActor (Bool) -> Void) {
        guard let window = webView.window else {
            finish(alert.runModal() == .alertFirstButtonReturn)
            return
        }
        alert.beginSheetModal(for: window) { finish($0 == .alertFirstButtonReturn) }
    }
}

extension AuctionWebCoordinator: WKNavigationDelegate {
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        let host = webView.url?.host() ?? "-"
        popups[webView]?.title = host
        log.notice("\(self.name(webView), privacy: .public) finished host=\(host, privacy: .public)")
    }

    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: any Error) {
        logFailure(webView, error)
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: any Error) {
        logFailure(webView, error)
    }

    private func logFailure(_ webView: WKWebView, _ error: any Error) {
        let error = error as NSError
        log.error("\(self.name(webView), privacy: .public) failed \(error.domain, privacy: .public) \(error.code)")
    }
}

extension AuctionWebCoordinator: NSWindowDelegate {
    func windowWillClose(_ notification: Notification) {
        guard let window = notification.object as? NSWindow,
              let popup = popups.first(where: { $0.value === window })?.key
        else { return }
        popups[popup] = nil
        log.notice("popup closed")
    }
}
