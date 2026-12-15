import Foundation
import CommonCrypto

struct QiError: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}

extension String {
    var trimmed: String { trimmingCharacters(in: .whitespacesAndNewlines) }
    var hasControl: Bool { unicodeScalars.contains { CharacterSet.controlCharacters.contains($0) } }
}

struct Entry: Identifiable, Equatable {
    var id = UUID()
    var title = ""
    var login = ""
    var password = ""
    var category = ""
    var otp: TOTP?

    func validated() throws -> Entry {
        var value = self
        value.title = title.trimmed
        value.login = login.trimmed
        value.category = category.trimmed == "未分类" ? "" : category.trimmed
        guard !value.title.hasControl, !value.login.hasControl, !password.hasControl,
              value.title.utf16.count <= 200, value.login.utf16.count <= 512, password.utf16.count <= 1024 else {
            throw QiError("请用单行内容。备注最多 200 字，账号 512 字，密码 1024 字。")
        }
        guard value.category.utf16.count <= 40, !value.category.hasControl, value.category != "全部分类" else {
            throw QiError("分类限 40 个字，不能叫「全部分类」。")
        }
        if let otp {
            guard otp.isValid, !value.title.isEmpty || !value.login.isEmpty else {
                throw QiError("请检查验证器参数，并填写备注或账号。")
            }
        } else if value.login.isEmpty || password.isEmpty {
            throw QiError("请填写账号和密码，或绑定验证器。")
        }
        return value
    }

    var hasPassword: Bool { !password.isEmpty }
    var hasOTP: Bool { otp != nil }
    var name: String { title.isEmpty ? login : title }

    func matches(query: String, category filter: String?) -> Bool {
        guard filter == nil || category == filter else { return false }
        let term = query.trimmed
        return term.isEmpty || title.localizedCaseInsensitiveContains(term) || login.localizedCaseInsensitiveContains(term)
    }
}

final class Vault {
    private let file: URL
    private var state: Snapshot?

    var entries: [Entry] { state?.entries ?? [] }
    var shortcuts: [Action: Shortcut] { state?.shortcuts ?? [:] }
    var hasAPIKey: Bool { state?.apiKey != nil }
    var needsSetup: Bool { !FileManager.default.fileExists(atPath: file.path) }

    init(directory: URL = URL.applicationSupportDirectory.appending(path: "SmallKey")) {
        file = directory.appending(path: "accounts.sqlite3")
    }

    // The administrator password only gates access to the app.
    private static func adminHash(_ password: String, salt: String) throws -> String {
        guard !password.trimmed.isEmpty else { throw QiError("请输入管理员密码。") }
        let saltBytes = Array(salt.utf8)
        var bytes = [UInt8](repeating: 0, count: 32)
        let status = CCKeyDerivationPBKDF(CCPBKDFAlgorithm(kCCPBKDF2), password, password.utf8.count,
                                        saltBytes, saltBytes.count, CCPseudoRandomAlgorithm(kCCPRFHmacAlgSHA256),
                                        600_000, &bytes, 32)
        guard status == kCCSuccess else { throw QiError("无法验证管理员密码。") }
        return Data(bytes).base64EncodedString()
    }

    func create(password: String) throws {
        guard needsSetup else { throw QiError("已有账号库，请重新打开小密。") }
        let salt = UUID().uuidString
        let initial = try Snapshot(salt: salt, adminHash: Self.adminHash(password, salt: salt))
        try Database.save(file, previous: nil, next: initial)
        state = initial
    }

    func unlock(password: String) throws {
        lock()
        let saved = try Database.load(file)
        guard try Self.adminHash(password, salt: saved.salt) == saved.adminHash else {
            throw QiError("管理员密码不正确。")
        }
        state = saved
    }

    func lock() {
        state = nil
    }

    func apiKey() throws -> String {
        guard let value = state?.apiKey else { throw QiError("请先设置 DeepSeek API Key。") }
        return value
    }

    func setAPIKey(_ value: String?) throws {
        if let value { try DeepSeek.validateKey(value) }
        try commit { $0.apiKey = value }
    }

    func setShortcuts(_ bindings: [Action: Shortcut]) throws {
        try Shortcut.validate(bindings)
        try commit { $0.shortcuts = bindings }
    }

    func update(_ id: UUID, with draft: Entry) throws {
        guard let index = entries.firstIndex(where: { $0.id == id }) else { throw QiError("找不到原记录。") }
        var replacement = draft
        replacement.id = id
        if replacement.password.isEmpty { replacement.password = entries[index].password }
        try commit { $0.entries[index] = try replacement.validated() }
    }

    @discardableResult
    func insert(_ drafts: [Entry]) throws -> UUID {
        guard let first = drafts.first else { throw QiError("请先添加记录。") }
        let values = try drafts.map { try $0.validated() }
        try commit { next in
            next.entries.insert(contentsOf: values, at: 0)
            guard Set(next.entries.map(\.id)).count == next.entries.count else { throw QiError("记录已经保存。") }
        }
        return first.id
    }

    func delete(_ id: UUID) throws {
        try commit { $0.entries.removeAll { $0.id == id } }
    }

    private func commit(_ edit: (inout Snapshot) throws -> Void) throws {
        guard var next = state else { throw QiError("请先解锁小密。") }
        try edit(&next)
        try Database.save(file, previous: state, next: next)
        state = next
    }
}
