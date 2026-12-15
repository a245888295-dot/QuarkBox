package com.quarkbox.app.data

import java.nio.ByteBuffer
import java.nio.charset.Charset
import java.nio.charset.CodingErrorAction
import java.nio.charset.StandardCharsets

data class SubtitleSpan(
    val text: String,
    val colorArgb: Int? = null,
    val bold: Boolean = false,
    val italic: Boolean = false,
    val fontSizeScale: Float = 1f
)

data class SubtitleCue(
    val startMs: Long,
    val endMs: Long,
    val text: String,
    val spans: List<SubtitleSpan> = emptyList(),
    val alignment: Int = 2 // ASS \an1..9: 1..3 bottom, 4..6 middle, 7..9 top
)

private data class AssStyleDef(
    val primaryColor: Int? = null,
    val bold: Boolean = false,
    val italic: Boolean = false,
    val fontSize: Float = 0f,
    val alignment: Int = 2
)

/**
 * Bulletproof Chinese & bilingual subtitle decoder and SRT/ASS/SSA/VTT parser.
 * Handles UTF-8 (with/without BOM), UTF-16 LE/BE (with/without BOM), GB18030/GBK,
 * and repairs Latin-1 double-encoded GBK mojibake (e.g. "¿ìµã»ï¼Æ").
 */
object SubtitleDecoder {

    private val charsetGb18030: Charset by lazy {
        runCatching { Charset.forName("GB18030") }
            .recoverCatching { Charset.forName("GBK") }
            .getOrDefault(StandardCharsets.UTF_8)
    }

    private val charsetIso88591: Charset = StandardCharsets.ISO_8859_1

    fun decodeBytes(buf: ByteArray): String {
        if (buf.isEmpty()) return ""

        // 1. BOM checks
        if (buf.size >= 3 &&
            (buf[0].toInt() and 0xFF) == 0xEF &&
            (buf[1].toInt() and 0xFF) == 0xBB &&
            (buf[2].toInt() and 0xFF) == 0xBF
        ) {
            return repairLatin1Mojibake(String(buf, 3, buf.size - 3, StandardCharsets.UTF_8))
        }
        if (buf.size >= 2 &&
            (buf[0].toInt() and 0xFF) == 0xFF &&
            (buf[1].toInt() and 0xFF) == 0xFE
        ) {
            return String(buf, 2, buf.size - 2, StandardCharsets.UTF_16LE)
        }
        if (buf.size >= 2 &&
            (buf[0].toInt() and 0xFF) == 0xFE &&
            (buf[1].toInt() and 0xFF) == 0xFF
        ) {
            return String(buf, 2, buf.size - 2, StandardCharsets.UTF_16BE)
        }

        // 2. BOM-less UTF-16 LE / BE detection via NUL byte distribution
        val checkLen = minOf(buf.size, 4096)
        var nulEven = 0
        var nulOdd = 0
        for (i in 0 until checkLen) {
            if (buf[i].toInt() == 0) {
                if ((i and 1) == 0) nulEven++ else nulOdd++
            }
        }
        if (nulOdd > checkLen / 8 && nulEven < nulOdd / 4) {
            return String(buf, StandardCharsets.UTF_16LE)
        }
        if (nulEven > checkLen / 8 && nulOdd < nulEven / 4) {
            return String(buf, StandardCharsets.UTF_16BE)
        }

        // 3. Strict UTF-8 decode first
        val strictUtf8 = runCatching {
            val dec = StandardCharsets.UTF_8.newDecoder()
                .onMalformedInput(CodingErrorAction.REPORT)
                .onUnmappableCharacter(CodingErrorAction.REPORT)
            dec.decode(ByteBuffer.wrap(buf)).toString()
        }.getOrNull()

        if (strictUtf8 != null) {
            return repairLatin1Mojibake(strictUtf8)
        }

        // 4. Fallback to GB18030 / GBK (classic Chinese subtitle encoding)
        return runCatching { String(buf, charsetGb18030) }
            .getOrElse { String(buf, StandardCharsets.UTF_8) }
    }

    fun repairLatin1Mojibake(text: String): String {
        if (text.isEmpty()) return text
        var cjk = 0
        var latinExt = 0
        val limit = minOf(text.length, 16000)
        for (i in 0 until limit) {
            val c = text[i]
            if (c in '\u4E00'..'\u9FFF') cjk++
            else if (c in '\u00A1'..'\u00FF') latinExt++
        }
        if (cjk < 5 && latinExt >= 24) {
            val candidate = runCatching {
                val latinBytes = text.toByteArray(charsetIso88591)
                String(latinBytes, charsetGb18030)
            }.getOrNull()
            if (candidate != null) {
                var candCjk = 0
                var candRep = 0
                val cLim = minOf(candidate.length, 16000)
                for (i in 0 until cLim) {
                    val c = candidate[i]
                    if (c in '\u4E00'..'\u9FFF') candCjk++
                    else if (c == '\uFFFD') candRep++
                }
                if (candCjk > latinExt / 4 && candRep < candCjk / 5) {
                    return candidate
                }
            }
        }
        return text
    }

