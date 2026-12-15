import Foundation

enum Organizer {
    enum Role: String { case none, note, login, password }
    enum Shape: String { case word, mail, number, mixed, han }

    // Keep user input out of all encodable types at the network boundary.
    struct Piece {
        let line: Int
        let role: Role
        let raw: String
        var shape: Shape {
            if raw.contains("@") && raw.contains(".") { return .mail }
            if raw.allSatisfy(\.isNumber) { return .number }
            if raw.contains(where: { "\u{4e00}"..."\u{9fff}" ~= $0 }) { return .han }
            return raw.allSatisfy { $0.isLetter || $0.isNumber } ? .word : .mixed
        }
    }

    private static let marker = try! NSRegularExpression(
        pattern: #"(?<![a-z0-9])(?:(备注|名称|用途|平台|网站|应用|站点|note|title|site)|(登录账号|登录名|用户名|帐号|账号|账户|手机号|手机|邮箱|account|username|user|login|email)|(登录密码|密码|口令|密钥|password|pass|pwd))\s*(?:[:：=]|是|为|\s)\s*"#,
        options: .caseInsensitive)
    private static let token = try! NSRegularExpression(pattern: #""[^"]*"|“[^”]*”|‘[^’]*’|[^\s，,、；;]+"#)
    private static let quoted = try! NSRegularExpression(pattern: #""[^"]*"|“[^”]*”|‘[^’]*’"#)

    static func split(_ input: String) throws -> [Piece] {
        guard !input.trimmed.isEmpty else { throw QiError("请先输入要整理的文字。") }
        guard input.utf16.count <= 24_000 else { throw QiError("内容过长，请分批整理。") }
        var pieces = [Piece]()
        let lines = input.replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\r", with: "\n")
        for (index, line) in lines.components(separatedBy: "\n").enumerated() {
            let text = line.trimmed as NSString
            func append(_ raw: String, role: Role) throws {
                var value = raw.trimmed
                if value.count >= 2 && ["\"\"", "“”", "‘’"].contains(String(value.prefix(1) + value.suffix(1))) {
                    value = String(value.dropFirst().dropLast())
                }
                guard !value.isEmpty else { throw QiError("有标签缺少内容，请补全后重试。") }
                guard pieces.count < 180 else { throw QiError("一次最多整理 180 个片段。") }
                pieces.append(Piece(line: index + 1, role: role, raw: value))
            }
            let range = NSRange(location: 0, length: text.length)
            let quotes = quoted.matches(in: text as String, range: range).map(\.range)
            let markers = marker.matches(in: text as String, range: range).filter { match in
                !quotes.contains { NSLocationInRange(match.range.location, $0) }
            }
            let prefix = text.substring(to: markers.first?.range.location ?? text.length)
            for match in token.matches(in: prefix, range: NSRange(location: 0, length: prefix.utf16.count)) {
                let word = (prefix as NSString).substring(with: match.range)
                if !["|", "-", "—"].contains(word) { try append(word, role: .none) }
            }
            for (i, match) in markers.enumerated() {
                let start = NSMaxRange(match.range)
                let end = i + 1 < markers.count ? markers[i + 1].range.location : text.length
                var value = text.substring(with: NSRange(location: start, length: end - start)).trimmed
                if end < text.length, let last = value.last, "，,；;、|".contains(last) { value.removeLast() }
                let role: Role = match.range(at: 1).location != NSNotFound ? .note :
                    (match.range(at: 2).location != NSNotFound ? .login : .password)
                try append(value, role: role)
            }
        }
        guard !pieces.isEmpty else { throw QiError("请检查账号和密码内容。") }
        return pieces
    }

    static func local(_ pieces: [Piece]) -> [Entry] {
        var drafts = [Entry]()
        var group = [Piece]()
        for piece in pieces {
            let complete = group.contains { $0.role == .login } && group.contains { $0.role == .password }
            let unlabeled = group.allSatisfy { $0.role == .none }
            let repeated = piece.role != .none && group.contains { $0.role == piece.role }
            let newLine = piece.line != group.last?.line
            if repeated || (newLine && ((complete && piece.role != .note) || (unlabeled && group.count >= 2)))
                || (group.count >= 3 && unlabeled && piece.role == .none) {
                drafts.append(guess(group))
                group.removeAll()
            }
            group.append(piece)
        }
        if !group.isEmpty { drafts.append(guess(group)) }
        return drafts
    }

    private static func guess(_ group: [Piece]) -> Entry {
        var free = group.filter { $0.role == .none }
        func take(_ predicate: (Piece) -> Bool = { _ in true }) -> String? {
            guard let index = free.firstIndex(where: predicate) else { return nil }
            return free.remove(at: index).raw
        }
        var note = group.first { $0.role == .note }?.raw
        var login = group.first { $0.role == .login }?.raw
        var password = group.first { $0.role == .password }?.raw
        if login == nil { login = take { $0.shape == .mail || ($0.shape == .number && $0.raw.count >= 10) } }
        if note == nil, free.count > (login == nil ? 1 : 0) + (password == nil ? 1 : 0) {
            note = take { $0.shape == .han } ?? take { $0.shape == .word } ?? take()
        }
        if password == nil, free.count > 1 { password = take { $0.shape == .mixed } }
        if login == nil { login = take() }
        if password == nil { password = take() }
        let title = ([note].compactMap { $0 } + free.map(\.raw)).joined(separator: " ")
        return Entry(title: title, login: login ?? "", password: password ?? "")
    }
}

enum DeepSeek {
    private final class NoRedirect: NSObject, URLSessionTaskDelegate {
        func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                        newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
            completionHandler(nil)
        }
    }

    static func validateKey(_ key: String) throws {
        guard key.range(of: #"\A[A-Za-z0-9._\-]{8,512}\z"#, options: .regularExpression) != nil else {
            throw QiError("请检查 API Key 格式。")
        }
    }

    static func request(_ pieces: [Organizer.Piece], key: String) throws -> URLRequest {
        try validateKey(key)
        let descriptors: [[String: Any]] = pieces.enumerated().map { i, piece in
            ["id": i + 1, "line": piece.line, "label": piece.role.rawValue, "shape": piece.shape.rawValue]
        }
        let prompt = #"按片段行号、顺序、标签和类型划分登录记录。只返回 json 对象。示例 {"records":[{"note":[1],"login":2,"password":3}]}。字段值只能是整数编号，note 可为空数组。每个编号必须且只能使用一次，严格遵守 label，none 表示未标记。禁止编造。"#
        let metadata = try JSONSerialization.data(withJSONObject: descriptors)
        let body: [String: Any] = [
            "model": "deepseek-flash", "thinking": ["type": "disabled"],
            "response_format": ["type": "json_object"], "max_tokens": 4096, "stream": false,
            "messages": [["role": "system", "content": prompt],
                         ["role": "user", "content": String(decoding: metadata, as: UTF8.self)]]
        ]
        var request = URLRequest(url: URL(string: "https://api.deepseek.com/chat/completions")!, timeoutInterval: 25)
        request.httpMethod = "POST"
        request.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization")
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.httpBody = try JSONSerialization.data(withJSONObject: body)
        return request
    }

    static func parse(_ data: Data, pieces: [Organizer.Piece]) throws -> [Entry] {
        let invalid = QiError("返回的分组或编号无效。请检查原文或改用本地拆分。")
        typealias Object = [String: Any]
        guard data.count <= 131_072,
              let outer = try? JSONSerialization.jsonObject(with: data) as? Object,
              let choices = outer["choices"] as? [Object], choices.count == 1,
              choices[0]["finish_reason"] as? String == "stop",
              let message = choices[0]["message"] as? Object, let content = message["content"] as? String,
              let body = try? JSONSerialization.jsonObject(with: Data(content.utf8)) as? Object, body.count == 1,
              let records = body["records"] as? [Object], !records.isEmpty else { throw invalid }
        var used = Set<Int>()
        func take(_ value: Any?, role: Organizer.Role) throws -> String {
            guard let number = value as? NSNumber, CFGetTypeID(number) != CFBooleanGetTypeID(),
                  !CFNumberIsFloatType(number), let id = number as? Int,
                  id > 0, id <= pieces.count, used.insert(id).inserted else { throw invalid }
            let piece = pieces[id - 1]
            guard piece.role == .none || piece.role == role else { throw invalid }
            return piece.raw
        }
        let drafts = try records.map { record in
            guard record.count == 3, let ids = record["note"] as? [Any] else { throw invalid }
            return try Entry(title: ids.map { try take($0, role: .note) }.joined(separator: " "),
                             login: take(record["login"], role: .login), password: take(record["password"], role: .password))
        }
        guard used.count == pieces.count else { throw invalid }
        return drafts
    }

    static func online(_ pieces: [Organizer.Piece], key: String) async throws -> [Entry] {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.urlCache = nil
        config.urlCredentialStorage = nil
        config.timeoutIntervalForResource = 25
        let session = URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        let (bytes, response) = try await session.bytes(for: request(pieces, key: key))
        guard let http = response as? HTTPURLResponse, (200..<300).contains(http.statusCode) else {
            throw QiError("DeepSeek 请求失败。请检查密钥、额度或网络。")
        }
        var data = Data()
        for try await byte in bytes {
            guard data.count < 131_072 else { throw QiError("响应过大，已停止。") }
            data.append(byte)
        }
        return try parse(data, pieces: pieces)
    }
}
