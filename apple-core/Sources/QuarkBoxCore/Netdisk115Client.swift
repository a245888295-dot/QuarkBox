import Foundation

public enum Netdisk115Error: LocalizedError {
    case authExpired(String)
    case apiError(String)
    case network(String)

    public var errorDescription: String? {
        switch self {
        case .authExpired(let m): return m
        case .apiError(let m): return m
        case .network(let m): return m
        }
    }
}

public struct Qr115SessionInfo {
    public var uid: String = ""
    public var sign: String = ""
    public var time: Int64 = 0
    public var qrUrl: String = ""
    public var expiresAt: Int64 = 0

    public init(uid: String = "", sign: String = "", time: Int64 = 0, qrUrl: String = "", expiresAt: Int64 = 0) {
        self.uid = uid
        self.sign = sign
        self.time = time
        self.qrUrl = qrUrl
        self.expiresAt = expiresAt
    }
}

/// Pure-Swift standard 115 M115 payload cipher (1024-bit RSA PKCS#1 v1.5 + custom XOR transform)
/// matching open-source 115driver specification with zero external dependencies.
public enum M115Crypto {
    private static let xorKeySeed: [UInt8] = [
        0xf0, 0xe5, 0x69, 0xae, 0xbf, 0xdc, 0xbf, 0x8a,
        0x1a, 0x45, 0xe8, 0xbe, 0x7d, 0xa6, 0x73, 0xb8,
        0xde, 0x8f, 0xe7, 0xc4, 0x45, 0xda, 0x86, 0xc4,
        0x9b, 0x64, 0x8b, 0x14, 0x6a, 0xb4, 0xf1, 0xaa,
        0x38, 0x01, 0x35, 0x9e, 0x26, 0x69, 0x2c, 0x86,
        0x00, 0x6b, 0x4f, 0xa5, 0x36, 0x34, 0x62, 0xa6,
        0x2a, 0x96, 0x68, 0x18, 0xf2, 0x4a, 0xfd, 0xbd,
        0x6b, 0x97, 0x8f, 0x4d, 0x8f, 0x89, 0x13, 0xb7,
        0x6c, 0x8e, 0x93, 0xed, 0x0e, 0x0d, 0x48, 0x3e,
        0xd7, 0x2f, 0x88, 0xd8, 0xfe, 0xfe, 0x7e, 0x86,
        0x50, 0x95, 0x4f, 0xd1, 0xeb, 0x83, 0x26, 0x34,
        0xdb, 0x66, 0x7b, 0x9c, 0x7e, 0x9d, 0x7a, 0x81,
        0x32, 0xea, 0xb6, 0x33, 0xde, 0x3a, 0xa9, 0x59,
        0x34, 0x66, 0x3b, 0xaa, 0xba, 0x81, 0x60, 0x48,
        0xb9, 0xd5, 0x81, 0x9c, 0xf8, 0x6c, 0x84, 0x77,
        0xff, 0x54, 0x78, 0x26, 0x5f, 0xbe, 0xe8, 0x1e,
        0x36, 0x9f, 0x34, 0x80, 0x5c, 0x45, 0x2c, 0x9b,
        0x76, 0xd5, 0x1b, 0x8f, 0xcc, 0xc3, 0xb8, 0xf5
    ]

    private static let xorClientKey: [UInt8] = [
        0x78, 0x06, 0xad, 0x4c, 0x33, 0x86, 0x5d, 0x18,
        0x4c, 0x01, 0x3f, 0x46
    ]

    private static let modHex =
        "8686980c0f5a24c4b9d43020cd2c22703ff3f450756529058b1cf88f09b86021" +
        "36477198a6e2683149659bd122c33592fdb5ad47944ad1ea4d36c6b172aad633" +
        "8c3bb6ac6227502d010993ac967d1aef00f0c8e038de2e4d3bc2ec368af2e9f1" +
        "0a6f1eda4f7262f136420c07c331b871bf139f74f3010e3c4fe57df3afb71683"

    private static let keyLength = 128
    private static let limbCount = 33
    private static let rsaModLimbs: [UInt32] = fromBigEndianBytes(hexToBytes(modHex))

    private static func hexToBytes(_ hex: String) -> [UInt8] {
        let chars = Array(hex.utf8)
        var out: [UInt8] = []
        out.reserveCapacity(chars.count / 2)
        func hexVal(_ c: UInt8) -> UInt8 {
            if c >= 48 && c <= 57 { return c - 48 }
            if c >= 97 && c <= 102 { return c - 87 }
            if c >= 65 && c <= 70 { return c - 55 }
            return 0
        }
        var i = 0
        while i + 1 < chars.count {
            out.append((hexVal(chars[i]) << 4) | hexVal(chars[i + 1]))
            i += 2
        }
        return out
    }

