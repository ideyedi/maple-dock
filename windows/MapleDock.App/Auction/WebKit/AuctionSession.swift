import AppKit
import Observation
import WebKit
import os

/// 옥션 웹뷰와 그 팝업. 다른 화면에 다녀와도 거래 중이던 상태가 남도록 앱이 떠 있는 동안 유지한다.
///
/// OTP 가 `window.open` 팝업과 `postMessage` 로 동작하므로 새 창과 페이지의 대화 상자를 네이티브 창으로 받아 준다.
@Observable
final class AuctionSession: NSObject {
    /// 본 화면이 지금 보이는 페이지의 호스트. 옥션 밖으로 나갔는지 사용자가 알아볼 수 있게 화면에 보인다.
    private(set) var host: String?
    private(set) var canGoBack = false
    private(set) var canGoForward = false
    private(set) var isLoading = false
    /// 연결하지 못해 보일 페이지가 없다. 보던 페이지가 있으면 웹킷이 그대로 두므로 알리지 않는다.
    private(set) var isUnreachable = false

    /// 앱을 다시 켜도 로그인이 남게 넥슨 세션 쿠키를 보관할지.
    var keepsLogin: Bool {
        didSet {
            defaults.set(keepsLogin, forKey: Self.keepsLoginKey)
            hasLeftover = false
            hasUnreadLogin = false
            if keepsLogin { scheduleSave() } else { forgetSaved() }
        }
    }

    /// 로그인 유지를 껐지만 키체인에서 지우지 못했다.
    private(set) var hasLeftover = false

    init(
        home: URL = URL(string: "https://auction.maplestory.nexon.com/")!,
        cookieStore: AuctionCookieStore = AuctionCookieStore(),
        siteData: WKWebsiteDataStore = .default(),
        defaults: UserDefaults = .standard
    ) {
        self.home = home
        self.siteData = siteData
        self.cookieStore = cookieStore
        self.defaults = defaults
        keepsLogin = defaults.object(forKey: Self.keepsLoginKey) as? Bool ?? true
        super.init()
    }

    /// 옥션 화면을 처음 열 때 만든다. 보관한 쿠키를 되살린 뒤에 첫 페이지를 연다.
    @ObservationIgnored private(set) lazy var webView: WKWebView = {
        let configuration = WKWebViewConfiguration()
        configuration.websiteDataStore = siteData
        let webView = WKWebView(frame: .zero, configuration: configuration)
        webView.uiDelegate = self
        webView.navigationDelegate = self
        observations = [\.canGoBack, \.canGoForward, \.isLoading].map { (keyPath: KeyPath<WKWebView, Bool>) in
            webView.observe(keyPath) { [weak self] webView, _ in
                MainActor.assumeIsolated { self?.showState(of: webView) }
            }
        }
        isOpened = true
        Task { await start(webView) }
        return webView
    }()

    func goHome() {
        // 쿠키를 되살리는 중이면 끝난 뒤에 첫 페이지가 열린다.
        guard hasStarted else { return }
        webView.load(URLRequest(url: home))
    }

    func goBack() { webView.goBack() }

    func goForward() { webView.goForward() }

    func reload() {
        // 첫 페이지부터 열지 못했으면 다시 읽을 주소가 없다.
        if webView.url == nil { goHome() } else { webView.reload() }
    }

    /// 앱에서 웹뷰를 쓰는 곳은 옥션뿐이라 사이트 자료를 모두 지운다. 키체인에서 지우지 못했으면 나머지를 지운 뒤 던진다.
    func clearLogin() async throws {
        isClearing = true
        hasUnreadLogin = false
        for window in Array(popups.values) { window.close() }
        let deletion = updateSaved { [cookieStore] in
            try await cookieStore.delete()
            return []
        }
        let result = await deletion.result
        await siteData.removeData(ofTypes: WKWebsiteDataStore.allWebsiteDataTypes(), modifiedSince: .distantPast)
        isClearing = false
        if isOpened { goHome() }
        try result.get()
        hasLeftover = false
    }

    private func start(_ webView: WKWebView) async {
        let cookies = siteData.httpCookieStore
        if keepsLogin {
            let restoring = updateSaved { [cookieStore] in
                for cookie in try await cookieStore.load().compactMap(\.httpCookie) { await cookies.setCookie(cookie) }
                // 쓰는 동안에는 보관 기한이 늘어나게, 되살린 것도 다시 저장한다.
                return nil
            }
            if case .failure = await restoring.result { hasUnreadLogin = true }
        } else {
            // 끈 직후에 앱이 꺼졌으면 남아 있을 수 있다.
            forgetSaved()
        }
        cookies.add(self)
        hasStarted = true
        goHome()
        scheduleSave()
    }

