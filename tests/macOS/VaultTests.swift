import SQLite3
import XCTest
@testable import SmallKey

final class VaultTests: XCTestCase {
    private let directory = FileManager.default.temporaryDirectory.appending(path: UUID().uuidString)
    private let password = "示例 管理员+12🙂"
    private var file: URL { directory.appending(path: "accounts.sqlite3") }
    private let draft = Entry(title: "测试团队资料", login: "qa@local.invalid", password: " 密&码🙂{Tab} ", category: "机密分类")

    override func tearDownWithError() throws {
        if FileManager.default.fileExists(atPath: directory.path) { try FileManager.default.removeItem(at: directory) }
    }

    private func open() throws -> Vault {
        let vault = Vault(directory: directory)
        if vault.needsSetup { try vault.create(password: password) }
        else { try vault.unlock(password: password) }
        return vault
    }

    private func sql(_ text: String) throws {
        var db: OpaquePointer?
        guard sqlite3_open_v2(file.path, &db, SQLITE_OPEN_READWRITE, nil) == SQLITE_OK else { throw QiError("open") }
        defer { sqlite3_close(db) }
        XCTAssertEqual(sqlite3_exec(db, text, nil, nil, nil), SQLITE_OK)
    }

    func testSharedSQLiteFixture() throws {
        let root = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent()
        let schema = try String(contentsOf: root.deletingLastPathComponent().appending(path: "src/Shared/Assets/Schema.sql"), encoding: .utf8)
        let fixture = try String(contentsOf: root.appending(path: "shared.sql"), encoding: .utf8)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        try Data().write(to: file, options: .withoutOverwriting)
        try sql(schema + "\n" + fixture)
        let store = Vault(directory: directory)
        try store.unlock(password: "Example 小密 2026")
        let row = try XCTUnwrap(store.entries.first)
        XCTAssertEqual(row.password, " test+{Tab}🙂 ")
        XCTAssertEqual(row.otp?.code(at: 59), "94287082")
        XCTAssertEqual(store.shortcuts[.both], Shortcut(keyCode: 11, flags: 4608))
        XCTAssertEqual(store.shortcuts[.toggle], Shortcut(keyCode: 0, flags: 2304))
        var updated = row
        updated.title = "改名"
        updated.password = ""
        try store.update(row.id, with: updated)
        store.lock()
        try store.unlock(password: "Example 小密 2026")
        XCTAssertEqual(store.entries.first?.title, updated.title)
        XCTAssertEqual(store.entries.first?.password, row.password)
    }

    func testSQLiteColumnsAndSettings() throws {
        let vault = try open()
        let seed = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"
        let otp = try TOTP.parse(seed)
        let id = try vault.insert([draft, Entry(title: "手机验证器", otp: otp)])
        try vault.setAPIKey("fake-key-for-tests")
        let shortcuts: [Action: Shortcut] = [.toggle: Shortcut(keyCode: 0, flags: 0x900)]
        try vault.setShortcuts(shortcuts)

        let bytes = try Data(contentsOf: file)
        XCTAssertTrue(bytes.starts(with: Data("SQLite format 3\0".utf8)))
        let attributes = try FileManager.default.attributesOfItem(atPath: file.path)
        XCTAssertEqual(attributes[.posixPermissions] as? Int, 0o600)
        XCTAssertNil(bytes.range(of: Data(password.utf8)))
        var db: OpaquePointer?
        XCTAssertEqual(sqlite3_open_v2(file.path, &db, SQLITE_OPEN_READONLY, nil), SQLITE_OK)
        defer { sqlite3_close(db) }
        var query: OpaquePointer?
        XCTAssertEqual(sqlite3_prepare_v2(db, "SELECT id,title,login,password,category,otp FROM accounts ORDER BY rowid DESC",
                                         -1, &query, nil), SQLITE_OK)
        defer { sqlite3_finalize(query) }
        guard sqlite3_step(query) == SQLITE_ROW else { return XCTFail("Missing account") }
        for (index, expected) in [id.uuidString, draft.title, draft.login, draft.password, draft.category].enumerated() {
            let result = try XCTUnwrap(sqlite3_column_text(query, Int32(index)))
            XCTAssertEqual(String(cString: result), expected)
        }
        guard sqlite3_step(query) == SQLITE_ROW else { return XCTFail("Missing authenticator") }
        let config = String(cString: try XCTUnwrap(sqlite3_column_text(query, 5)))
        XCTAssertEqual(try JSONDecoder().decode(TOTP.self, from: Data(config.utf8)), otp)
        XCTAssertEqual(sqlite3_step(query), SQLITE_DONE)
        let reopened = try open()
        XCTAssertEqual(reopened.entries.map(\.id), vault.entries.map(\.id))
        XCTAssertEqual(reopened.entries[0].title, draft.title)
        XCTAssertEqual(reopened.entries[0].password, draft.password)
        XCTAssertEqual(reopened.entries[1].otp, otp)
        XCTAssertEqual(try reopened.apiKey(), "fake-key-for-tests")
        XCTAssertEqual(reopened.shortcuts, shortcuts)
        try reopened.setAPIKey(nil)
        try reopened.setShortcuts([:])
        XCTAssertFalse(try open().hasAPIKey)
        XCTAssertTrue(try open().shortcuts.isEmpty)
    }

