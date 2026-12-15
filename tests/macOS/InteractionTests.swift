import AppKit
import SwiftUI
import XCTest
@testable import SmallKey

final class InteractionTests: XCTestCase {
    @MainActor
    func testClipboardOwnership() async throws {
        let board = NSPasteboard.withUniqueName()
        defer { board.releaseGlobally() }
        let clipboard = Clipboard(board)
        try clipboard.copy("test-password", sensitive: true)
        XCTAssertEqual(board.string(forType: .string), "test-password")
        XCTAssertNotNil(board.types?.first { $0.rawValue == "org.nspasteboard.ConcealedType" })
        clipboard.clear()
        XCTAssertNil(board.string(forType: .string))
        try clipboard.copy("123456", sensitive: true)
        board.clearContents()
        board.setString("later copy", forType: .string)
        clipboard.clear()
        XCTAssertEqual(board.string(forType: .string), "later copy")
        try clipboard.copy("fake login", sensitive: false)
        clipboard.clear()
        XCTAssertEqual(board.string(forType: .string), "fake login")
    }

    @MainActor
    func testTypingSequence() async throws {
        let target = Target(pid: 100, window: 7, field: 1, secure: false)
        var field = target
        var strokes = [Stroke]()
        let login = "账号+{A}^%7"
        let password = "测!$()[]+^&{Tab}🙂"
        try await Typing.send(to: target, login: login, password: { password }, current: { field }) { stroke in
            strokes.append(stroke)
            if stroke == .tab { field = Target(pid: 100, window: 7, field: 2, secure: true) }
        }
        XCTAssertEqual(strokes, [.text(login), .tab, .text("测!$()[]+^&{Tab}"), .text("🙂")])
        strokes.removeAll()
        try await Typing.send(to: field, login: nil, password: { String(repeating: "🙂", count: 10) },
                              current: { field }, post: { strokes.append($0) })
        XCTAssertEqual(strokes, [.text(String(repeating: "🙂", count: 8)), .text("🙂🙂")])
        strokes.removeAll()
        try await Typing.send(to: target, login: login, password: nil, current: { target }, post: { strokes.append($0) })
        XCTAssertEqual(strokes, [.text(login)])
    }

    @MainActor
    func testFocusChangeStopsBeforeSendingPassword() async throws {
        let initial = Target(pid: 100, window: 7, field: 1, secure: false)
        for other in [initial, Target(pid: 100, window: 7, field: 2, secure: false),
                      Target(pid: 101, window: 7, field: 2, secure: true), Target(pid: 100, window: 8, field: 2, secure: true)] {
            var target = initial
            var strokes = [Stroke]()
            do {
                try await Typing.send(to: initial, login: "qa", password: { XCTFail("unexpected password access"); return "test" },
                                      current: { target }) { stroke in
                    strokes.append(stroke)
                    if stroke == .tab { target = other }
                }
                XCTFail("Unsafe destination")
            } catch is QiError {}
            XCTAssertEqual(strokes, [.text("qa"), .tab])
        }
    }

    func testShortcutValidation() throws {
        let key = Shortcut(keyCode: 8, flags: 0x900)
        XCTAssertNoThrow(try Shortcut.validate([.toggle: key]))
        XCTAssertThrowsError(try Shortcut.validate([.toggle: key, .both: key]))
        XCTAssertThrowsError(try Shortcut.validate([.toggle: Shortcut(keyCode: 8, flags: 0x100)]))
        XCTAssertThrowsError(try Shortcut.validate([.toggle: Shortcut(keyCode: 36, flags: 0x900)]))
    }

