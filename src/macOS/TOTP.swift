import CryptoKit
import Foundation

struct TOTP: Codable, Equatable {
    enum Algorithm: String, Codable { case SHA1, SHA256, SHA512 }
    let seed: Data
    var algorithm: Algorithm = .SHA1
    var digits = 6
    var period = 30
    var issuer = ""
    var label = ""

    var isValid: Bool {
        (10...320).contains(seed.count) && [6, 8].contains(digits) && (1...86400).contains(period)
    }

    func remaining(at time: Int64) -> Int { period - Int(time % Int64(period)) }

    func code(at time: Int64) -> String {
        let key = SymmetricKey(data: seed)
        var counter = (time / Int64(period)).bigEndian
        let message = withUnsafeBytes(of: &counter) { Data($0) }
        let digest: [UInt8]
        switch algorithm {
        case .SHA1: digest = Array(HMAC<Insecure.SHA1>.authenticationCode(for: message, using: key))
        case .SHA256: digest = Array(HMAC<SHA256>.authenticationCode(for: message, using: key))
        case .SHA512: digest = Array(HMAC<SHA512>.authenticationCode(for: message, using: key))
        }
        let offset = Int(digest[digest.count - 1] & 15)
        let value = digest[offset..<(offset + 4)].reduce(0) { ($0 << 8) | Int($1) } & 0x7fffffff
        return String(format: "%0*d", digits, value % (digits == 6 ? 1_000_000 : 100_000_000))
    }

    private static let invalid = QiError("请检查 Base32 密钥（至少 16 字符）或 TOTP 链接。")

    private static func decode(_ source: String) throws -> Data {
        let input = source.filter { !" \t\r\n-".contains($0) }
        guard input.utf8.allSatisfy({ $0 < 128 }) else { throw invalid }
        let core = input.uppercased().prefix { $0 != "=" }
        guard (16...512).contains(core.count), [0, 2, 4, 5, 7].contains(core.count % 8),
              input.dropFirst(core.count).allSatisfy({ $0 == "=" }),
              input.count == core.count || input.count == (core.count + 7) / 8 * 8 else { throw invalid }
        let alphabet = Array("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".utf8)
        var bytes = Data()
        var buffer = 0
        var bits = 0
        for character in core.utf8 {
            guard let n = alphabet.firstIndex(of: character) else { throw invalid }
            buffer = (buffer << 5) | n
            bits += 5
            if bits >= 8 {
                bits -= 8
                bytes.append(UInt8(buffer >> bits))
                buffer &= (1 << bits) - 1
            }
        }
        guard buffer == 0 else { throw invalid }
        return bytes
    }

    private static func unescape(_ value: Substring) throws -> String {
        guard let text = value.replacingOccurrences(of: "+", with: " ").removingPercentEncoding,
              !text.hasControl else { throw invalid }
        return text
    }

    static func parse(_ text: String) throws -> TOTP {
        let input = text.trimmed
        guard input.utf16.count <= 4096 else { throw invalid }
        if !input.contains("://") { return TOTP(seed: try decode(input)) }
        let prefix = "otpauth://totp/"
        guard input.lowercased().hasPrefix(prefix), !input.contains("#") else {
            throw QiError("仅支持标准 TOTP 绑定链接。")
        }
        let fields = input.dropFirst(prefix.count).split(separator: "?", maxSplits: 1, omittingEmptySubsequences: false)
        guard fields.count == 2, !fields[0].contains("/") else { throw invalid }
        let label = try unescape(fields[0]).components(separatedBy: ":").map(\.trimmed)
        guard label.count <= 2, !label.contains("") else { throw invalid }
        var options = [String: String]()
        for pair in fields[1].split(separator: "&", omittingEmptySubsequences: false) {
            let parts = pair.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
            guard parts.count == 2 else { throw invalid }
            let name = try unescape(parts[0]).lowercased()
            guard ["secret", "issuer", "algorithm", "digits", "period"].contains(name), options[name] == nil else {
                throw QiError("绑定链接中有重复或不支持的参数。")
            }
            options[name] = try unescape(parts[1])
        }
        let issuer = options["issuer"] ?? (label.count == 2 ? label[0] : "")
        guard label.count != 2 || label[0] == issuer else { throw QiError("绑定链接中的发行方不一致。") }
        let periodText = options["period"] ?? "30"
        guard let algorithm = Algorithm(rawValue: (options["algorithm"] ?? "SHA1").uppercased()),
              let digits = ["6": 6, "8": 8][options["digits"] ?? "6"],
              let period = Int(periodText), (1...86400).contains(period), String(period) == periodText else {
            throw QiError("支持 SHA1、SHA256、SHA512，6 或 8 位，周期 1 至 86400 秒。")
        }
        return TOTP(seed: try decode(options["secret"] ?? ""), algorithm: algorithm, digits: digits,
                    period: period, issuer: issuer, label: label.last ?? "")
    }
}
