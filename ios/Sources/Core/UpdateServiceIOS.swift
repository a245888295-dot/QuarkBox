import Foundation
import UIKit
import QuarkBoxCore

public struct AppUpdateInfo: Identifiable, Equatable {
    public var id: String { tagName + ":" + latestVersion }
    public let currentVersion: String
    public let latestVersion: String
    public let tagName: String
    public let releaseName: String
    public let releaseNotes: String
    public let htmlUrl: String
    public let assetName: String
    public let assetUrl: String
    public let assetSize: Int64
    public let hasUpdate: Bool
    public let source: String
}

public enum UpdateServiceIOS {
    public static let fallbackVersion = "2.1.0"
    public static let repoUrl = "https://github.com/hongyanmo/QuarkBox"
    private static let latestApiUrl = "https://api.github.com/repos/hongyanmo/QuarkBox/releases/latest"
    private static let listApiUrl = "https://api.github.com/repos/hongyanmo/QuarkBox/releases?per_page=10"
    private static let webLatestUrl = "https://github.com/hongyanmo/QuarkBox/releases/latest"
    private static let cdnPrimaryUrl = "https://cdn.jsdelivr.net/gh/hongyanmo/QuarkBox@main/release-manifest.json"
    private static let cdnMirrorUrl = "https://fastly.jsdelivr.net/gh/hongyanmo/QuarkBox@main/release-manifest.json"

    public static var currentVersion: String {
        if let v = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String, !v.isEmpty {
            return v
        }
        return fallbackVersion
    }

