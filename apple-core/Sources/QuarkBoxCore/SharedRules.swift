import Foundation

public struct SharedRulesConfig {
    public var hardsubFilenameRegex: String = "(?:内嵌|硬字幕|硬中|硬压|中英硬字|双语硬字|hardsub|hcsub|burned[\\s._\\-]?in|[\\s._\\-\\[]hc[\\s._\\-\\]])"
    public var letterboxDarkLum: Int = 18
    public var letterboxRowDarkLum: Int = 22
    public var letterboxStrokeLum: Int = 140
    public var letterboxMaxChannel: Int = 160
    public var minLetterboxTextRows: Int = 5
    public var stationarityThreshold: Double = 0.70
    public var maskChangeThreshold: Double = 0.15
    public var minRuntimeRatio: Double = 0.55
    public var maxRuntimeOverSec: Double = 90.0
    public var clusterTightSec: Double = 6.0
    public var clusterTightBonus: Int = 220
    public var clusterWideSec: Double = 15.0
    public var clusterWideBonus: Int = 80
    public var outlierSec: Double = 45.0
    public var outlierPenalty: Int = 180
    public var exactYearBonus: Int = 120
    public var chineseAliasMap: [String: String] = [
        "复联": "复仇者联盟",
        "钢炼": "钢之炼金术师",
        "权游": "权力的游戏"
    ]

    public init() {}
}

public enum SharedRules {
    public static let current: SharedRulesConfig = loadInternal()

    private static func findRulesUrl() -> URL? {
        if let resBundle = Bundle.main.resourceURL?.appendingPathComponent("QuarkBoxCore_QuarkBoxCore.bundle"),
           let u = Bundle(url: resBundle)?.url(forResource: "rules", withExtension: "json") {
            return u
        }
        let mainBundle = Bundle.main.bundleURL.appendingPathComponent("QuarkBoxCore_QuarkBoxCore.bundle")
        if let u = Bundle(url: mainBundle)?.url(forResource: "rules", withExtension: "json") {
            return u
        }
        if let u = Bundle.main.url(forResource: "rules", withExtension: "json") {
            return u
        }
        for b in Bundle.allBundles {
            if let u = b.url(forResource: "rules", withExtension: "json") {
                return u
            }
        }
        return nil
    }

    private static func loadInternal() -> SharedRulesConfig {
        var cfg = SharedRulesConfig()
        guard let url = findRulesUrl(),
              let data = try? Data(contentsOf: url),
              let root = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] else {
            return cfg
        }
        let hsRe = JsonHelper.str(root, "hardsubFilenameRegex")
        if !hsRe.isEmpty { cfg.hardsubFilenameRegex = hsRe }

        if let hs = JsonHelper.dict(root, "hardsubThresholds") {
            cfg.letterboxDarkLum = JsonHelper.intVal(hs, "letterboxDarkLum", cfg.letterboxDarkLum)
            cfg.letterboxRowDarkLum = JsonHelper.intVal(hs, "letterboxRowDarkLum", cfg.letterboxRowDarkLum)
            cfg.letterboxStrokeLum = JsonHelper.intVal(hs, "letterboxStrokeLum", cfg.letterboxStrokeLum)
            cfg.letterboxMaxChannel = JsonHelper.intVal(hs, "letterboxMaxChannel", cfg.letterboxMaxChannel)
            cfg.minLetterboxTextRows = JsonHelper.intVal(hs, "minLetterboxTextRows", cfg.minLetterboxTextRows)
            let st = JsonHelper.doubleVal(hs, "stationarityThreshold")
            if st > 0 { cfg.stationarityThreshold = st }
            let mc = JsonHelper.doubleVal(hs, "maskChangeThreshold")
            if mc > 0 { cfg.maskChangeThreshold = mc }
        }

        if let sub = JsonHelper.dict(root, "subtitleScoring") {
            let mr = JsonHelper.doubleVal(sub, "minRuntimeRatio")
            if mr > 0 { cfg.minRuntimeRatio = mr }
            let mo = JsonHelper.doubleVal(sub, "maxRuntimeOverSec")
            if mo > 0 { cfg.maxRuntimeOverSec = mo }
            let ct = JsonHelper.doubleVal(sub, "clusterTightSec")
            if ct > 0 { cfg.clusterTightSec = ct }
            cfg.clusterTightBonus = JsonHelper.intVal(sub, "clusterTightBonus", cfg.clusterTightBonus)
            let cw = JsonHelper.doubleVal(sub, "clusterWideSec")
            if cw > 0 { cfg.clusterWideSec = cw }
            cfg.clusterWideBonus = JsonHelper.intVal(sub, "clusterWideBonus", cfg.clusterWideBonus)
            let os = JsonHelper.doubleVal(sub, "outlierSec")
            if os > 0 { cfg.outlierSec = os }
            cfg.outlierPenalty = JsonHelper.intVal(sub, "outlierPenalty", cfg.outlierPenalty)
            cfg.exactYearBonus = JsonHelper.intVal(sub, "exactYearBonus", cfg.exactYearBonus)

            if let am = JsonHelper.dict(sub, "chineseAliasMap") {
                var map: [String: String] = [:]
                for (k, v) in am {
                    if let s = v as? String, !k.isEmpty, !s.isEmpty {
                        map[k] = s
                    }
                }
                if !map.isEmpty { cfg.chineseAliasMap = map }
            }
        }
        return cfg
    }
}
