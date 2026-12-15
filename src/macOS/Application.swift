import SwiftUI

private final class VaultPanel: NSPanel {
    override var canBecomeKey: Bool { true }
}

final class PanelContent<Content: View>: NSHostingView<Content> {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var needsPanelToBecomeKey: Bool { false }
}

@main @MainActor
final class Application: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private var panel: NSPanel!
    private var model: AppModel!

    static func main() {
        let application = NSApplication.shared
        let delegate = Application()
        application.setActivationPolicy(.regular)
        application.delegate = delegate
        withExtendedLifetime(delegate) { application.run() }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        installMenu()
        model = AppModel(vault: Vault(), clipboard: Clipboard())
        let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1200, height: 800)
        let size = Card.size
        panel = VaultPanel(contentRect: NSRect(origin: .zero, size: size),
                           styleMask: [.borderless, .closable, .miniaturizable, .nonactivatingPanel],
                           backing: .buffered, defer: false)
        panel.title = "小密"
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = true
        panel.isFloatingPanel = true
        panel.becomesKeyOnlyIfNeeded = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        panel.delegate = self
        model.panel = panel
        let hosting = PanelContent(rootView: LibraryView(model: model))
        hosting.sizingOptions = []
        panel.contentView = hosting
        panel.setContentSize(size)
        panel.setFrameOrigin(NSPoint(x: screen.maxX - size.width - 24, y: screen.midY - panel.frame.height / 2))
        panel.setFrameAutosaveName("SmallKey.Card")
        panel.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        panel.deminiaturize(nil)
        panel.makeKeyAndOrderFront(nil)
        return true
    }

    func windowWillClose(_ notification: Notification) { NSApp.terminate(nil) }
    func applicationWillTerminate(_ notification: Notification) { model.clipboard.clear() }
    func applicationShouldSaveSecureApplicationState(_ app: NSApplication) -> Bool { false }

    private func installMenu() {
        let bar = NSMenu()
        let app = NSMenu()
        bar.addItem(withTitle: "小密", action: nil, keyEquivalent: "").submenu = app
        app.addItem(withTitle: "隐藏小密", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
        app.addItem(withTitle: "退出小密", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        let edit = NSMenu(title: "编辑")
        bar.addItem(withTitle: "编辑", action: nil, keyEquivalent: "").submenu = edit
        edit.addItem(withTitle: "撤销", action: Selector(("undo:")), keyEquivalent: "z")
        edit.addItem(withTitle: "重做", action: Selector(("redo:")), keyEquivalent: "Z")
        edit.addItem(.separator())
        edit.addItem(withTitle: "剪切", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "复制", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "粘贴", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "全选", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        let window = NSMenu(title: "窗口")
        bar.addItem(withTitle: "窗口", action: nil, keyEquivalent: "").submenu = window
        window.addItem(withTitle: "最小化", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
        window.addItem(withTitle: "关闭窗口", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        NSApp.mainMenu = bar
    }
}