    private static func fromBigEndianBytes(_ bytes: [UInt8]) -> [UInt32] {
        var limbs = [UInt32](repeating: 0, count: limbCount)
        let n = bytes.count
        for i in 0..<n {
            let limbIdx = i / 4
            if limbIdx < limbCount {
                limbs[limbIdx] |= UInt32(bytes[n - 1 - i]) << UInt32((i % 4) * 8)
            }
        }
        return limbs
    }

    private static func toBigEndianBytes(_ limbs: [UInt32]) -> [UInt8] {
        var raw: [UInt8] = []
        raw.reserveCapacity(limbCount * 4)
        for l in limbs {
            raw.append(UInt8(l & 0xff))
            raw.append(UInt8((l >> 8) & 0xff))
            raw.append(UInt8((l >> 16) & 0xff))
            raw.append(UInt8((l >> 24) & 0xff))
        }
        raw.reverse()
        var start = 0
        while start < raw.count - 1 && raw[start] == 0 {
            start += 1
        }
        return Array(raw[start...])
    }

    private static func cmpLimbs(_ a: [UInt32], _ b: [UInt32]) -> Int {
        for i in stride(from: limbCount - 1, through: 0, by: -1) {
            if a[i] != b[i] { return a[i] > b[i] ? 1 : -1 }
        }
        return 0
    }

    private static func subInPlace(_ a: inout [UInt32], _ b: [UInt32]) {
        var borrow: Int64 = 0
        for i in 0..<limbCount {
            let diff = Int64(a[i]) - Int64(b[i]) - borrow
            if diff < 0 {
                a[i] = UInt32(diff + (Int64(1) << 32))
                borrow = 1
            } else {
                a[i] = UInt32(diff)
                borrow = 0
            }
        }
    }

    private static func addMod(_ a: [UInt32], _ b: [UInt32], _ mod: [UInt32]) -> [UInt32] {
        var out = [UInt32](repeating: 0, count: limbCount)
        var carry: UInt64 = 0
        for i in 0..<limbCount {
            let s = UInt64(a[i]) + UInt64(b[i]) + carry
            out[i] = UInt32(s & 0xffffffff)
            carry = s >> 32
        }
        if cmpLimbs(out, mod) >= 0 {
            subInPlace(&out, mod)
        }
        return out
    }

    private static func mulMod(_ a: [UInt32], _ b: [UInt32], _ mod: [UInt32]) -> [UInt32] {
        var res = [UInt32](repeating: 0, count: limbCount)
        var base = a
        for i in 0..<1024 {
            if ((b[i >> 5] >> UInt32(i & 31)) & 1) != 0 {
                res = addMod(res, base, mod)
            }
            base = addMod(base, base, mod)
        }
        return res
    }

    private static func modPow65537(_ inputBytes: [UInt8]) -> [UInt8] {
        let mod = rsaModLimbs
        var base = fromBigEndianBytes(inputBytes)
        while cmpLimbs(base, mod) >= 0 {
            subInPlace(&base, mod)
        }
        var sq = base
        for _ in 0..<16 {
            sq = mulMod(sq, sq, mod)
        }
        return toBigEndianBytes(mulMod(sq, base, mod))
    }

    public static func generateKey() -> [UInt8] {
        (0..<16).map { _ in UInt8.random(in: 0...255) }
    }

    private static func xorDeriveKey(_ seed: [UInt8], size: Int) -> [UInt8] {
        var key = [UInt8](repeating: 0, count: size)
        for i in 0..<size {
            let s = UInt8((Int(seed[i]) + Int(xorKeySeed[size * i])) & 0xff)
            key[i] = s ^ xorKeySeed[size * (size - i - 1)]
        }
        return key
    }

    private static func xorTransform(_ data: inout [UInt8], offset: Int, length: Int, key: [UInt8]) {
        let keySize = key.count
        let mod = length % 4
        if mod > 0 {
            for i in 0..<mod {
                data[offset + i] ^= key[i % keySize]
            }
        }
        for i in mod..<length {
            data[offset + i] ^= key[(i - mod) % keySize]
        }
    }

    private static func reverseRange(_ data: inout [UInt8], offset: Int, length: Int) {
        var i = offset
        var j = offset + length - 1
        while i < j {
            let t = data[i]
            data[i] = data[j]
            data[j] = t
            i += 1
            j -= 1
        }
    }