    /* ==================== SRT / VTT / ASS / SSA Parser ==================== */

    private val timeRangeRegex = Regex(
        """(\d{1,2}:)?(\d{1,2}):(\d{1,2})[.,](\d{1,3})\s*-->\s*(\d{1,2}:)?(\d{1,2}):(\d{1,2})[.,](\d{1,3})"""
    )
    private val assTagRegex = Regex("""\{[^}]*\}""")
    private val htmlTagRegex = Regex("""</?(?:font|b|i|u|c|s|ruby|rt|span|div)[^>]*>""", RegexOption.IGNORE_CASE)

    fun parseCues(rawText: String, extHint: String = ""): List<SubtitleCue> {
        val text = rawText.replace("\r\n", "\n").replace("\r", "\n").trimStart('\uFEFF')
        if (text.isBlank()) return emptyList()
        val ext = extHint.lowercase()
        val looksAss = ext == "ass" || ext == "ssa" ||
            text.contains("[Events]", ignoreCase = true) && text.contains("Dialogue:", ignoreCase = true)
        val cues = if (looksAss) parseAss(text) else parseSrtOrVtt(text)
        return cues.sortedBy { it.startMs }
    }

    private fun parseSrtOrVtt(text: String): List<SubtitleCue> {
        val out = ArrayList<SubtitleCue>(512)
        val blocks = text.split(Regex("""\n{2,}"""))
        for (block in blocks) {
            val lines = block.lines().map { it.trimEnd() }.filter { it.isNotBlank() }
            if (lines.isEmpty()) continue
            val timeIdx = lines.indexOfFirst { it.contains("-->") }
            if (timeIdx < 0) continue
            val match = timeRangeRegex.find(lines[timeIdx]) ?: continue
            val startMs = parseTimestampParts(
                match.groupValues[1],
                match.groupValues[2],
                match.groupValues[3],
                match.groupValues[4]
            )
            val endMs = parseTimestampParts(
                match.groupValues[5],
                match.groupValues[6],
                match.groupValues[7],
                match.groupValues[8]
            )
            if (endMs <= startMs) continue
            val bodyLines = lines.subList(timeIdx + 1, lines.size)
            val cleaned = cleanCaptionText(bodyLines.joinToString("\n"))
            if (cleaned.isNotEmpty()) {
                out.add(SubtitleCue(startMs, endMs, cleaned))
            }
        }
        return out
    }