    private func showState(of webView: WKWebView) {
        canGoBack = webView.canGoBack
        canGoForward = webView.canGoForward
        isLoading = webView.isLoading
    }

    /// 쿠키는 한꺼번에 여러 개가 바뀌므로 잠잠해지면 한 번만 저장한다.
    private func scheduleSave() {
        pendingSave?.cancel()
        guard hasStarted, keepsLogin, !hasUnreadLogin else { return }
        pendingSave = Task {
            guard (try? await Task.sleep(for: .milliseconds(400))) != nil else { return }
            _ = await updateSaved { [self] in
                guard keepsLogin, !isClearing else { return saved }
                let cookies = await siteData.httpCookieStore.allCookies()
                    .compactMap(SessionCookie.init)
                    .sorted { ($0.domain, $0.path, $0.name) < ($1.domain, $1.path, $1.name) }
                if cookies != saved { try await cookieStore.save(cookies) }
                return cookies
            }.result
        }
    }

    private func forgetSaved() {
        pendingSave?.cancel()
        let deletion = updateSaved { [self] in
            // 기다리는 동안 다시 켰으면 그대로 둔다.
            guard !keepsLogin else { return saved }
            try await cookieStore.delete()
            return []
        }
        Task {
            if case .failure = await deletion.result, !keepsLogin { hasLeftover = true }
        }
    }

    /// 보관한 쿠키는 한 번에 하나씩 바꾼다. 저장과 삭제가 엇갈리면 지운 로그인이 되살아난다.
    /// `change` 는 바꾼 뒤 키체인에 있는 쿠키를, 다음에 꼭 다시 저장해야 하면 nil 을 돌려준다.
    private func updateSaved(_ change: @escaping () async throws -> [SessionCookie]?) -> Task<Void, any Error> {
        let previous = lastUpdate
        let task = Task {
            _ = await previous?.result
            do {
                saved = try await change()
            } catch {
                saved = nil
                log.error("keychain update failed")
                throw error
            }
        }
        lastUpdate = task
        return task
    }

    private let home: URL
    private let cookieStore: AuctionCookieStore
    private let siteData: WKWebsiteDataStore
    private let defaults: UserDefaults
    @ObservationIgnored private var isOpened = false
    @ObservationIgnored private var hasStarted = false
    @ObservationIgnored private var isClearing = false
    /// 켤 때 키체인을 읽지 못했다. 로그인하지 않은 쿠키로 보관한 로그인을 덮지 않게, 사용자가 유지를 바꾸거나 지울 때까지 저장하지 않는다.
    @ObservationIgnored private var hasUnreadLogin = false
    /// 키체인에 있는 쿠키. 그대로면 다시 쓰지 않는다. 무엇이 있는지 모르면 nil.
    @ObservationIgnored private var saved: [SessionCookie]?
    @ObservationIgnored private var pendingSave: Task<Void, Never>?
    @ObservationIgnored private var lastUpdate: Task<Void, any Error>?
    @ObservationIgnored private var observations: [NSKeyValueObservation] = []
    @ObservationIgnored private var popups: [WKWebView: NSWindow] = [:]
    private static let keepsLoginKey = "auction.keepLogin"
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
        if webView === self.webView {
            self.host = host
            isUnreachable = false
        }
        popups[webView]?.title = host ?? Self.unknownHost
        log.notice("\(self.name(webView), privacy: .public) committed host=\(host ?? "-", privacy: .public)")
    }

    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: any Error) {
        logFailure(webView, error)
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: any Error) {
        logFailure(webView, error)
        // 다른 이동으로 바뀐 것과, 앱이 막은 이동(웹킷의 오류)은 연결 문제가 아니다.
        let error = error as NSError
        guard webView === self.webView, host == nil, error.domain == NSURLErrorDomain, error.code != NSURLErrorCancelled else { return }
        isUnreachable = true
    }

    private func logFailure(_ webView: WKWebView, _ error: any Error) {
        let error = error as NSError
        log.error("\(self.name(webView), privacy: .public) failed \(error.domain, privacy: .public) \(error.code)")
    }
}

extension AuctionSession: WKHTTPCookieStoreObserver {
    func cookiesDidChange(in cookieStore: WKHTTPCookieStore) { scheduleSave() }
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
