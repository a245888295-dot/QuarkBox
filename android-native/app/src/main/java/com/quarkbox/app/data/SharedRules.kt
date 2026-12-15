package com.quarkbox.app.data

import android.content.Context
import org.json.JSONObject

data class SharedRulesConfig(
    val hardsubFilenameRegex: String = """(?:内嵌|硬字幕|硬中|硬压|中英硬字|双语硬字|hardsub|hcsub|burned[\s._\-]?in|[\s._\-\[]hc[\s._\-\]])""",
    val letterboxDarkLum: Int = 18,
    val letterboxRowDarkLum: Int = 22,
    val letterboxStrokeLum: Int = 140,
    val letterboxMaxChannel: Int = 160,
    val minLetterboxTextRows: Int = 5,
    val stationarityThreshold: Double = 0.70,
    val maskChangeThreshold: Double = 0.15,
    val minRuntimeRatio: Double = 0.55,
    val maxRuntimeOverSec: Double = 90.0,
    val clusterTightSec: Double = 6.0,
    val clusterTightBonus: Int = 220,
    val clusterWideSec: Double = 15.0,
    val clusterWideBonus: Int = 80,
    val outlierSec: Double = 45.0,
    val outlierPenalty: Int = 180,
    val exactYearBonus: Int = 120,
    val chineseAliasMap: Map<String, String> = mapOf(
        "复联" to "复仇者联盟",
        "钢炼" to "钢之炼金术师",
        "权游" to "权力的游戏"
    )
)

object SharedRules {
    @Volatile
    var current: SharedRulesConfig = SharedRulesConfig()
        private set

    fun init(context: Context) {
        runCatching {
            val text = context.assets.open("rules.json").bufferedReader(Charsets.UTF_8).use { it.readText() }
            loadFromJson(text)
        }
    }

    fun loadFromJson(jsonText: String) {
        runCatching {
            val root = JSONObject(jsonText)
            val base = SharedRulesConfig()
            val hs = root.optJSONObject("hardsubThresholds")
            val sub = root.optJSONObject("subtitleScoring")
            val aliasObj = sub?.optJSONObject("chineseAliasMap")
            val aliasMap = LinkedHashMap<String, String>()
            if (aliasObj != null) {
                val keys = aliasObj.keys()
                while (keys.hasNext()) {
                    val k = keys.next()
                    val v = aliasObj.optString(k, "")
                    if (k.isNotBlank() && v.isNotBlank()) aliasMap[k] = v
                }
            }
            current = SharedRulesConfig(
                hardsubFilenameRegex = root.optString("hardsubFilenameRegex", base.hardsubFilenameRegex).ifBlank { base.hardsubFilenameRegex },
                letterboxDarkLum = hs?.optInt("letterboxDarkLum", base.letterboxDarkLum) ?: base.letterboxDarkLum,
                letterboxRowDarkLum = hs?.optInt("letterboxRowDarkLum", base.letterboxRowDarkLum) ?: base.letterboxRowDarkLum,
                letterboxStrokeLum = hs?.optInt("letterboxStrokeLum", base.letterboxStrokeLum) ?: base.letterboxStrokeLum,
                letterboxMaxChannel = hs?.optInt("letterboxMaxChannel", base.letterboxMaxChannel) ?: base.letterboxMaxChannel,
                minLetterboxTextRows = hs?.optInt("minLetterboxTextRows", base.minLetterboxTextRows) ?: base.minLetterboxTextRows,
                stationarityThreshold = hs?.optDouble("stationarityThreshold", base.stationarityThreshold)?.takeIf { !it.isNaN() && it > 0 } ?: base.stationarityThreshold,
                maskChangeThreshold = hs?.optDouble("maskChangeThreshold", base.maskChangeThreshold)?.takeIf { !it.isNaN() && it > 0 } ?: base.maskChangeThreshold,
                minRuntimeRatio = sub?.optDouble("minRuntimeRatio", base.minRuntimeRatio)?.takeIf { !it.isNaN() && it > 0 } ?: base.minRuntimeRatio,
                maxRuntimeOverSec = sub?.optDouble("maxRuntimeOverSec", base.maxRuntimeOverSec)?.takeIf { !it.isNaN() && it > 0 } ?: base.maxRuntimeOverSec,
                clusterTightSec = sub?.optDouble("clusterTightSec", base.clusterTightSec)?.takeIf { !it.isNaN() && it > 0 } ?: base.clusterTightSec,
                clusterTightBonus = sub?.optInt("clusterTightBonus", base.clusterTightBonus) ?: base.clusterTightBonus,
                clusterWideSec = sub?.optDouble("clusterWideSec", base.clusterWideSec)?.takeIf { !it.isNaN() && it > 0 } ?: base.clusterWideSec,
                clusterWideBonus = sub?.optInt("clusterWideBonus", base.clusterWideBonus) ?: base.clusterWideBonus,
                outlierSec = sub?.optDouble("outlierSec", base.outlierSec)?.takeIf { !it.isNaN() && it > 0 } ?: base.outlierSec,
                outlierPenalty = sub?.optInt("outlierPenalty", base.outlierPenalty) ?: base.outlierPenalty,
                exactYearBonus = sub?.optInt("exactYearBonus", base.exactYearBonus) ?: base.exactYearBonus,
                chineseAliasMap = if (aliasMap.isNotEmpty()) aliasMap else base.chineseAliasMap
            )
        }
    }
}
