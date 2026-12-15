import Foundation
import SQLite3

struct Snapshot: Equatable {
    let salt: String
    let adminHash: String
    var entries: [Entry] = []
    var shortcuts: [Action: Shortcut] = [:]
    var apiKey: String?
}

final class Database {
    private let db: OpaquePointer
    private static let invalid = QiError("无法读写 SQLite 数据库，请检查文件。")
    private static let conflict = QiError("账号库已变更或正在使用。请重新打开小密。")
    private static let transient = unsafeBitCast(-1, to: sqlite3_destructor_type.self)

    private init(_ url: URL) throws {
        // macOS aliases /var to /private/var. Resolve only parent components so
        // SQLite still rejects a symlink in place of the database itself.
        guard let parent = realpath(url.deletingLastPathComponent().path, nil) else { throw Self.invalid }
        defer { free(parent) }
        let path = String(cString: parent) + "/" + url.lastPathComponent
        var handle: OpaquePointer?
        let flags = SQLITE_OPEN_READWRITE | SQLITE_OPEN_NOFOLLOW
        let status = sqlite3_open_v2(path, &handle, flags, nil)
        guard status == SQLITE_OK, let handle else {
            sqlite3_close(handle)
            throw Self.invalid
        }
        db = handle
        sqlite3_busy_timeout(db, 600)
        sqlite3_limit(db, SQLITE_LIMIT_LENGTH, 32 * 1024 * 1024)
        try execute("PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY; PRAGMA secure_delete=ON; PRAGMA synchronous=FULL;")
    }

    deinit { sqlite3_close(db) }

    private func check(_ status: Int32) throws {
        if status == SQLITE_BUSY || status == SQLITE_LOCKED { throw Self.conflict }
        guard status == SQLITE_OK else { throw Self.invalid }
    }

    private func execute(_ sql: String) throws {
        try check(sqlite3_exec(db, sql, nil, nil, nil))
    }

    private func statement(_ sql: String, _ body: (OpaquePointer) throws -> Void) throws {
        var stmt: OpaquePointer?
        try check(sqlite3_prepare_v2(db, sql, -1, &stmt, nil))
        guard let stmt else { throw Self.invalid }
        defer { sqlite3_finalize(stmt) }
        try body(stmt)
    }

    private func step(_ stmt: OpaquePointer) throws -> Bool {
        let status = sqlite3_step(stmt)
        if status == SQLITE_ROW { return true }
        guard status == SQLITE_DONE else { try check(status); throw Self.invalid }
        return false
    }

    private func text(_ stmt: OpaquePointer, _ index: Int32) throws -> String {
        guard let bytes = sqlite3_column_text(stmt, index) else { throw Self.invalid }
        let buffer = UnsafeBufferPointer(start: bytes, count: Int(sqlite3_column_bytes(stmt, index)))
        guard let value = String(bytes: buffer, encoding: .utf8), !buffer.contains(0) else { throw Self.invalid }
        return value
    }

    private func read() throws -> Snapshot {
        var value: Snapshot?
        try statement("SELECT salt, admin_hash, shortcuts, api_key FROM settings WHERE id=1") { stmt in
            guard try step(stmt) else { throw Self.invalid }
            let shortcuts = try JSONDecoder().decode([Action: Shortcut].self, from: Data(text(stmt, 2).utf8))
            try Shortcut.validate(shortcuts)
            let apiKey = try text(stmt, 3)
            value = try Snapshot(salt: text(stmt, 0), adminHash: text(stmt, 1),
                                 shortcuts: shortcuts, apiKey: apiKey.isEmpty ? nil : apiKey)
        }
        guard var result = value else { throw Self.invalid }
        try statement("SELECT id, title, login, password, category, otp FROM accounts ORDER BY rowid DESC") { stmt in
            while try step(stmt) {
                guard let id = try UUID(uuidString: text(stmt, 0)) else { throw Self.invalid }
                let config = try text(stmt, 5)
                let otp = config.isEmpty ? nil : try JSONDecoder().decode(TOTP.self, from: Data(config.utf8))
                let row = try Entry(id: id, title: text(stmt, 1), login: text(stmt, 2), password: text(stmt, 3),
                                    category: text(stmt, 4), otp: otp).validated()
                result.entries.append(row)
            }
        }
        return result
    }

