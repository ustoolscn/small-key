import CoreImage
import XCTest
@testable import SmallKey

final class FeatureTests: XCTestCase {
    private let seed = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"

    func testRFC6238() throws {
        let times: [Int64] = [59, 1111111109, 1111111111, 1234567890, 2000000000, 20000000000]
        let vectors = [
            ("SHA1", seed, "94287082 07081804 14050471 89005924 69279037 65353130"),
            ("SHA256", seed + "GEZDGNBVGY3TQOJQGEZA====", "46119246 68084774 67062674 91819424 90698825 77737706"),
            ("SHA512", seed + seed + seed + "GEZDGNA=", "90693936 25091201 99943326 93441116 38618901 47863826")
        ]
        for (algorithm, secret, codes) in vectors {
            let uri = "otpauth://totp/TEST:qa?secret=\(secret)&digits=8&issuer=TEST&algorithm=\(algorithm)"
            let otp = try TOTP.parse(uri)
            XCTAssertEqual(times.map(otp.code).joined(separator: " "), codes)
            XCTAssertEqual(otp.issuer, "TEST")
            XCTAssertEqual(otp.label, "qa")
        }
        let otp = try TOTP.parse(seed.lowercased())
        XCTAssertEqual(otp.code(at: 59), "287082")
        XCTAssertEqual(otp.remaining(at: 59), 1)
        XCTAssertEqual(otp.remaining(at: 60), 30)
    }

    func testRejectInvalidBindings() throws {
        let uri = "otpauth://totp/Test:account?secret=" + seed
        for value in ["abcd", "https://example.invalid", "otpauth://hotp/x?secret=" + seed,
                      uri + "&issuer=other", uri + "&algorithm=MD5", uri + "&digits=7", uri + "&digits=6&digits=8",
                      uri + "&period=0", uri + "&period=86401", uri + "&unexpected=123", uri + "&secret=" + seed] {
            XCTAssertThrowsError(try TOTP.parse(value))
        }
    }

    func testSyntheticQR() throws {
        func image(_ text: String) throws -> CGImage {
            let filter = try XCTUnwrap(CIFilter(name: "CIQRCodeGenerator"))
            filter.setValue(Data(text.utf8), forKey: "inputMessage")
            let qr = try XCTUnwrap(filter.outputImage).transformed(by: .init(scaleX: 8, y: 8))
            let extent = qr.extent.insetBy(dx: -48, dy: -48)
            let frame = qr.composited(over: CIImage(color: .white).cropped(to: extent))
            return try XCTUnwrap(CIContext().createCGImage(frame, from: extent))
        }
        let qr = try image("otpauth://totp/qa?secret=\(seed)&digits=8")
        XCTAssertEqual(try QRCode.read(qr).code(at: 59), "94287082")
        let url = try image("https://example.invalid")
        XCTAssertThrowsError(try QRCode.read(url))
    }

    func testOfflineOrganizer() throws {
        let input = "密码：T^/&!+{v},X@4，账号：qa01@example.invalid，备注：虚构研发组\n备注=虚构财务组 密码=Kz={x}[]_()7! 账号=user09"
        let local = try Organizer.local(Organizer.split(input))
        XCTAssertEqual(local.count, 2)
        XCTAssertEqual(local[0].password, "T^/&!+{v},X@4")
        XCTAssertEqual(local[1].login, "user09")
        XCTAssertEqual(local[1].password, "Kz={x}[]_()7!")
        let mixed = try Organizer.local(Organizer.split("仓库 qa12@example.invalid XX^!{}a\nabc@example.invalid 客服 P+%!?a"))
        XCTAssertEqual(mixed.count, 2)
        XCTAssertEqual(mixed[1].title, "客服")
        let quoted = try Organizer.local(Organizer.split("账号：test 密码=\" 备注: ab! ,  \""))
        XCTAssertEqual(quoted.first?.password, " 备注: ab! ,  ")
        XCTAssertThrowsError(try Organizer.split("密码:"))
    }

    func testRemoteMetadataOnlyAndStrictResponse() throws {
        let pieces = try Organizer.split("密码：X2+synthetic!，账号：qa01@example.invalid，备注：虚构研发组")
        let request = try DeepSeek.request(pieces, key: "synthetic-123")
        XCTAssertEqual(request.url?.absoluteString, "https://api.deepseek.com/chat/completions")
        XCTAssertEqual(request.value(forHTTPHeaderField: "Authorization"), "Bearer synthetic-123")
        let body = String(decoding: try XCTUnwrap(request.httpBody), as: UTF8.self)
        for part in pieces { XCTAssertFalse(body.contains(part.raw)) }
        XCTAssertFalse(body.contains("synthetic-123"))
        XCTAssertThrowsError(try DeepSeek.validateKey("secret123\n"))
        func parse(_ record: String, finish: String = "stop") throws -> [Entry] {
            let content = "{\"records\":[\(record)]}"
            let choice: [String: Any] = ["finish_reason": finish, "message": ["content": content]]
            return try DeepSeek.parse(JSONSerialization.data(withJSONObject: ["choices": [choice]]), pieces: pieces)
        }
        let valid = #"{"note":[3],"login":2,"password":1}"#
        XCTAssertEqual(try parse(valid).first?.password, "X2+synthetic!")
        XCTAssertThrowsError(try parse(valid, finish: "length"))
        for id in ["2", "99", "0", "true", "1.0", #""raw""#, "null"] {
            XCTAssertThrowsError(try parse(valid.replacingOccurrences(of: ":1", with: ":" + id)))
        }
        XCTAssertThrowsError(try parse(#"{"note":[3],"login":1,"password":2}"#))
        XCTAssertThrowsError(try parse(#"{"note":[],"login":2,"password":1}"#))
    }
}