    @MainActor
    func testLibraryFlowAndLayout() async throws {
        _ = NSApplication.shared
        let directory = FileManager.default.temporaryDirectory.appending(path: UUID().uuidString)
        let board = NSPasteboard.withUniqueName()
        defer {
            board.releaseGlobally()
            try? FileManager.default.removeItem(at: directory)
        }
        let model = AppModel(vault: Vault(directory: directory), clipboard: Clipboard(board))
        XCTAssertFalse(model.unlocked)
        try await render(LibraryView(model: model), "setup", size: Card.size)
        try model.enter(password: "example", creating: true)
        XCTAssertTrue(model.unlocked)
        XCTAssertNil(model.selected)
        try await render(LibraryView(model: model), "empty", size: Card.size)
        let otp = try TOTP.parse("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")
        try model.save([
            Entry(title: "设计工作台", login: "design@example.invalid", password: "fixture-1", category: "工作"),
            Entry(title: "团队邮箱", login: "studio@example.invalid", password: "fixture-2", category: "工作", otp: otp),
            Entry(title: "个人网盘", login: "cloud@example.invalid", password: "fixture-3", category: "个人"),
            Entry(title: "差旅预订", login: "travel@example.invalid", password: "fixture-4", category: "生活"),
            Entry(title: "独立验证器", otp: otp)
        ])
        model.category = "工作"
        model.query = "STUDIO"
        let entry = try XCTUnwrap(model.selected)
        XCTAssertEqual(entry.title, "团队邮箱")
        XCTAssertEqual(model.filtered.count, 1)
        model.query = "fixture-2"
        XCTAssertNil(model.selected)
        XCTAssertFalse(Action.both.available(for: model.selected))
        model.query = ""
        model.category = nil
        model.selection = entry.id
        try await render(LibraryView(model: model), "library", size: Card.size)
        model.step(1)
        XCTAssertEqual(model.selected?.title, "个人网盘")
        model.step(-1)
        XCTAssertEqual(model.selected?.id, entry.id)
        model.browsing = true
        try await render(LibraryView(model: model), "browser", size: Card.size)
        model.browsing = false
        try await render(EditorView(model: model, entry: nil, draft: Entry()), "editor")
        try await render(OrganizerView(model: model), "organizer")
        try await render(ShortcutsView(model: model), "shortcuts")
        model.copy(entry, password: true)
        XCTAssertEqual(board.string(forType: .string), "fixture-2")
        model.delete(entry)
        model.lock()
        XCTAssertFalse(model.unlocked)
        XCTAssertTrue(model.entries.isEmpty)
        try await render(LibraryView(model: model), "login", size: Card.size)
        XCTAssertThrowsError(try model.enter(password: "wrong", creating: false))
        XCTAssertFalse(model.unlocked)
        try model.enter(password: "example", creating: false)
        XCTAssertEqual(model.entries.count, 4)
        model.selection = model.entries.last?.id
        XCTAssertTrue(Action.code.available(for: model.selected))
        XCTAssertFalse(Action.password.available(for: model.selected))
    }

    @MainActor
    private func render<Content: View>(_ view: Content, _ name: String, size: NSSize? = nil) async throws {
        let host = PanelContent(rootView: view.foregroundStyle(Palette.ink).background(size == nil ? Palette.background : Color.clear))
        let frame = NSRect(origin: .zero, size: size ?? host.fittingSize)
        host.sizingOptions = []
        let window = NSPanel(contentRect: frame, styleMask: [.titled, .nonactivatingPanel], backing: .buffered, defer: false)
        window.appearance = NSAppearance(named: .darkAqua)
        window.contentView = host
        window.setContentSize(frame.size)
        try await Task.sleep(for: .milliseconds(140))
        host.layoutSubtreeIfNeeded()
        let bitmap = try XCTUnwrap(host.bitmapImageRepForCachingDisplay(in: host.bounds), "\(name): \(host.bounds)")
        host.cacheDisplay(in: host.bounds, to: bitmap)
        XCTAssertGreaterThan(bitmap.pixelsWide, 320)
        XCTAssertLessThanOrEqual(frame.height, 630)
        if let output = ProcessInfo.processInfo.environment["QIKEY_TEST_PREVIEWS"] {
            let directory = URL(filePath: output, directoryHint: .isDirectory)
            try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
            let png = try XCTUnwrap(bitmap.representation(using: .png, properties: [:]))
            try png.write(to: directory.appending(path: name + ".png"))
        }
    }
}