    func testCopiedSQLiteFileOpensDirectly() throws {
        let original = try open()
        let otp = try TOTP.parse("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")
        let rows = [draft, Entry(title: "独立验证器", otp: otp)]
        try original.insert(rows)
        original.lock()

        let destination = directory.appending(path: "another-installation")
        try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
        let copy = destination.appending(path: file.lastPathComponent)
        try FileManager.default.copyItem(at: file, to: copy)

        let reopened = Vault(directory: destination)
        XCTAssertFalse(reopened.needsSetup)
        try reopened.unlock(password: password)
        XCTAssertEqual(reopened.entries, rows)
        XCTAssertEqual(try Data(contentsOf: copy), try Data(contentsOf: file))
    }

    func testEditDeleteSearchAndValidation() throws {
        let vault = try open()
        let id = try vault.insert([draft])
        let row = vault.entries[0]
        XCTAssertTrue(row.matches(query: " QA@local ", category: "机密分类"))
        XCTAssertFalse(row.matches(query: "密&码", category: nil))
        XCTAssertFalse(row.matches(query: "", category: ""))
        try vault.update(id, with: Entry(title: "新标题", login: "account", category: "未分类"))
        XCTAssertEqual(vault.entries[0].category, "")
        XCTAssertEqual(vault.entries[0].password, draft.password)
        try vault.update(id, with: Entry(login: "account", password: "replacement"))
        XCTAssertEqual(vault.entries[0].password, "replacement")
        XCTAssertThrowsError(try vault.update(id, with: Entry()))
        XCTAssertThrowsError(try vault.insert([draft]))
        XCTAssertThrowsError(try vault.insert([Entry(login: "qa", password: "x\n")]))
        XCTAssertThrowsError(try vault.insert([Entry(login: "qa", password: "y", category: "全部分类")]))
        try vault.delete(id)
        XCTAssertTrue(try open().entries.isEmpty)
    }

    func testInvalidBatchAndInterruptedTransaction() throws {
        let vault = try open()
        try vault.insert([draft])
        let before = try Database.load(file)
        XCTAssertThrowsError(try vault.insert([Entry(login: "good", password: "abc"), Entry()]))
        try sql("CREATE TRIGGER interrupt BEFORE INSERT ON settings BEGIN SELECT RAISE(ABORT,'test'); END")
        XCTAssertThrowsError(try vault.insert([Entry(login: "test", password: "xyz")]))
        XCTAssertEqual(vault.entries.count, 1)
        XCTAssertEqual(try Database.load(file), before)
        XCTAssertEqual(try open().entries.count, 1)
    }

    func testStaleWriterAndMissingFile() throws {
        let a = try open()
        let b = try open()
        let id = try a.insert([draft])
        XCTAssertThrowsError(try b.insert([draft]))
        try b.unlock(password: password)
        try a.update(id, with: Entry(login: "new"))
        XCTAssertThrowsError(try b.delete(id))
        XCTAssertEqual(try open().entries[0].login, "new")
        try FileManager.default.removeItem(at: file)
        XCTAssertThrowsError(try a.delete(id))
        XCTAssertFalse(FileManager.default.fileExists(atPath: file.path))
    }

    func testAdminPasswordAndLock() throws {
        let vault = Vault(directory: directory)
        XCTAssertTrue(vault.needsSetup)
        XCTAssertThrowsError(try vault.create(password: "  "))
        XCTAssertThrowsError(try vault.insert([draft]))
        try vault.create(password: password)
        try vault.insert([draft])
        let before = try Data(contentsOf: file)
        vault.lock()
        XCTAssertTrue(vault.entries.isEmpty)
        XCTAssertThrowsError(try vault.create(password: "new"))
        XCTAssertThrowsError(try vault.unlock(password: "wrong"))
        XCTAssertThrowsError(try vault.insert([draft]))
        XCTAssertTrue(vault.entries.isEmpty)
        XCTAssertEqual(try Data(contentsOf: file), before)
        try vault.unlock(password: password)
        XCTAssertEqual(vault.entries.first, draft)
    }

    func testDirectSQLiteChangesAreVisibleOnReopen() throws {
        let vault = try open()
        let id = try vault.insert([draft])
        try sql("UPDATE accounts SET login='new-user', password='new-password'")
        XCTAssertThrowsError(try vault.delete(id))
        let refreshed = try open()
        XCTAssertEqual(refreshed.entries.first?.login, "new-user")
        XCTAssertEqual(refreshed.entries.first?.password, "new-password")
        try sql("DELETE FROM accounts")
        XCTAssertTrue(try open().entries.isEmpty)
    }

    func testEditingKeepsAccountOrder() throws {
        let vault = try open()
        let next = Entry(login: "second", password: "123")
        try vault.insert([draft, next])
        try vault.update(next.id, with: Entry(title: "已编辑", login: next.login))
        let reopened = try open()
        XCTAssertEqual(reopened.entries.map(\.id), [draft.id, next.id])
        XCTAssertEqual(reopened.entries.last?.password, next.password)
    }

    func testCorruptDatabaseCannotBeReinitialized() throws {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        for data in [Data(), Data("invalid".utf8)] {
            try data.write(to: file)
            let vault = Vault(directory: directory)
            XCTAssertThrowsError(try vault.unlock(password: password))
            XCTAssertThrowsError(try vault.insert([draft]))
            XCTAssertEqual(try Data(contentsOf: file), data)
        }
    }

    func testSetupWithoutAccountsRequiresPasswordOnNextOpen() throws {
        let vault = try open()
        XCTAssertTrue(vault.entries.isEmpty)
        let reopened = Vault(directory: directory)
        XCTAssertFalse(reopened.needsSetup)
        XCTAssertThrowsError(try reopened.unlock(password: "wrong"))
        try reopened.unlock(password: password)
        try reopened.insert([draft])
        XCTAssertEqual(try open().entries.first, draft)
    }
}