    private fun parseAss(text: String): List<SubtitleCue> {
        val out = ArrayList<SubtitleCue>(512)
        val styles = HashMap<String, AssStyleDef>()
        var sNameCol = 0; var sFontSizeCol = 2; var sColorCol = 3; var sBoldCol = 7; var sItalicCol = 8; var sAlignCol = 18
        var inStyles = false

        var startCol = 1
        var endCol = 2
        var styleCol = 3
        var textCol = 9
        var inEvents = false

        for (rawLine in text.lineSequence()) {
            val line = rawLine.trim()
            if (line.isEmpty() || line.startsWith(";")) continue
            if (line.startsWith("[")) {
                inStyles = line.equals("[V4+ Styles]", ignoreCase = true) || line.equals("[V4 Styles]", ignoreCase = true)
                inEvents = line.equals("[Events]", ignoreCase = true)
                continue
            }
            if (inStyles) {
                if (line.startsWith("Format:", ignoreCase = true)) {
                    val cols = line.substringAfter(':').split(',').map { it.trim().lowercase() }
                    cols.indexOf("name").takeIf { it >= 0 }?.let { sNameCol = it }
                    cols.indexOf("fontsize").takeIf { it >= 0 }?.let { sFontSizeCol = it }
                    cols.indexOf("primarycolour").takeIf { it >= 0 }?.let { sColorCol = it }
                    cols.indexOf("bold").takeIf { it >= 0 }?.let { sBoldCol = it }
                    cols.indexOf("italic").takeIf { it >= 0 }?.let { sItalicCol = it }
                    cols.indexOf("alignment").takeIf { it >= 0 }?.let { sAlignCol = it }
                } else if (line.startsWith("Style:", ignoreCase = true)) {
                    val cols = line.substringAfter(':').split(',').map { it.trim() }
                    val sName = cols.getOrNull(sNameCol)?.lowercase() ?: continue
                    val fSize = cols.getOrNull(sFontSizeCol)?.toFloatOrNull() ?: 0f
                    val color = parseAssColor(cols.getOrNull(sColorCol))
                    val bold = (cols.getOrNull(sBoldCol)?.toIntOrNull() ?: 0) != 0
                    val italic = (cols.getOrNull(sItalicCol)?.toIntOrNull() ?: 0) != 0
                    val align = (cols.getOrNull(sAlignCol)?.toIntOrNull() ?: 2).coerceIn(1, 9)
                    styles[sName] = AssStyleDef(color, bold, italic, fSize, align)
                }
                continue
            }
            if (!inEvents) continue
            if (line.startsWith("Format:", ignoreCase = true)) {
                val cols = line.substringAfter(':').split(',').map { it.trim().lowercase() }
                cols.indexOf("start").takeIf { it >= 0 }?.let { startCol = it }
                cols.indexOf("end").takeIf { it >= 0 }?.let { endCol = it }
                cols.indexOf("style").takeIf { it >= 0 }?.let { styleCol = it }
                cols.indexOf("text").takeIf { it >= 0 }?.let { textCol = it }
                continue
            }
            if (!line.startsWith("Dialogue:", ignoreCase = true)) continue
            val payload = line.substringAfter(':').trimStart()
            val parts = splitAssColumns(payload, textCol + 1)
            if (parts.size <= textCol) continue
            val startMs = parseAssTime(parts[startCol])
            val endMs = parseAssTime(parts[endCol])
            if (startMs < 0 || endMs <= startMs) continue
            val rawDialogue = parts[textCol]
            // Skip vector drawing commands like {\p1}m 0 0 l 100 100
            if (rawDialogue.contains("""\p1""") || rawDialogue.contains("""\p2""")) continue
            val baseStyle = styles[parts.getOrNull(styleCol)?.trim()?.lowercase()] ?: AssStyleDef()
            val normalized = rawDialogue
                .replace("""\N""", "\n")
                .replace("""\n""", "\n")
                .replace("""\h""", " ")
            val (spans, alignment, plain) = parseStyledAssText(normalized, baseStyle)
            if (plain.isNotEmpty()) {
                out.add(SubtitleCue(startMs, endMs, plain, spans, alignment))
            }
        }
        return out
    }

    private fun parseAssColor(raw: String?): Int? {
        if (raw.isNullOrBlank()) return null
        val hex = raw.trim()
            .removePrefix("&H")
            .removePrefix("&h")
            .removeSuffix("&")
            .trim()
        if (hex.isEmpty()) return null
        val value = hex.toLongOrNull(16) ?: return null
        // ASS is &HAABBGGRR (AA=00 opaque .. FF transparent) -> Android ARGB
        val r = (value and 0xFF).toInt()
        val g = ((value ushr 8) and 0xFF).toInt()
        val b = ((value ushr 16) and 0xFF).toInt()
        val assAlpha = if (hex.length > 6) ((value ushr 24) and 0xFF).toInt() else 0
        val a = (255 - assAlpha).coerceIn(0, 255)
        if (a == 0) return null
        return (a shl 24) or (r shl 16) or (g shl 8) or b
    }

    private fun parseStyledAssText(raw: String, baseStyle: AssStyleDef): Triple<List<SubtitleSpan>, Int, String> {
        val spans = ArrayList<SubtitleSpan>(4)
        var curColor = baseStyle.primaryColor
        var curBold = baseStyle.bold
        var curItalic = baseStyle.italic
        var curScale = 1f
        var alignment = baseStyle.alignment
        var pos = 0

        for (m in assTagRegex.findAll(raw)) {
            if (m.range.first > pos) {
                val seg = htmlTagRegex.replace(raw.substring(pos, m.range.first), "")
                if (seg.isNotEmpty()) spans.add(SubtitleSpan(seg, curColor, curBold, curItalic, curScale))
            }
            val block = m.value.removePrefix("{").removeSuffix("}")
            Regex("""\\([a-zA-Z0-9]+)([^\\]*)""").findAll(block).forEach { tag ->
                val cmd = tag.groupValues[1].lowercase()
                val arg = tag.groupValues[2].trim()
                when {
                    cmd == "r" -> {
                        curColor = baseStyle.primaryColor
                        curBold = baseStyle.bold
                        curItalic = baseStyle.italic
                        curScale = 1f
                    }
                    cmd == "b" -> curBold = arg == "1" || (arg.toIntOrNull() ?: 0) > 400
                    cmd == "i" -> curItalic = arg == "1"
                    cmd == "c" || cmd == "1c" -> curColor = parseAssColor(arg)
                    cmd.startsWith("c&") || cmd.startsWith("1c&") -> {
                        val hexPart = cmd.substringAfter('&') + arg
                        curColor = parseAssColor("&" + hexPart)
                    }
                    cmd.startsWith("an") && cmd.length == 3 -> {
                        cmd.substring(2).toIntOrNull()?.takeIf { it in 1..9 }?.let { alignment = it }
                    }
                    cmd == "pos" && arg.isNotBlank() -> {
                        // Extract y coordinate hint to map top/mid/bottom if \an wasn't given
                        val y = arg.removePrefix("(").substringAfter(',').substringBefore(')').trim().toFloatOrNull()
                        if (y != null && y < 220f && alignment <= 3) alignment = 8
                    }
                    cmd.startsWith("fs") && cmd.length > 2 -> {
                        val fs = cmd.substring(2).toFloatOrNull()
                        val baseFs = if (baseStyle.fontSize > 1f) baseStyle.fontSize else 20f
                        if (fs != null && fs in 8f..120f) {
                            curScale = (fs / baseFs).coerceIn(0.65f, 1.55f)
                        }
                    }
                }
            }
            pos = m.range.last + 1
        }
        if (pos < raw.length) {
            val tail = htmlTagRegex.replace(raw.substring(pos), "")
            if (tail.isNotEmpty()) spans.add(SubtitleSpan(tail, curColor, curBold, curItalic, curScale))
        }
        val cleanedPlain = cleanCaptionText(raw)
        return Triple(spans, alignment, cleanedPlain)
    }

