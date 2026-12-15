import AppKit
import Observation

enum Dialog: Identifiable {
    case editor(Entry?, Entry), organize, shortcuts

    var id: String {
        switch self {
        case .editor: "editor"
        case .organize: "organize"
        case .shortcuts: "shortcuts"
        }
    }
}

func message(_ error: Error, fallback: String = "操作失败，请检查本机密码库和文件权限。") -> String {
    (error as? QiError)?.message ?? fallback
}

@MainActor @Observable
final class AppModel {
    let vault: Vault
    let clipboard: Clipboard
    private let hotKeys = HotKeys()
    weak var panel: NSPanel?
    private(set) var entries = [Entry]()
    private(set) var unlocked = false
    var browsing = false
    var pendingDelete: Entry?
    private(set) var busy = false
    var dialog: Dialog?
    var query = "" { didSet { reconcile() } }
    var category: String? { didSet { reconcile() } }
    var selection: UUID? { didSet { status = nil } }
    var status: String?
    var isError = false

    var categories: [String] { Set(entries.map(\.category)).filter { !$0.isEmpty }.sorted() }
    var filtered: [Entry] { entries.filter { $0.matches(query: query, category: category) } }
    var selected: Entry? { entries.first { $0.id == selection && $0.matches(query: query, category: category) } }

    init(vault: Vault, clipboard: Clipboard) {
        self.vault = vault
        self.clipboard = clipboard
        hotKeys.perform = { [weak self] action, shortcut in self?.perform(action, shortcut: shortcut) }
    }

    func enter(password: String, creating: Bool) throws {
        if creating { try vault.create(password: password) }
        else { try vault.unlock(password: password) }
        refresh(selecting: nil)
        unlocked = true
        do { try hotKeys.apply(vault.shortcuts) }
        catch { notify(message(error), error: true) }
    }

    func lock() {
        guard !busy, dialog == nil else { return }
        try? hotKeys.apply([:])
        clipboard.clear()
        vault.lock()
        unlocked = false
        browsing = false
        pendingDelete = nil
        entries = []
        query = ""
        category = nil
        selection = nil
        NSApp.activate()
        panel?.makeKeyAndOrderFront(nil)
    }

    func step(_ offset: Int) {
        let rows = filtered
        guard let index = rows.firstIndex(where: { $0.id == selection }) else { return }
        selection = rows[(index + offset + rows.count) % rows.count].id
    }

    private func reconcile() {
        if selected == nil { selection = filtered.first?.id }
        status = nil
    }

    private func refresh(selecting id: UUID?) {
        entries = vault.entries
        if let category, !category.isEmpty, !categories.contains(category) { self.category = nil }
        if let id, !filtered.contains(where: { $0.id == id }) {
            query = ""
            category = nil
        }
        selection = id ?? filtered.first?.id
    }

    func notify(_ text: String, error: Bool = false) {
        status = text
        isError = error
    }

    func open(_ dialog: Dialog) {
        guard unlocked, !busy else { return }
        NSApp.activate()
        panel?.makeKeyAndOrderFront(nil)
        self.dialog = dialog
    }

    func edit(_ entry: Entry? = nil) {
        var draft = entry ?? Entry(category: category ?? "")
        draft.password = ""
        open(.editor(entry, draft))
    }

    func save(_ drafts: [Entry], editing: Entry? = nil) throws {
        let id: UUID
        if let editing, let draft = drafts.first {
            try vault.update(editing.id, with: draft)
            id = editing.id
        } else {
            id = try vault.insert(drafts)
        }
        dialog = nil
        browsing = false
        refresh(selecting: id)
        notify(drafts.count == 1 ? "已保存" : "已保存 \(drafts.count) 条记录")
    }

    func setShortcuts(_ bindings: [Action: Shortcut]) throws {
        try hotKeys.apply(bindings) { try vault.setShortcuts(bindings) }
        dialog = nil
        notify("已保存快捷键")
    }

    func delete(_ entry: Entry) {
        do {
            try vault.delete(entry.id)
            refresh(selecting: nil)
            notify("已删除记录")
        } catch { notify(message(error), error: true) }
    }

    func copy(_ entry: Entry, password: Bool) {
        guard unlocked else { return }
        do {
            try clipboard.copy(password ? entry.password : entry.login, sensitive: password)
            notify(password ? "密码已复制，15 秒后清除" : "账号已复制")
        } catch { notify(message(error), error: true) }
    }

    private var ready: Bool {
        guard let panel else { return false }
        return panel.isVisible && !panel.isMiniaturized && !NSApp.isHidden && panel.isOnActiveSpace
            && panel.attachedSheet == nil && dialog == nil && pendingDelete == nil && unlocked && !browsing
    }

    func perform(_ action: Action, shortcut: Shortcut? = nil) {
        guard unlocked, !busy, dialog == nil, pendingDelete == nil else { return }
        if action == .toggle {
            guard let panel else { return }
            if panel.isVisible && !panel.isMiniaturized && !NSApp.isHidden {
                panel.orderOut(nil)
            } else {
                NSApp.unhideWithoutActivation()
                panel.deminiaturize(nil)
                panel.orderFrontRegardless()
            }
            return
        }
        guard ready, let entry = selected, action.available(for: entry) else { return }
        do {
            let target = action == .code ? nil : try Typing.capture()
            busy = true
            Task {
                defer { busy = false }
                do {
                    if let shortcut {
                        let deadline = ContinuousClock.now + .milliseconds(1200)
                        while hotKeys.isPressed(shortcut) || Typing.modifiersDown {
                            guard ContinuousClock.now < deadline else { throw QiError("请松开组合键后重试。") }
                            try await Task.sleep(for: .milliseconds(25))
                        }
                    }
                    guard ready, selection == entry.id else { return }
                    if let target {
                        let password: (() throws -> String)? = action == .login ? nil : { entry.password }
                        try await Typing.send(to: target, login: action == .password ? nil : entry.login, password: password) {
                            guard self.ready, self.selection == entry.id else { throw Typing.focusLost }
                            return try Typing.focus()
                        } post: { try Typing.post($0, pid: target.pid) }
                        notify("已发送，请核对输入结果")
                    } else if let otp = entry.otp {
                        let code = otp.code(at: Int64(Date.now.timeIntervalSince1970))
                        try clipboard.copy(code, sensitive: true)
                        notify("验证码已复制，15 秒后清除")
                    }
                } catch { notify(message(error), error: true) }
            }
        } catch { notify(message(error), error: true) }
    }
}
