import AppKit
import WebKit

// QA 용으로 묶을 때만 들어간다. 이 앱의 창만 다루므로 화면 기록이나 손쉬운 사용 권한이 필요 없다.

private var mainWindow: NSWindow? {
    NSApp.windows.filter { $0.isVisible && $0.styleMask.contains(.titled) }.max { $0.frame.width < $1.frame.width }
}

/// 좌표는 내용 영역의 왼쪽 위가 원점이다.
@_cdecl("qa_click")
public func qaClick(x: Double, y: Double) -> Int32 {
    guard let window = mainWindow, let content = window.contentView else { return 0 }
    let point = NSPoint(x: x, y: window.contentLayoutRect.height - y)
    guard let target = content.hitTest(content.superview?.convert(point, from: nil) ?? point) else { return 0 }
    func event(_ type: NSEvent.EventType, _ pressure: Float) -> NSEvent? {
        NSEvent.mouseEvent(
            with: type, location: point, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
            windowNumber: window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: pressure)
    }
    if let move = event(.mouseMoved, 0) { target.mouseMoved(with: move) }
    if let down = event(.leftMouseDown, 1) { target.mouseDown(with: down) }
    if let up = event(.leftMouseUp, 0) { target.mouseUp(with: up) }
    return 1
}

/// 옥션 웹뷰는 앱의 그림에 나오지 않아 따로 찍는다.
@_cdecl("qa_web_shot")
public func qaWebShot(path: UnsafePointer<CChar>) {
    let file = URL(fileURLWithPath: String(cString: path))
    guard let content = mainWindow?.contentView, let web = findWebView(in: content) else { return }
    web.takeSnapshot(with: nil) { image, _ in
        guard let data = image?.tiffRepresentation, let bitmap = NSBitmapImageRep(data: data) else { return }
        try? bitmap.representation(using: .png, properties: [:])?.write(to: file)
    }
}

private func findWebView(in view: NSView) -> WKWebView? {
    if let web = view as? WKWebView { return web }
    for child in view.subviews { if let web = findWebView(in: child) { return web } }
    return nil
}
