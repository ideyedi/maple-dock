import AppKit
import Observation
import WebKit
import os

/// 옥션 웹뷰와 그 팝업. 다른 화면에 다녀와도 거래 중이던 상태가 남도록 앱이 떠 있는 동안 유지한다.
///
/// OTP 가 `window.open` 팝업과 `postMessage` 로 동작하므로 새 창과 페이지의 대화 상자를 네이티브 창으로 받아 준다.
@Observable
final class AuctionSession: NSObject {
    private static let url = URL(string: "https://auction.maplestory.nexon.com/")!

    /// 본 화면이 지금 보이는 페이지의 호스트. 옥션 밖으로 나갔는지 사용자가 알아볼 수 있게 화면에 보인다.
    private(set) var host: String?
    private(set) var canGoBack = false
    private(set) var canGoForward = false
    private(set) var isLoading = false

    /// 옥션 화면을 처음 열 때 만든다.
    @ObservationIgnored private(set) lazy var webView: WKWebView = {
        let webView = WKWebView(frame: .zero, configuration: WKWebViewConfiguration())
        webView.uiDelegate = self
        webView.navigationDelegate = self
        observations = [\.canGoBack, \.canGoForward, \.isLoading].map { (keyPath: KeyPath<WKWebView, Bool>) in
            webView.observe(keyPath) { [weak self] webView, _ in
                MainActor.assumeIsolated { self?.showState(of: webView) }
            }
        }
        webView.load(URLRequest(url: Self.url))
        isOpened = true
        return webView
    }()

    func goHome() {
        webView.load(URLRequest(url: Self.url))
    }

    func goBack() { webView.goBack() }

    func goForward() { webView.goForward() }

    func reload() {
        // 첫 페이지부터 열지 못했으면 다시 읽을 주소가 없다.
        if webView.url == nil { goHome() } else { webView.reload() }
    }

    /// 앱에서 웹뷰를 쓰는 곳은 옥션뿐이라 사이트 자료를 모두 지운다.
    func clearLogin() async {
        for window in Array(popups.values) { window.close() }
        await WKWebsiteDataStore.default().removeData(ofTypes: WKWebsiteDataStore.allWebsiteDataTypes(), modifiedSince: .distantPast)
        if isOpened { goHome() }
    }

    private func showState(of webView: WKWebView) {
        canGoBack = webView.canGoBack
        canGoForward = webView.canGoForward
        isLoading = webView.isLoading
    }

    @ObservationIgnored private var isOpened = false
    @ObservationIgnored private var observations: [NSKeyValueObservation] = []
    @ObservationIgnored private var popups: [WKWebView: NSWindow] = [:]
    private static let unknownHost = "새 창"
    // 주소에는 로그인 정보가 실릴 수 있어 호스트만 남긴다.
    private let log = Logger(subsystem: "com.ideyedi.MapleDock", category: "auction")

    private func name(_ webView: WKWebView) -> String {
        popups[webView] == nil ? "main" : "popup"
    }
}

extension AuctionSession: WKUIDelegate {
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
        window.title = Self.unknownHost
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

extension AuctionSession: WKNavigationDelegate {
    /// 페이지가 다른 앱을 열지 못하게 웹 주소만 허용한다. 로그인이 여러 도메인을 거치므로 도메인은 막지 않는다.
    func webView(_ webView: WKWebView, decidePolicyFor navigationAction: WKNavigationAction) async -> WKNavigationActionPolicy {
        guard let scheme = navigationAction.request.url?.scheme?.lowercased() else { return .allow }
        if ["https", "about", "blob", "data"].contains(scheme) { return .allow }
        log.notice("\(self.name(webView), privacy: .public) blocked scheme=\(scheme, privacy: .public)")
        return .cancel
    }

    /// 내용이 바뀌는 순간에 호스트도 바꿔, 이전 주소가 새 페이지 위에 남지 않게 한다.
    func webView(_ webView: WKWebView, didCommit navigation: WKNavigation!) {
        let host = webView.url?.host()
        if webView === self.webView { self.host = host }
        popups[webView]?.title = host ?? Self.unknownHost
        log.notice("\(self.name(webView), privacy: .public) committed host=\(host ?? "-", privacy: .public)")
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

extension AuctionSession: NSWindowDelegate {
    func windowWillClose(_ notification: Notification) {
        guard let window = notification.object as? NSWindow,
              let popup = popups.first(where: { $0.value === window })?.key
        else { return }
        popups[popup] = nil
        log.notice("popup closed")
    }
}
