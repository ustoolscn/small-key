import AppKit
import ScreenCaptureKit
import Vision

enum QRCode {
    private static let invalid = QiError("请只选择一个清晰完整的 TOTP 绑定二维码。")
    private static func check(width: Int, height: Int) throws {
        guard (1...8192).contains(width), (1...8192).contains(height), width * height <= 25_000_000 else {
            throw QiError("图片过大，请只截取二维码。")
        }
    }

    static func read(_ source: CGImageSource?) throws -> TOTP {
        guard let source, CGImageSourceGetCount(source) == 1,
              let info = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let width = info[kCGImagePropertyPixelWidth] as? Int,
              let height = info[kCGImagePropertyPixelHeight] as? Int else { throw invalid }
        try check(width: width, height: height)
        guard let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else { throw invalid }
        return try read(image)
    }

    static func read(_ image: CGImage) throws -> TOTP {
        try check(width: image.width, height: image.height)
        let request = VNDetectBarcodesRequest()
        request.symbologies = [.qr]
        try VNImageRequestHandler(cgImage: image).perform([request])
        guard let results = request.results, results.count == 1, let text = results[0].payloadStringValue,
              text.lowercased().hasPrefix("otpauth://totp/") else { throw invalid }
        return try TOTP.parse(text)
    }

    @MainActor
    static func paste() throws -> TOTP {
        let board = NSPasteboard.general
        guard let data = board.data(forType: .png) ?? board.data(forType: .tiff) else {
            throw QiError("剪贴板中没有截图。")
        }
        return try read(CGImageSourceCreateWithData(data as CFData, nil))
    }

    @MainActor
    static func screenshot() async throws -> TOTP? {
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            throw QiError("请在系统设置中允许录屏，或使用图片和设置密钥。")
        }
        let windows = NSApp.windows.filter(\.isVisible)
        let opacity = windows.map(\.alphaValue)
        for window in windows { window.alphaValue = 0 }
        defer {
            for (window, alpha) in zip(windows, opacity) { window.alphaValue = alpha }
            NSApp.activate()
        }
        guard let (screen, rect) = await SelectionPanel.choose(),
              let id = screen.deviceDescription[.init("NSScreenNumber")] as? CGDirectDisplayID else { return nil }
        let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        guard let display = content.displays.first(where: { $0.displayID == id }) else { throw invalid }
        let filter = SCContentFilter(display: display, excludingWindows: [])
        let config = SCStreamConfiguration()
        config.showsCursor = false
        config.sourceRect = CGRect(x: rect.minX, y: screen.frame.height - rect.maxY, width: rect.width, height: rect.height)
        config.width = Int(rect.width * screen.backingScaleFactor)
        config.height = Int(rect.height * screen.backingScaleFactor)
        try check(width: config.width, height: config.height)
        let image = try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: config)
        return try read(image)
    }
}

@MainActor
private final class SelectionPanel: NSPanel {
    typealias Region = (NSScreen, CGRect)
    override var canBecomeKey: Bool { true }
    private var start: CGPoint?
    private let border = CALayer()
    private var finish: ((Region?) -> Void)?

    static func choose() async -> Region? {
        await withCheckedContinuation { continuation in
            let panels = NSScreen.screens.map { SelectionPanel(display: $0) }
            guard !panels.isEmpty else { continuation.resume(returning: nil); return }
            for panel in panels {
                panel.finish = { result in
                    for overlay in panels {
                        overlay.finish = nil
                        overlay.orderOut(nil)
                    }
                    continuation.resume(returning: result)
                }
                panel.orderFrontRegardless()
            }
            panels.first?.makeKey()
        }
    }

    init(display: NSScreen) {
        super.init(contentRect: display.frame, styleMask: .borderless, backing: .buffered, defer: false)
        setFrame(display.frame, display: false)
        level = .screenSaver
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        worksWhenModal = true
        isOpaque = false
        hasShadow = false
        backgroundColor = NSColor.black.withAlphaComponent(0.27)
        let help = NSTextField(labelWithString: "拖动框选二维码    ·    Esc 取消")
        help.font = .systemFont(ofSize: 17, weight: .medium)
        help.textColor = .white
        help.sizeToFit()
        help.setFrameOrigin(CGPoint(x: 36, y: display.frame.height - 80))
        contentView?.addSubview(help)
        contentView?.wantsLayer = true
        border.borderColor = NSColor.white.cgColor
        border.borderWidth = 2
        contentView?.layer?.addSublayer(border)
        contentView?.addCursorRect(contentView!.bounds, cursor: .crosshair)
    }

    override func cancelOperation(_ sender: Any?) { finish?(nil) }
    override func rightMouseDown(with event: NSEvent) { finish?(nil) }
    override func mouseDown(with event: NSEvent) { start = event.locationInWindow }
    override func mouseDragged(with event: NSEvent) {
        guard let start else { return }
        let point = event.locationInWindow
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        border.frame = CGRect(x: start.x, y: start.y, width: point.x - start.x, height: point.y - start.y)
            .standardized.intersection(contentView!.bounds)
        CATransaction.commit()
    }
    override func mouseUp(with event: NSEvent) {
        mouseDragged(with: event)
        let rect = border.frame.integral
        guard let screen, rect.width > 24, rect.height > 24 else { finish?(nil); return }
        finish?((screen, rect))
    }
}