    static func load(_ url: URL) throws -> Snapshot {
        let connection = try Database(url)
        try connection.execute("BEGIN")
        let result = try connection.read()
        try connection.execute("COMMIT")
        return result
    }

    static func save(_ url: URL, previous: Snapshot?, next: Snapshot) throws {
        if let previous {
            try Database(url).write(previous: previous, next: next)
            return
        }
        // Publish a complete first database without overwriting a concurrent first writer.
        let directory = url.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true,
                                                attributes: [.posixPermissions: 0o700])
        let temp = directory.appending(path: "\(UUID()).tmp")
        let fd = Darwin.open(temp.path, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0o600)
        guard fd >= 0 else { throw Self.invalid }
        Darwin.close(fd)
        defer { try? FileManager.default.removeItem(at: temp) }
        try Database(temp).write(previous: nil, next: next)
        guard link(temp.path, url.path) == 0 else { throw Self.conflict }
    }

    private func write(previous: Snapshot?, next: Snapshot) throws {
        try execute("BEGIN IMMEDIATE")
        do {
            if let previous {
                guard try read() == previous else { throw Self.conflict }
            } else {
                try execute("""
                    CREATE TABLE accounts (
                        id TEXT PRIMARY KEY COLLATE NOCASE, title TEXT NOT NULL, login TEXT NOT NULL,
                        password TEXT NOT NULL, category TEXT NOT NULL, otp TEXT NOT NULL
                    ) STRICT;
                    CREATE TABLE settings (
                        id INTEGER PRIMARY KEY CHECK(id=1), salt TEXT NOT NULL, admin_hash TEXT NOT NULL,
                        shortcuts TEXT NOT NULL, api_key TEXT NOT NULL
                    ) STRICT;
                    """)
            }
            let old = Dictionary(uniqueKeysWithValues: (previous?.entries ?? []).map { ($0.id, $0) })
            let retained = Set(next.entries.map(\.id))
            try statement("DELETE FROM accounts WHERE id=?") { stmt in
                for id in old.keys where !retained.contains(id) {
                    try run(stmt, [id.uuidString])
                }
            }
            // New rows appear first. Editing an existing account preserves its rowid.
            try statement("""
                INSERT INTO accounts(id,title,login,password,category,otp) VALUES(?,?,?,?,?,?)
                ON CONFLICT(id) DO UPDATE SET title=excluded.title, login=excluded.login,
                    password=excluded.password, category=excluded.category, otp=excluded.otp
                """) { stmt in
                for row in next.entries.reversed() where row != old[row.id] {
                    let config = try row.otp.map { try json($0) } ?? ""
                    try run(stmt, [row.id.uuidString, row.title, row.login, row.password, row.category, config])
                }
            }
            try statement("INSERT OR REPLACE INTO settings(id,salt,admin_hash,shortcuts,api_key) VALUES(1,?,?,?,?)") { stmt in
                try run(stmt, [next.salt, next.adminHash, json(next.shortcuts), next.apiKey ?? ""])
            }
            try execute("COMMIT")
        } catch {
            try? execute("ROLLBACK")
            throw error
        }
    }

    private func json(_ value: some Encodable) throws -> String {
        String(decoding: try JSONEncoder().encode(value), as: UTF8.self)
    }

    private func run(_ stmt: OpaquePointer, _ values: [String]) throws {
        for (index, value) in values.enumerated() {
            try check(sqlite3_bind_text(stmt, Int32(index + 1), value, -1, Self.transient))
        }
        guard try !step(stmt) else { throw Self.invalid }
        try check(sqlite3_reset(stmt))
    }
}