    private static func rsaEncrypt(_ input: [UInt8]) -> [UInt8] {
        var out: [UInt8] = []
        var pos = 0
        while pos < input.count {
            let sliceSize = min(keyLength - 11, input.count - pos)
            let padSize = keyLength - sliceSize - 3
            var block = [UInt8](repeating: 0, count: keyLength)
            block[0] = 0
            block[1] = 2
            for i in 0..<padSize {
                block[2 + i] = UInt8.random(in: 1...255)
            }
            block[padSize + 2] = 0
            for i in 0..<sliceSize {
                block[padSize + 3 + i] = input[pos + i]
            }
            let enc = modPow65537(block)
            if enc.count < keyLength {
                out.append(contentsOf: [UInt8](repeating: 0, count: keyLength - enc.count))
            }
            out.append(contentsOf: enc)
            pos += sliceSize
        }
        return out
    }

    private static func rsaDecrypt(_ input: [UInt8]) -> [UInt8] {
        var out: [UInt8] = []
        var pos = 0
        while pos < input.count {
            let sliceSize = min(keyLength, input.count - pos)
            let chunk = Array(input[pos..<(pos + sliceSize)])
            let dec = modPow65537(chunk)
            if dec.count > 1 {
                for i in 1..<dec.count {
                    if dec[i] == 0 {
                        if i + 1 < dec.count {
                            out.append(contentsOf: dec[(i + 1)...])
                        }
                        break
                    }
                }
            }
            pos += sliceSize
        }
        return out
    }

    public static func encode(_ input: [UInt8], key: [UInt8]) -> String {
        var buf = [UInt8](repeating: 0, count: 16 + input.count)
        for i in 0..<16 { buf[i] = key[i] }
        for i in 0..<input.count { buf[16 + i] = input[i] }
        xorTransform(&buf, offset: 16, length: input.count, key: xorDeriveKey(key, size: 4))
        reverseRange(&buf, offset: 16, length: input.count)
        xorTransform(&buf, offset: 16, length: input.count, key: xorClientKey)
        return Data(rsaEncrypt(buf)).base64EncodedString()
    }

    public static func decode(_ b64Input: String, key: [UInt8]) throws -> [UInt8] {
        guard let raw = Data(base64Encoded: b64Input, options: .ignoreUnknownCharacters) else {
            throw Netdisk115Error.apiError("115 加密响应 Base64 无效")
        }
        let dec = rsaDecrypt([UInt8](raw))
        guard dec.count > 16 else {
            throw Netdisk115Error.apiError("115 解密响应长度无效")
        }
        let seed = Array(dec[0..<16])
        var output = Array(dec[16...])
        xorTransform(&output, offset: 0, length: output.count, key: xorDeriveKey(seed, size: 12))
        reverseRange(&output, offset: 0, length: output.count)
        xorTransform(&output, offset: 0, length: output.count, key: xorDeriveKey(key, size: 4))
        return output
    }
}

public final class Netdisk115Client {
    public static let ua115Browser = "Mozilla/5.0 115Browser/27.0.5.7"
    public static let referer115 = "https://115.com/"
    public static let origin115 = "https://115.com"

    private let store: AppStore
    private let session: URLSession
    private let cacheLock = NSLock()
    private var streamCache: [String: PlayStreamInfo] = [:]
    private var dlCache: [String: (url: String, cookie: String, exp: Int64)] = [:]
    private var lastReqMs: Int64 = 0

    public private(set) var cookie: String

    public init(store: AppStore) {
        self.store = store
        self.cookie = Self.normalizeCookie(store.config.cookies115)
        let cfg = URLSessionConfiguration.ephemeral
        cfg.timeoutIntervalForRequest = 25
        cfg.timeoutIntervalForResource = 60
        cfg.httpShouldSetCookies = false
        self.session = URLSession(configuration: cfg)
    }

    public var hasAuth: Bool {
        Self.hasEssentialCookies(cookie)
    }

    public func setCookie(_ raw: String, persist: Bool = true) {
        cookie = Self.normalizeCookie(raw)
        cacheLock.lock()
        streamCache.removeAll()
        dlCache.removeAll()
        cacheLock.unlock()
        if persist {
            store.config.cookies115 = cookie
            store.saveConfig()
        }
    }

    public func clearAuth() {
        cookie = ""
        cacheLock.lock()
        streamCache.removeAll()
        dlCache.removeAll()
        cacheLock.unlock()
        store.config.cookies115 = ""
        store.config.user115 = nil
        store.config.member115 = nil
        store.config.scanRoots.removeAll { $0.provider.lowercased() == "115" }
        store.saveConfig()
    }