    private static func makeRequest(url: URL, timeout: TimeInterval = 18, githubApi: Bool = false) -> URLRequest {
        var req = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalAndRemoteCacheData, timeoutInterval: timeout)
        req.setValue("QuarkBox-iOS/\(currentVersion)", forHTTPHeaderField: "User-Agent")
        req.setValue("no-cache, no-store", forHTTPHeaderField: "Cache-Control")
        req.setValue("no-cache", forHTTPHeaderField: "Pragma")
        if githubApi {
            req.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
            req.setValue("2022-11-28", forHTTPHeaderField: "X-GitHub-Api-Version")
        }
        return req
    }

    public static func checkForUpdate() async throws -> AppUpdateInfo {
        var stageErrors: [String] = []

        // Stage 1 (Primary): GitHub Web redirect + expanded_assets HTML (zero REST API rate limit)
        do {
            return try await fetchViaGitHubWeb()
        } catch {
            stageErrors.append("web:\(error.localizedDescription)")
        }

        // Stage 2: Mainland-friendly CDN manifest fallback
        do {
            return try await fetchViaCdnManifest()
        } catch {
            stageErrors.append("cdn:\(error.localizedDescription)")
        }

        // Stage 3 (Last resort): GitHub Releases List/Latest API
        do {
            return try await fetchViaGitHubApi()
        } catch {
            stageErrors.append("api:\(error.localizedDescription)")
        }

        if stageErrors.contains(where: { $0.contains("403") }) {
            throw QuarkError.network("暂时无法连接更新服务器（网络受限或 GitHub 接口限流），请稍后重试或前往发布页手动检查")
        }
        throw QuarkError.network("暂时无法连接更新服务器，请检查网络或代理后重试")
    }

    private static func fetchViaGitHubApi() async throws -> AppUpdateInfo {
        guard let latestURL = URL(string: latestApiUrl), let listURL = URL(string: listApiUrl) else {
            throw QuarkError.network("更新检查地址无效")
        }

        let (listData, listResp) = try await URLSession.shared.data(for: makeRequest(url: listURL, githubApi: true))
        let listStatus = (listResp as? HTTPURLResponse)?.statusCode ?? 0
        if (200..<300).contains(listStatus),
           let arr = try JSONSerialization.jsonObject(with: listData) as? [[String: Any]],
           let picked = pickLatestRelease(arr) {
            return picked
        } else if listStatus != 404 && !(200..<300).contains(listStatus) {
            throw QuarkError.network("GitHub 接口返回 HTTP \(listStatus)")
        }

        let (data, resp) = try await URLSession.shared.data(for: makeRequest(url: latestURL, githubApi: true))
        let status = (resp as? HTTPURLResponse)?.statusCode ?? 0
        guard (200..<300).contains(status),
              let dict = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw QuarkError.network("GitHub 接口返回 HTTP \(status)")
        }
        return parseRelease(dict, source: "github-api-latest")
    }

    private static func fetchViaGitHubWeb() async throws -> AppUpdateInfo {
        guard let webURL = URL(string: webLatestUrl) else {
            throw QuarkError.network("更新页面地址无效")
        }
        var req = makeRequest(url: webURL, githubApi: false)
        req.setValue("text/html,application/xhtml+xml", forHTTPHeaderField: "Accept")
        let (_, resp) = try await URLSession.shared.data(for: req)
        let httpResp = resp as? HTTPURLResponse
        let status = httpResp?.statusCode ?? 0
        guard (200..<300).contains(status) else {
            throw QuarkError.network("GitHub 页面返回 HTTP \(status)")
        }
        let tag = httpResp?.url?.lastPathComponent ?? ""
        guard !tag.isEmpty, tag.lowercased() != "latest", tag.lowercased() != "releases" else {
            throw QuarkError.network("未从 GitHub 页面解析到最新标签")
        }

        let encodedTag = tag.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) ?? tag
        var html = ""
        if let expURL = URL(string: "\(repoUrl)/releases/expanded_assets/\(encodedTag)") {
            var expReq = makeRequest(url: expURL, githubApi: false)
            expReq.setValue("text/html", forHTTPHeaderField: "Accept")
            if let (expData, expResp) = try? await URLSession.shared.data(for: expReq),
               let expStatus = (expResp as? HTTPURLResponse)?.statusCode,
               (200..<300).contains(expStatus) {
                html = String(data: expData, encoding: .utf8) ?? ""
            }
        }
        return parseExpandedAssetsHtml(tag: tag, html: html)
    }

    private static func fetchViaCdnManifest() async throws -> AppUpdateInfo {
        var lastErr: Error?
        for urlStr in [cdnPrimaryUrl, cdnMirrorUrl] {
            guard let url = URL(string: urlStr) else { continue }
            do {
                let (data, resp) = try await URLSession.shared.data(for: makeRequest(url: url, timeout: 12, githubApi: false))
                let status = (resp as? HTTPURLResponse)?.statusCode ?? 0
                guard (200..<300).contains(status) else {
                    lastErr = QuarkError.network("CDN manifest HTTP \(status)")
                    continue
                }
                if let dict = try JSONSerialization.jsonObject(with: data) as? [String: Any] {
                    let info = parseRelease(dict, source: "cdn-mirror")
                    if !info.latestVersion.isEmpty { return info }
                }
            } catch {
                lastErr = error
            }
        }
        throw lastErr ?? QuarkError.network("CDN 更新源不可用")
    }

    public static func pickLatestRelease(_ arr: [[String: Any]]) -> AppUpdateInfo? {
        var best: AppUpdateInfo?
        var bestPublished = ""
        for dict in arr {
            let isDraft = (dict["draft"] as? Bool) ?? false
            let isPre = (dict["prerelease"] as? Bool) ?? false
            if isDraft || isPre { continue }
            let cand = parseRelease(dict, source: "github-api")
            if cand.latestVersion.isEmpty { continue }
            let pub = (dict["published_at"] as? String) ?? ""
            if best == nil {
                best = cand
                bestPublished = pub
                continue
            }
            let cmp = compareSemver(cand.latestVersion, best!.latestVersion)
            if cmp > 0 || (cmp == 0 && pub > bestPublished) {
                best = cand
                bestPublished = pub
            }
        }
        return best
    }

    public static func parseExpandedAssetsHtml(tag: String, html: String) -> AppUpdateInfo {
        var assets: [[String: Any]] = []
        var seen = Set<String>()
        if !html.isEmpty,
           let regex = try? NSRegularExpression(pattern: "href=\"(/hongyanmo/QuarkBox/releases/download/[^\"]+)\"", options: [.caseInsensitive]) {
            let ns = html as NSString
            for m in regex.matches(in: html, range: NSRange(location: 0, length: ns.length)) {
                guard m.numberOfRanges >= 2 else { continue }
                let relPath = ns.substring(with: m.range(at: 1))
                let lowerKey = relPath.lowercased()
                if seen.contains(lowerKey) { continue }
                seen.insert(lowerKey)
                let rawName = (relPath as NSString).lastPathComponent
                let name = rawName.removingPercentEncoding ?? rawName
                assets.append([
                    "name": name,
                    "browser_download_url": "https://github.com" + relPath,
                    "size": 0
                ])
            }
        }
        let encodedTag = tag.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) ?? tag
        let dict: [String: Any] = [
            "tag_name": tag,
            "name": "QuarkBox \(tag)",
            "body": "",
            "html_url": "\(repoUrl)/releases/tag/\(encodedTag)",
            "assets": assets
        ]
        return parseRelease(dict, source: "github-web")
    }

    public static func parseRelease(_ dict: [String: Any], source: String = "") -> AppUpdateInfo {
        let cur = currentVersion
        let tagName = (dict["tag_name"] as? String) ?? ""
        let relName = ((dict["name"] as? String) ?? "").isEmpty ? tagName : ((dict["name"] as? String) ?? tagName)
        let notes = (dict["body"] as? String) ?? ""
        let htmlUrl = ((dict["html_url"] as? String) ?? "").isEmpty ? "\(repoUrl)/releases" : ((dict["html_url"] as? String) ?? "")

        var ipaAsset: [String: Any]?
        var iosZipAsset: [String: Any]?
        if let assets = dict["assets"] as? [[String: Any]] {
            for a in assets {
                let n = (a["name"] as? String) ?? ""
                let lo = n.lowercased()
                let u = (a["browser_download_url"] as? String) ?? ""
                if u.isEmpty { continue }
                if lo.hasSuffix(".ipa") {
                    if ipaAsset == nil || lo.contains("ios") || lo.contains("native") {
                        ipaAsset = a
                    }
                } else if lo.contains("ios") && lo.hasSuffix(".zip") && iosZipAsset == nil {
                    iosZipAsset = a
                }
            }
        }

        let chosen = ipaAsset ?? iosZipAsset
        let chosenName = (chosen?["name"] as? String) ?? ""
        let chosenUrl = (chosen?["browser_download_url"] as? String) ?? ""
        let chosenSize = (chosen?["size"] as? NSNumber)?.int64Value ?? 0

        let latest = extractVersion(tagName)
            ?? extractVersion(chosenName)
            ?? tagName.trimmingCharacters(in: CharacterSet(charactersIn: "vV "))
        let hasUpdate = !latest.isEmpty && compareSemver(latest, cur) > 0

        return AppUpdateInfo(
            currentVersion: cur,
            latestVersion: latest.isEmpty ? cur : latest,
            tagName: tagName,
            releaseName: relName,
            releaseNotes: notes,
            htmlUrl: htmlUrl,
            assetName: chosenName,
            assetUrl: chosenUrl,
            assetSize: chosenSize,
            hasUpdate: hasUpdate,
            source: source
        )
    }

    @MainActor
    public static func openReleasePage(_ urlString: String) {
        if let url = URL(string: urlString) {
            UIApplication.shared.open(url)
        }
    }

    public static func extractVersion(_ s: String) -> String? {
        guard !s.isEmpty,
              let re = try? NSRegularExpression(pattern: "(?:^|[^a-zA-Z0-9])v?(\\d+\\.\\d+(?:\\.\\d+)?)", options: [.caseInsensitive])
        else { return nil }
        let ns = s as NSString
        let matches = re.matches(in: s, range: NSRange(location: 0, length: ns.length))
        guard let last = matches.last, last.numberOfRanges >= 2 else { return nil }
        return ns.substring(with: last.range(at: 1))
    }

    public static func compareSemver(_ a: String, _ b: String) -> Int {
        var ca = a.trimmingCharacters(in: .whitespacesAndNewlines)
        if ca.hasPrefix("v") || ca.hasPrefix("V") { ca.removeFirst() }
        if let dash = ca.firstIndex(of: "-") { ca = String(ca[..<dash]) }
        var cb = b.trimmingCharacters(in: .whitespacesAndNewlines)
        if cb.hasPrefix("v") || cb.hasPrefix("V") { cb.removeFirst() }
        if let dash = cb.firstIndex(of: "-") { cb = String(cb[..<dash]) }
        let pa = ca.split(separator: ".").compactMap { Int($0) }
        let pb = cb.split(separator: ".").compactMap { Int($0) }
        let n = max(pa.count, pb.count)
        for i in 0..<n {
            let va = i < pa.count ? pa[i] : 0
            let vb = i < pb.count ? pb[i] : 0
            if va != vb { return va > vb ? 1 : -1 }
        }
        return 0
    }
}
