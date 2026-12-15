import AppKit
import Carbon.HIToolbox

@MainActor
final class Clipboard {
    private static let marker = NSPasteboard.PasteboardType("app.smallkey.copy-id")
    private let board: NSPasteboard
    private var owner: (change: Int, token: String)?
    private var expiry: Task<Void, Never>?

    init(_ board: NSPasteboard = .general) { self.board = board }

    func copy(_ text: String, sensitive: Bool) throws {
        clear()
        let item = NSPasteboardItem()
        let token = UUID().uuidString
        guard item.setString(text, forType: .string), item.setString(token, forType: Self.marker) else {
            throw QiError("无法复制。")
        }
        if sensitive {
            item.setString("", forType: .init("org.nspasteboard.ConcealedType"))
            item.setString("", forType: .init("org.nspasteboard.TransientType"))
        }
        board.prepareForNewContents(with: .currentHostOnly)
        guard board.writeObjects([item]) else { throw QiError("剪贴板不可用，请重试。") }
        guard sensitive else { return }
        owner = (board.changeCount, token)
        expiry = Task { [weak self] in
            try? await Task.sleep(for: .seconds(15))
            if !Task.isCancelled { self?.clear() }
        }
    }

    func clear() {
        expiry?.cancel()
        expiry = nil
        defer { owner = nil }
        if let owner, board.changeCount == owner.change, board.string(forType: Self.marker) == owner.token,
           board.changeCount == owner.change {
            board.clearContents()
        }
    }
}

enum Stroke: Equatable {
    case text(String), tab
}

struct Target<Handle: Equatable>: Equatable {
    let pid: pid_t
    let window: Handle
    let field: Handle
    let secure: Bool
}

@MainActor
enum Typing {
    static let focusLost = QiError("目标窗口或焦点已变化，已停止输入。")
    static var modifiersDown: Bool {
        !CGEventSource.flagsState(.combinedSessionState)
            .intersection([.maskCommand, .maskControl, .maskAlternate, .maskShift]).isEmpty
    }

    static func capture() throws -> Target<AXUIElement> {
        guard AXIsProcessTrusted() else {
            let options = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
            AXIsProcessTrustedWithOptions(options)
            throw QiError("请在「系统设置 → 隐私与安全性 → 辅助功能」中允许小密。")
        }
        return try focus()
    }

    static func focus() throws -> Target<AXUIElement> {
        let hint = QiError("请先点一下其他应用里的目标输入框。")
        guard let front = NSWorkspace.shared.frontmostApplication, front.processIdentifier != getpid() else { throw hint }
        let pid = front.processIdentifier
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, 0.35)
        func attribute(_ element: AXUIElement, _ name: String) -> CFTypeRef? {
            var result: CFTypeRef?
            guard AXUIElementCopyAttributeValue(element, name as CFString, &result) == .success else { return nil }
            return result
        }
        func element(_ name: String) throws -> AXUIElement {
            guard let value = attribute(app, name), CFGetTypeID(value) == AXUIElementGetTypeID() else { throw hint }
            return value as! AXUIElement
        }
        let window = try element(kAXFocusedWindowAttribute)
        let field = try element(kAXFocusedUIElementAttribute)
        guard let role = attribute(field, kAXRoleAttribute) as? String,
              [kAXTextFieldRole, kAXTextAreaRole, kAXComboBoxRole].contains(role),
              attribute(field, kAXEnabledAttribute) as? Bool != false,
              NSWorkspace.shared.frontmostApplication?.processIdentifier == pid else { throw hint }
        let secure = attribute(field, kAXSubroleAttribute) as? String == kAXSecureTextFieldSubrole
        return Target(pid: pid, window: window, field: field, secure: secure)
    }

    // Recheck the originating process, window and field for every chunk. Tab is
    // the only permitted focus change and must lead to a secure field.
    static func send<Handle>(to initial: Target<Handle>, login: String?, password: (() throws -> String)?,
                             current: () throws -> Target<Handle>, post: (Stroke) throws -> Void) async throws {
        func write(_ value: String, in target: Target<Handle>) throws {
            guard !value.isEmpty, value.utf16.count <= 1024, !value.hasControl else {
                throw QiError("内容为空、过长或含控制字符。")
            }
            var chunk = ""
            for scalar in value.unicodeScalars {
                if chunk.utf16.count + scalar.utf16.count > 16 {
                    guard try current() == target else { throw focusLost }
                    try post(.text(chunk))
                    chunk = ""
                }
                chunk.unicodeScalars.append(scalar)
            }
            guard try current() == target else { throw focusLost }
            try post(.text(chunk))
        }
        if let login { try write(login, in: initial) }
        guard let password else { return }
        var destination = initial
        if login != nil {
            try await Task.sleep(for: .milliseconds(100))
            guard try current() == initial else { throw focusLost }
            try post(.tab)
            try await Task.sleep(for: .milliseconds(200))
            destination = try current()
            guard initial.pid == destination.pid, initial.window == destination.window else { throw focusLost }
            guard initial.field != destination.field, destination.secure else {
                throw QiError("Tab 后未确认密码框。请核对位置，再单独输入密码。")
            }
        }
        guard try current() == destination else { throw focusLost }
        try write(password(), in: destination)
    }

    static func post(_ stroke: Stroke, pid: pid_t) throws {
        guard !modifiersDown, NSWorkspace.shared.frontmostApplication?.processIdentifier == pid else { throw focusLost }
        let key = CGKeyCode(stroke == .tab ? kVK_Tab : kVK_ANSI_A)
        guard let down = CGEvent(keyboardEventSource: nil, virtualKey: key, keyDown: true),
              let up = CGEvent(keyboardEventSource: nil, virtualKey: key, keyDown: false) else {
            throw QiError("系统无法发送输入。")
        }
        for event in [down, up] {
            event.flags = []
            if case .text(let text) = stroke {
                let units = Array(text.utf16)
                event.keyboardSetUnicodeString(stringLength: units.count, unicodeString: units)
            }
            event.postToPid(pid)
        }
    }
}
