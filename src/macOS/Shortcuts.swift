import AppKit
import Carbon.HIToolbox

enum Action: String, CaseIterable, Codable, Identifiable {
    case toggle, login, password, both, code
    var id: Self { self }

    var title: String {
        switch self {
        case .toggle: return "显示 / 隐藏"
        case .login: return "输入账号"
        case .password: return "输入密码"
        case .both: return "一起输入"
        case .code: return "复制验证码"
        }
    }

    func available(for entry: Entry?) -> Bool {
        if self == .toggle { return true }
        guard let entry else { return false }
        switch self {
        case .login: return !entry.login.isEmpty
        case .password: return entry.hasPassword
        case .both: return !entry.login.isEmpty && entry.hasPassword
        case .code: return entry.hasOTP
        case .toggle: return true
        }
    }
}

struct Shortcut: Codable, Hashable {
    static let modifiers = [(controlKey, "⌃"), (optionKey, "⌥"), (shiftKey, "⇧"), (cmdKey, "⌘")]
    static let keys: [(UInt32, String)] = {
        let letters: [UInt32] = [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6]
        let digits: [UInt32] = [29, 18, 19, 20, 21, 23, 22, 26, 28, 25]
        let functions: [UInt32] = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103]
        return Array(zip(letters + digits, "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".map(String.init)))
            + functions.enumerated().map { ($0.element, "F\($0.offset + 1)") }
    }()

    let keyCode: UInt32
    let flags: UInt32
    var label: String {
        let prefix = Self.modifiers.filter { flags & UInt32($0.0) != 0 }.map(\.1).joined()
        return prefix + (Self.keys.first { $0.0 == keyCode }?.1 ?? "")
    }

    static func validate(_ map: [Action: Shortcut]) throws {
        guard Set(map.values).count == map.count else { throw QiError("快捷键不能重复。") }
        let allowed = UInt32(controlKey | optionKey | shiftKey | cmdKey)
        for value in map.values {
            guard value.flags & ~allowed == 0, value.flags.nonzeroBitCount >= 2,
                  keys.contains(where: { $0.0 == value.keyCode }) else {
                throw QiError("请按至少两个修饰键，再加字母、数字或 F1–F11。")
            }
        }
    }

    init(keyCode: UInt32, flags: UInt32) {
        self.keyCode = keyCode
        self.flags = flags
    }

    init(event: NSEvent) {
        var flags: UInt32 = 0
        for (mask, flag) in [(NSEvent.ModifierFlags.control, controlKey), (.option, optionKey), (.shift, shiftKey), (.command, cmdKey)] {
            if event.modifierFlags.contains(mask) { flags |= UInt32(flag) }
        }
        self.init(keyCode: UInt32(event.keyCode), flags: flags)
    }
}

// Register only explicitly assigned combinations. No global keyboard monitor.
final class HotKeys {
    private static let signature: UInt32 = 0x51494B59
    private var handler: EventHandlerRef?
    private var registrations: [Shortcut: (id: UInt32, ref: EventHotKeyRef)] = [:]
    private var bindings: [Action: Shortcut] = [:]
    private var nextID: UInt32 = 1
    private var pressed = Set<UInt32>()
    var perform: ((Action, Shortcut) -> Void)?

    private func installHandler() throws {
        var types = [kEventHotKeyPressed, kEventHotKeyReleased].map {
            EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32($0))
        }
        let result = InstallEventHandler(GetApplicationEventTarget(), { _, event, context in
            guard let context, let event else { return OSStatus(eventNotHandledErr) }
            var hotKey = EventHotKeyID()
            let status = GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                                           nil, MemoryLayout<EventHotKeyID>.size, nil, &hotKey)
            guard status == noErr, hotKey.signature == HotKeys.signature else { return OSStatus(eventNotHandledErr) }
            let owner = Unmanaged<HotKeys>.fromOpaque(context).takeUnretainedValue()
            owner.handle(hotKey.id, down: GetEventKind(event) == kEventHotKeyPressed)
            return noErr
        }, types.count, &types, Unmanaged.passUnretained(self).toOpaque(), &handler)
        guard result == noErr else { throw QiError("系统无法接收快捷键。") }
    }

    private func handle(_ id: UInt32, down: Bool) {
        guard down else { pressed.remove(id); return }
        guard let pair = bindings.first(where: { registrations[$0.value]?.id == id }),
              pressed.insert(id).inserted else { return }
        perform?(pair.key, pair.value)
    }

    func isPressed(_ shortcut: Shortcut) -> Bool {
        guard let id = registrations[shortcut]?.id else { return false }
        return pressed.contains(id)
    }

    func apply(_ map: [Action: Shortcut], save: () throws -> Void = {}) throws {
        try Shortcut.validate(map)
        if handler == nil && !map.isEmpty { try installHandler() }
        var pending = registrations
        do {
            for (action, shortcut) in map where pending[shortcut] == nil {
                let id = EventHotKeyID(signature: Self.signature, id: nextID)
                nextID &+= 1
                var ref: EventHotKeyRef?
                let status = RegisterEventHotKey(shortcut.keyCode, shortcut.flags, id, GetApplicationEventTarget(), 0, &ref)
                guard status == noErr, let ref else { throw QiError("「\(action.title)」的组合被占用，请更换。") }
                pending[shortcut] = (id.id, ref)
            }
            try save()
        } catch {
            for (key, value) in pending where registrations[key] == nil { UnregisterEventHotKey(value.ref) }
            throw error
        }
        for (key, value) in registrations where !map.values.contains(key) {
            UnregisterEventHotKey(value.ref)
            pending[key] = nil
            pressed.remove(value.id)
        }
        registrations = pending
        bindings = map
    }

    deinit {
        for value in registrations.values { UnregisterEventHotKey(value.ref) }
        if let handler { RemoveEventHandler(handler) }
    }
}
