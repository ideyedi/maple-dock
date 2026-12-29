import AppKit
import Observation
import WebKit

/// `AuctionSession` 을 Avalonia 앱이 부를 수 있게 C 함수로 내놓는다. 모두 화면 스레드에서 부른다.
///
/// 팝업, 주소 제한, 로그인 쿠키 보관은 `AuctionSession` 이 한다. 앱이 떠 있는 동안 하나만 만들어 계속 쓴다.
private final class AuctionLibrary {
    static var shared: AuctionLibrary!

    private let session: AuctionSession
    private var isOpened = false

    init(
        cookieService: String,
        moved: @escaping @convention(c) (UnsafePointer<CChar>) -> Void,
        unreachable: @escaping @convention(c) (Bool) -> Void,
        leftover: @escaping @convention(c) (Bool) -> Void
    ) {
        let session = AuctionSession(cookieStore: AuctionCookieStore(service: cookieService))
        self.session = session
        Self.watch({ session.host }, report: { moved($0.map { "https://\($0)/" } ?? "about:blank") })
        Self.watch({ session.isUnreachable }, report: { unreachable($0) })
        Self.watch({ session.hasLeftover }, report: { leftover($0) })
    }

    var view: NSView { session.webView }

    func open(_ address: URL) {
        // 처음 만들어지면 보관한 쿠키를 되살린 뒤 옥션 첫 화면을 스스로 연다.
        guard isOpened else {
            isOpened = true
            _ = session.webView
            passEditingKeys()
            return
        }
        session.webView.load(URLRequest(url: address))
    }

    var keepsLogin: Bool {
        get { session.keepsLogin }
        set { session.keepsLogin = newValue }
    }

    func back() { session.goBack() }

    func reload() { session.reload() }

    func clear() async -> Bool { (try? await session.clearLogin()) != nil }

    private static func watch<Value>(_ value: @escaping @MainActor () -> Value, report: @escaping @MainActor (Value) -> Void) {
        withObservationTracking { _ = value() } onChange: {
            // 바뀌기 직전에 불리므로 바뀐 뒤에 읽는다.
            Task { @MainActor in
                report(value())
                watch(value, report: report)
            }
        }
    }

    /// Avalonia 앱에는 편집 메뉴가 없어 ⌘C, ⌘V 같은 단축키가 웹뷰에 닿지 않는다. 메뉴가 하던 일만 대신한다.
    private func passEditingKeys() {
        NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            let modifiers = event.modifierFlags.intersection([.command, .shift, .option, .control])
            guard let action = Self.editingAction(key: event.keyCode, modifiers: modifiers),
                  let focused = event.window?.firstResponder as? NSView, Self.isInWebView(focused),
                  focused.tryToPerform(action, with: nil)
            else { return event }
            return nil
        }
    }

    /// 한글 입력 상태에서도 듣게 글자가 아니라 키의 자리로 가린다.
    private static func editingAction(key: UInt16, modifiers: NSEvent.ModifierFlags) -> Selector? {
        switch (key, modifiers) {
        case (0, .command): #selector(NSResponder.selectAll(_:))
        case (6, .command): Selector(("undo:"))
        case (6, [.command, .shift]): Selector(("redo:"))
        case (7, .command): #selector(NSText.cut(_:))
        case (8, .command): #selector(NSText.copy(_:))
        case (9, .command): #selector(NSText.paste(_:))
        default: nil
        }
    }

    private static func isInWebView(_ view: NSView) -> Bool {
        sequence(first: view, next: \.superview).contains { $0 is WKWebView }
    }
}

/// - Parameters:
///   - unreachable: 연결하지 못해 보일 페이지가 없으면 true, 페이지가 열리면 false.
///   - leftover: 로그인 유지를 껐지만 보관한 것을 지우지 못했으면 true, 풀리면 false.
@_cdecl("auction_start")
public func auctionStart(
    cookieService: UnsafePointer<CChar>,
    moved: @escaping @convention(c) (UnsafePointer<CChar>) -> Void,
    unreachable: @escaping @convention(c) (Bool) -> Void,
    leftover: @escaping @convention(c) (Bool) -> Void
) {
    AuctionLibrary.shared = AuctionLibrary(
        cookieService: String(cString: cookieService), moved: moved, unreachable: unreachable, leftover: leftover)
}

/// 돌려준 뷰는 이 라이브러리가 계속 갖고 있다.
@_cdecl("auction_view")
public func auctionView() -> UnsafeMutableRawPointer {
    Unmanaged.passUnretained(AuctionLibrary.shared.view).toOpaque()
}

@_cdecl("auction_open")
public func auctionOpen(address: UnsafePointer<CChar>) {
    if let address = URL(string: String(cString: address)) { AuctionLibrary.shared.open(address) }
}

@_cdecl("auction_back")
public func auctionBack() { AuctionLibrary.shared.back() }

@_cdecl("auction_reload")
public func auctionReload() { AuctionLibrary.shared.reload() }

@_cdecl("auction_keeps_login")
public func auctionKeepsLogin() -> Bool { AuctionLibrary.shared.keepsLogin }

@_cdecl("auction_keep_login")
public func auctionKeepLogin(keeps: Bool) { AuctionLibrary.shared.keepsLogin = keeps }

/// 끝나면 받은 번호와 성공 여부를 화면 스레드에서 돌려준다.
@_cdecl("auction_clear")
public func auctionClear(request: Int, done: @escaping @convention(c) (Int, Bool) -> Void) {
    Task { done(request, await AuctionLibrary.shared.clear()) }
}