    private func throttle(_ gapMs: Int64 = 260) async {
        let waitMs: Int64
        cacheLock.lock()
        let now = JsonHelper.nowMs()
        let target = lastReqMs + gapMs
        if target > now {
            waitMs = target - now
            lastReqMs = target
        } else {
            waitMs = 0
            lastReqMs = now
        }
        cacheLock.unlock()
        if waitMs > 0 {
            try? await Task.sleep(nanoseconds: UInt64(waitMs) * 1_000_000)
        }
    }

    /* ==================== QR Code Login (115 App) ==================== */

    public func startQrLogin() async throws -> Qr115SessionInfo {
        var req = URLRequest(url: URL(string: "https://qrcodeapi.115.com/api/1.0/web/1.0/token")!)
        req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
        req.setValue(Self.referer115, forHTTPHeaderField: "Referer")
        let (data, _) = try await session.data(for: req)
        let root = (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
        guard let d = JsonHelper.dict(root, "data") else {
            throw Netdisk115Error.apiError("获取 115 登录二维码令牌失败")
        }
        let uid = JsonHelper.str(d, "uid")
        let sign = JsonHelper.str(d, "sign")
        let time = JsonHelper.int64Val(d, "time")
        var qr = JsonHelper.str(d, "qrcode")
        if qr.isEmpty && !uid.isEmpty { qr = "https://115.com/scan/dg-\(uid)" }
        if uid.isEmpty || sign.isEmpty {
            throw Netdisk115Error.apiError("115 二维码数据不完整")
        }
        return Qr115SessionInfo(uid: uid, sign: sign, time: time, qrUrl: qr, expiresAt: JsonHelper.nowMs() + 5 * 60 * 1000)
    }

    public func pollQrLogin(_ sess: Qr115SessionInfo) async -> QrPollResult {
        var comps = URLComponents(string: "https://qrcodeapi.115.com/get/status/")!
        comps.queryItems = [
            URLQueryItem(name: "uid", value: sess.uid),
            URLQueryItem(name: "time", value: "\(sess.time)"),
            URLQueryItem(name: "sign", value: sess.sign),
            URLQueryItem(name: "_", value: "\(JsonHelper.nowMs())")
        ]
        var req = URLRequest(url: comps.url!)
        req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
        req.setValue(Self.referer115, forHTTPHeaderField: "Referer")

        do {
            let (data, _) = try await session.data(for: req)
            let root = (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
            let d = JsonHelper.dict(root, "data")
            let st = JsonHelper.intVal(d, "status", 0)
            switch st {
            case 0: return QrPollResult(status: "waiting", message: "请打开手机「115 App」扫一扫")
            case 1: return QrPollResult(status: "waiting", message: "已扫码，请在 115 App 中点击「确认登录」")
            case 2:
                let ck = try await exchangeQrCookie(uid: sess.uid)
                setCookie(ck, persist: true)
                _ = try? await validateAndSave()
                return QrPollResult(status: "success", message: "115 网盘登录成功！")
            case -1: return QrPollResult(status: "expired", message: "二维码已过期，请点击刷新")
            case -2: return QrPollResult(status: "failed", message: "已取消扫码登录，请刷新重试")
            default:
                if JsonHelper.intVal(root, "state", 1) == 0 {
                    return QrPollResult(status: "expired", message: "二维码已失效，请刷新")
                }
                return QrPollResult(status: "waiting", message: "等待扫码确认…")
            }
        } catch {
            return QrPollResult(status: "waiting", message: "等待手机 115 App 扫码…")
        }
    }

    private func exchangeQrCookie(uid: String) async throws -> String {
        var req = URLRequest(url: URL(string: "https://passportapi.115.com/app/1.0/web/1.0/login/qrcode")!)
        req.httpMethod = "POST"
        req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
        req.setValue(Self.referer115, forHTTPHeaderField: "Referer")
        req.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        let encodedUid = uid.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? uid
        req.httpBody = "account=\(encodedUid)&app=web".data(using: .utf8)

        let (data, resp) = try await session.data(for: req)
        var map: [String: String] = [:]
        if let http = resp as? HTTPURLResponse {
            for c in Self.extractSetCookiePairs(http) { map[c.0] = c.1 }
        }
        let root = (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
        if let ckDict = JsonHelper.dict(JsonHelper.dict(root, "data"), "cookie") {
            for (k, v) in ckDict {
                let s = "\(v)".trimmingCharacters(in: .whitespacesAndNewlines)
                if !s.isEmpty { map[k] = s }
            }
        }
        let merged = map.map { "\($0.key)=\($0.value)" }.joined(separator: "; ")
        if !Self.hasEssentialCookies(merged) {
            throw Netdisk115Error.apiError(JsonHelper.str(root, "message", "未获取到 115 登录凭据（UID/CID/SEID）"))
        }
        return merged
    }

    /* ==================== Auth Validation & Space Info ==================== */

    public func validateAndSave() async throws -> (QuarkUser, QuarkMember) {
        guard hasAuth else {
            throw Netdisk115Error.authExpired("请先登录 115 网盘账号（Cookie 需包含 UID/CID/SEID）")
        }
        var navReq = URLRequest(url: URL(string: "https://my.115.com/?ct=ajax&ac=nav")!)
        navReq.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
        navReq.setValue(Self.referer115, forHTTPHeaderField: "Referer")
        navReq.setValue(cookie, forHTTPHeaderField: "Cookie")

        let (navData, _) = try await session.data(for: navReq)
        let navRoot = (try? JSONSerialization.jsonObject(with: navData) as? [String: Any]) ?? [:]
        if !JsonHelper.boolVal(navRoot, "state", false) {
            throw Netdisk115Error.authExpired("115 登录已失效或 Cookie 无效，请重新登录")
        }
        let d = JsonHelper.dict(navRoot, "data")
        var nick = JsonHelper.str(d, "user_name")
        if nick.isEmpty { nick = JsonHelper.str(d, "nickname", "115 用户") }
        let avatar = JsonHelper.str(d, "face")
        let vip = JsonHelper.intVal(d, "vip", 0) > 0 ? "115 VIP" : ""

        var totalCap: Int64 = 0
        var usedCap: Int64 = 0
        if let idxUrl = URL(string: "https://webapi.115.com/files/index_info") {
            var idxReq = URLRequest(url: idxUrl)
            idxReq.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
            idxReq.setValue(Self.referer115, forHTTPHeaderField: "Referer")
            idxReq.setValue(cookie, forHTTPHeaderField: "Cookie")
            if let (idxData, _) = try? await session.data(for: idxReq),
               let idxRoot = try? JSONSerialization.jsonObject(with: idxData) as? [String: Any],
               let sp = JsonHelper.dict(JsonHelper.dict(idxRoot, "data"), "space_info") {
                totalCap = JsonHelper.int64Val(JsonHelper.dict(sp, "all_total"), "size")
                usedCap = JsonHelper.int64Val(JsonHelper.dict(sp, "all_use"), "size")
            }
        }

        let user = QuarkUser(nickname: nick, avatar: avatar, mobile: "", memberType: vip)
        let member = QuarkMember(memberType: vip, totalCapacity: totalCap, useCapacity: usedCap)
        store.config.cookies115 = cookie
        store.config.user115 = user
        store.config.member115 = member
        store.saveConfig()
        return (user, member)
    }

    /* ==================== Directory Listing ==================== */

    public func listDir(cid: String = "0") async throws -> [QuarkFileEntry] {
        guard hasAuth else { throw Netdisk115Error.authExpired("请先登录 115 网盘") }
        var out: [QuarkFileEntry] = []
        var offset = 0
        let limit = 200
        var useAps = false

        while true {
            await throttle(260)
            let base = useAps ? "https://aps.115.com/natsort/files.php" : "https://webapi.115.com/files"
            var comps = URLComponents(string: base)!
            comps.queryItems = [
                URLQueryItem(name: "aid", value: "1"),
                URLQueryItem(name: "cid", value: cid.isEmpty ? "0" : cid),
                URLQueryItem(name: "o", value: "user_ptime"),
                URLQueryItem(name: "asc", value: "0"),
                URLQueryItem(name: "offset", value: "\(offset)"),
                URLQueryItem(name: "show_dir", value: "1"),
                URLQueryItem(name: "limit", value: "\(limit)"),
                URLQueryItem(name: "natsort", value: "1"),
                URLQueryItem(name: "format", value: "json")
            ]
            var req = URLRequest(url: comps.url!)
            req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
            req.setValue(Self.referer115, forHTTPHeaderField: "Referer")
            req.setValue(Self.origin115, forHTTPHeaderField: "Origin")
            req.setValue(cookie, forHTTPHeaderField: "Cookie")

            let (data, _) = try await session.data(for: req)
            let root = (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
            let errNo = JsonHelper.intVal(root, "errNo", JsonHelper.intVal(root, "errno", 0))
            if !useAps && errNo == 20130827 {
                useAps = true
                continue
            }
            if !JsonHelper.boolVal(root, "state", false) {
                if errNo == 99 || errNo == 990001 {
                    throw Netdisk115Error.authExpired("115 登录已过期，请重新扫码或更新 Cookie")
                }
                let msg = JsonHelper.str(root, "error", JsonHelper.str(root, "message", "115 目录读取失败 (\(errNo))"))
                throw Netdisk115Error.apiError(msg)
            }

            let arr = JsonHelper.list(root, "data")
            let count = JsonHelper.intVal(root, "count", arr.count)
            for obj in arr {
                guard let item = obj as? [String: Any] else { continue }
                let fid = JsonHelper.str(item, "fid")
                let cidVal = JsonHelper.str(item, "cid")
                let isDir = fid.isEmpty && !cidVal.isEmpty
                let id = isDir ? cidVal : fid
                let name = JsonHelper.str(item, "n")
                if id.isEmpty || name.isEmpty { continue }
                out.append(QuarkFileEntry(
                    fid: id,
                    name: name,
                    size: JsonHelper.int64Val(item, "s"),
                    isDir: isDir,
                    category: 0,
                    updatedAt: JsonHelper.int64Val(item, "te", JsonHelper.int64Val(item, "t")) * 1000,
                    path: "",
                    provider: "115",
                    pickCode: JsonHelper.str(item, "pc")
                ))
            }
            offset += arr.count
            if arr.count < limit || offset >= count || arr.isEmpty { break }
        }
        return out
    }

    /* ==================== M115 Direct Download + Cloud HLS ==================== */

    public func getDownloadUrlWithCookie(pickCode: String, force: Bool = false) async throws -> (url: String, cookie: String) {
        guard hasAuth else { throw Netdisk115Error.authExpired("请先登录 115 网盘") }
        guard !pickCode.isEmpty else { throw Netdisk115Error.apiError("缺少 115 文件 pickcode") }

        cacheLock.lock()
        if !force, let cached = dlCache[pickCode], cached.exp > JsonHelper.nowMs() {
            cacheLock.unlock()
            return (cached.url, cached.cookie)
        }
        cacheLock.unlock()

        let pair: (url: String, cookie: String)
        if let chromeRes = try? await fetchChromeDownloadUrl(pickCode: pickCode) {
            pair = chromeRes
        } else {
            pair = try await fetchAndroidDownloadUrl(pickCode: pickCode)
        }

        cacheLock.lock()
        dlCache[pickCode] = (pair.url, pair.cookie, JsonHelper.nowMs() + 5 * 60 * 1000)
        cacheLock.unlock()
        return pair
    }

    private func fetchChromeDownloadUrl(pickCode: String) async throws -> (url: String, cookie: String) {
        await throttle(220)
        let key = M115Crypto.generateKey()
        let jsonData = try JSONSerialization.data(withJSONObject: ["pickcode": pickCode])
        let encoded = M115Crypto.encode([UInt8](jsonData), key: key)
        let t = Int64(Date().timeIntervalSince1970)

        var req = URLRequest(url: URL(string: "https://proapi.115.com/app/chrome/downurl?t=\(t)")!)
        req.httpMethod = "POST"
        req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
        req.setValue(Self.referer115, forHTTPHeaderField: "Referer")
        req.setValue(Self.origin115, forHTTPHeaderField: "Origin")
        req.setValue(cookie, forHTTPHeaderField: "Cookie")
        req.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        let formVal = encoded.addingPercentEncoding(withAllowedCharacters: Self.formAllowed) ?? encoded
        req.httpBody = "data=\(formVal)".data(using: .utf8)

        let (data, resp) = try await session.data(for: req)
        let mergedCookie = Self.mergeResponseCookies(base: cookie, resp: resp)
        let root = (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
        if !JsonHelper.boolVal(root, "state", false) {
            let errNo = JsonHelper.intVal(root, "errno", JsonHelper.intVal(root, "errNo", 0))
            if errNo == 99 || errNo == 990001 { throw Netdisk115Error.authExpired("115 登录已过期，请重新登录") }
            throw Netdisk115Error.apiError(JsonHelper.str(root, "msg", JsonHelper.str(root, "message", "115 获取原画直链失败")))
        }
        let encData = JsonHelper.str(root, "data")
        let decBytes = try M115Crypto.decode(encData, key: key)
        let decObj = (try? JSONSerialization.jsonObject(with: Data(decBytes)) as? [String: Any]) ?? [:]
        for (_, v) in decObj {
            guard let entry = v as? [String: Any] else { continue }
            var u = JsonHelper.str(JsonHelper.dict(entry, "url"), "url")
            if u.isEmpty { u = JsonHelper.str(entry, "url") }
            if u.hasPrefix("http://") || u.hasPrefix("https://") {
                return (u, mergedCookie)
            }
        }
        throw Netdisk115Error.apiError("115 原画直链地址解析为空")
    }

    private func fetchAndroidDownloadUrl(pickCode: String) async throws -> (url: String, cookie: String) {
        await throttle(220)
        let key = M115Crypto.generateKey()
        let jsonData = try JSONSerialization.data(withJSONObject: ["pick_code": pickCode])
        let encoded = M115Crypto.encode([UInt8](jsonData), key: key)

        var req = URLRequest(url: URL(string: "https://proapi.115.com/android/2.0/ufile/download")!)
        req.httpMethod = "POST"
        req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
        req.setValue(Self.referer115, forHTTPHeaderField: "Referer")
        req.setValue(cookie, forHTTPHeaderField: "Cookie")
        req.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        let formVal = encoded.addingPercentEncoding(withAllowedCharacters: Self.formAllowed) ?? encoded
        req.httpBody = "data=\(formVal)".data(using: .utf8)

        let (data, resp) = try await session.data(for: req)
        let mergedCookie = Self.mergeResponseCookies(base: cookie, resp: resp)
        let root = (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
        if !JsonHelper.boolVal(root, "state", false) {
            throw Netdisk115Error.apiError(JsonHelper.str(root, "msg", "115 备用下载接口失败"))
        }
        let decBytes = try M115Crypto.decode(JsonHelper.str(root, "data"), key: key)
        let decObj = (try? JSONSerialization.jsonObject(with: Data(decBytes)) as? [String: Any]) ?? [:]
        var u = JsonHelper.str(decObj, "url")
        if u.isEmpty { u = JsonHelper.str(JsonHelper.dict(decObj, "url"), "url") }
        if u.hasPrefix("http://") || u.hasPrefix("https://") {
            return (u, mergedCookie)
        }
        throw Netdisk115Error.apiError("115 备用直链为空")
    }

    public func getPlayStream(pickCode: String, prefer: String = "auto", forceRefresh: Bool = false) async throws -> PlayStreamInfo {
        guard hasAuth else { throw Netdisk115Error.authExpired("请先登录 115 网盘") }
        let effPrefer = (prefer.isEmpty || prefer.lowercased() == "auto")
            ? (store.config.preferOriginalStream ? "raw" : "auto")
            : prefer
        let cacheKey = "\(pickCode):\(effPrefer)"
        cacheLock.lock()
        if !forceRefresh, let cached = streamCache[cacheKey], cached.expiresAt > JsonHelper.nowMs() {
            cacheLock.unlock()
            return cached
        }
        cacheLock.unlock()

        var variants: [VideoVariant] = []

        // 1. Original direct link (preserves embedded MKV subs, multi-audio, Dolby Vision / HDR)
        if let dl = try? await getDownloadUrlWithCookie(pickCode: pickCode, force: forceRefresh) {
            variants.append(VideoVariant(
                resolution: "raw",
                url: dl.url,
                format: "direct",
                userAgent: Self.ua115Browser,
                cookie: dl.cookie,
                referer: Self.referer115
            ))
        }

        // 2. Cloud HLS M3U8 transcode variants
        if let vUrl = URL(string: "https://webapi.115.com/files/video?pickcode=\(pickCode)&share_id=0&local=1") {
            await throttle(200)
            var req = URLRequest(url: vUrl)
            req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
            req.setValue(Self.referer115, forHTTPHeaderField: "Referer")
            req.setValue(cookie, forHTTPHeaderField: "Cookie")
            if let (data, _) = try? await session.data(for: req),
               let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
                for obj in JsonHelper.list(root, "video_url") {
                    guard let vo = obj as? [String: Any] else { continue }
                    let u = JsonHelper.str(vo, "url")
                    if !u.hasPrefix("http") { continue }
                    let def = JsonHelper.intVal(vo, "definition")
                    let h = JsonHelper.intVal(vo, "height")
                    let w = JsonHelper.intVal(vo, "width")
                    let res = Self.map115Def(def, height: h)
                    if !variants.contains(where: { $0.resolution == res }) {
                        variants.append(VideoVariant(
                            resolution: res,
                            url: u,
                            width: w,
                            height: h,
                            format: "m3u8",
                            userAgent: Self.ua115Browser,
                            cookie: cookie,
                            referer: Self.referer115
                        ))
                    }
                }
            }
        }

        guard !variants.isEmpty else {
            throw Netdisk115Error.apiError("无法获取 115 视频播放地址，请确认账号登录状态及原画/播放权限")
        }

        let rank: [String: Int] = ["raw": 7, "direct": 7, "original": 7, "4k": 6, "2k": 5, "super": 4, "high": 3, "normal": 2, "low": 1]
        variants.sort { (rank[$0.resolution.lowercased()] ?? 0) > (rank[$1.resolution.lowercased()] ?? 0) }

        let picked: VideoVariant
        if effPrefer.lowercased() == "raw" || effPrefer.lowercased() == "direct" || effPrefer.lowercased() == "original" || effPrefer.lowercased() == "auto" {
            picked = variants.first(where: { $0.resolution == "raw" }) ?? variants[0]
        } else {
            picked = variants.first(where: { $0.resolution.caseInsensitiveCompare(effPrefer) == .orderedSame }) ?? variants[0]
        }

        let info = PlayStreamInfo(
            fid: pickCode,
            selected: picked,
            all: variants,
            defaultResolution: picked.resolution,
            expiresAt: JsonHelper.nowMs() + 5 * 60 * 1000
        )
        cacheLock.lock()
        streamCache[cacheKey] = info
        cacheLock.unlock()
        return info
    }

    public func downloadSubtitleToLocal(_ sub: SubtitleTrack) async throws -> URL {
        let key = "115_\(sub.fid)"
        if let cached = store.getCachedSubtitleUrl(fid: key, fileName: sub.name) {
            return cached
        }
        let pc = sub.pickCode.isEmpty ? sub.fid : sub.pickCode
        let dl = try await getDownloadUrlWithCookie(pickCode: pc)
        guard let url = URL(string: dl.url) else { throw Netdisk115Error.network("115 字幕链接无效") }
        var req = URLRequest(url: url)
        req.setValue(Self.ua115Browser, forHTTPHeaderField: "User-Agent")
        req.setValue(Self.referer115, forHTTPHeaderField: "Referer")
        if !dl.cookie.isEmpty { req.setValue(dl.cookie, forHTTPHeaderField: "Cookie") }
        let (data, resp) = try await session.data(for: req)
        if let http = resp as? HTTPURLResponse, http.statusCode >= 400 {
            throw Netdisk115Error.apiError("115 字幕下载失败（HTTP \(http.statusCode)）")
        }
        return store.saveSubtitleUtf8(fid: key, fileName: sub.name, rawData: data)
    }

    /* ==================== Helpers ==================== */

    private static let formAllowed: CharacterSet = {
        var cs = CharacterSet.alphanumerics
        cs.insert(charactersIn: "-._~")
        return cs
    }()

    private static func map115Def(_ def: Int, height: Int) -> String {
        if def == 100 || height >= 2000 { return "4k" }
        if def == 5 || height >= 1400 { return "2k" }
        if def == 4 || def == 3 || height >= 1000 { return "super" }
        if def == 2 || height >= 700 { return "high" }
        if def == 1 { return "normal" }
        return "high"
    }

    private static func normalizeCookie(_ raw: String) -> String {
        var s = raw.replacingOccurrences(of: "\r", with: " ")
            .replacingOccurrences(of: "\n", with: " ")
            .trimmingCharacters(in: .whitespacesAndNewlines)
        if s.lowercased().hasPrefix("cookie:") {
            s = String(s.dropFirst(7)).trimmingCharacters(in: .whitespacesAndNewlines)
        }
        return s
    }

    private static func hasEssentialCookies(_ c: String) -> Bool {
        c.contains("UID=") && (c.contains("CID=") || c.contains("SEID=") || c.contains("KID="))
    }

    private static func extractSetCookiePairs(_ http: HTTPURLResponse) -> [(String, String)] {
        guard let url = http.url else { return [] }
        let headers = http.allHeaderFields.reduce(into: [String: String]()) { res, kv in
            res["\(kv.key)"] = "\(kv.value)"
        }
        let cookies = HTTPCookie.cookies(withResponseHeaderFields: headers, for: url)
        return cookies.map { ($0.name, $0.value) }
    }

    private static func mergeResponseCookies(base: String, resp: URLResponse) -> String {
        var map: [String: String] = [:]
        for part in base.split(separator: ";") {
            let trimmed = part.trimmingCharacters(in: .whitespaces)
            if let eq = trimmed.firstIndex(of: "=") {
                let k = String(trimmed[..<eq]).trimmingCharacters(in: .whitespaces)
                let v = String(trimmed[trimmed.index(after: eq)...]).trimmingCharacters(in: .whitespaces)
                if !k.isEmpty && !v.isEmpty { map[k] = v }
            }
        }
        if let http = resp as? HTTPURLResponse {
            for (k, v) in extractSetCookiePairs(http) where !k.isEmpty && !v.isEmpty {
                map[k] = v
            }
        }
        return map.map { "\($0.key)=\($0.value)" }.joined(separator: "; ")
    }
}