    private fun splitAssColumns(payload: String, count: Int): List<String> {
        val result = ArrayList<String>(count)
        var start = 0
        var commas = 0
        for (i in payload.indices) {
            if (payload[i] == ',' && commas < count - 1) {
                result.add(payload.substring(start, i).trim())
                start = i + 1
                commas++
            }
        }
        result.add(payload.substring(start))
        return result
    }

    private fun parseAssTime(value: String): Long {
        val m = Regex("""(\d+):(\d{1,2}):(\d{1,2})[.,](\d{1,3})""").find(value.trim()) ?: return -1L
        val h = m.groupValues[1].toLongOrNull() ?: 0L
        val min = m.groupValues[2].toLongOrNull() ?: 0L
        val sec = m.groupValues[3].toLongOrNull() ?: 0L
        val frac = m.groupValues[4]
        val ms = when (frac.length) {
            1 -> (frac.toLongOrNull() ?: 0L) * 100L
            2 -> (frac.toLongOrNull() ?: 0L) * 10L
            else -> frac.take(3).toLongOrNull() ?: 0L
        }
        return ((h * 3600L + min * 60L + sec) * 1000L) + ms
    }

    private fun parseTimestampParts(hPart: String, mPart: String, sPart: String, msPart: String): Long {
        val h = hPart.trimEnd(':').toLongOrNull() ?: 0L
        val m = mPart.toLongOrNull() ?: 0L
        val s = sPart.toLongOrNull() ?: 0L
        val ms = msPart.padEnd(3, '0').take(3).toLongOrNull() ?: 0L
        return ((h * 3600L + m * 60L + s) * 1000L) + ms
    }

    private fun cleanCaptionText(raw: String): String {
        val noAss = assTagRegex.replace(raw, "")
        val noHtml = htmlTagRegex.replace(noAss, "")
        return noHtml
            .lines()
            .map { it.trim() }
            .filter { it.isNotEmpty() }
            .joinToString("\n")
    }

    /**
     * Find all active cues at [positionMs] adjusted by [offsetMs].
     * Positive offset delays subtitle (appears later); negative makes it appear earlier.
     */
    fun activeCuesAt(cues: List<SubtitleCue>, positionMs: Long, offsetMs: Long = 0L): List<SubtitleCue> {
        if (cues.isEmpty()) return emptyList()
        val target = positionMs - offsetMs
        var lo = 0
        var hi = cues.lastIndex
        while (lo <= hi) {
            val mid = (lo + hi) ushr 1
            if (cues[mid].startMs <= target) lo = mid + 1 else hi = mid - 1
        }
        val anchor = (lo - 1).coerceAtLeast(0)
        val active = ArrayList<SubtitleCue>(4)
        val seenTexts = HashSet<String>()
        val scanStart = (anchor - 16).coerceAtLeast(0)
        for (i in scanStart..anchor) {
            val c = cues[i]
            if (target in c.startMs..c.endMs && seenTexts.add("${c.alignment}|${c.text}")) {
                active.add(c)
            }
        }
        return active
    }

    fun activeTextAt(cues: List<SubtitleCue>, positionMs: Long, offsetMs: Long = 0L): String {
        return activeCuesAt(cues, positionMs, offsetMs).joinToString("\n") { it.text }
    }
}
