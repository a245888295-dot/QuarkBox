import Foundation

public struct SubtitleSpan: Sendable {
    public let text: String
    public let colorRGBA: UInt32?
    public let bold: Bool
    public let italic: Bool

    public init(text: String, colorRGBA: UInt32? = nil, bold: Bool = false, italic: Bool = false) {
        self.text = text
        self.colorRGBA = colorRGBA
        self.bold = bold
        self.italic = italic
    }
}

public struct SubtitleCue: Identifiable, Sendable {
    public let id: Int
    public let startSec: Double
    public let endSec: Double
    public let text: String
    public let spans: [SubtitleSpan]
    public let alignment: Int

    public init(id: Int, startSec: Double, endSec: Double, text: String, spans: [SubtitleSpan] = [], alignment: Int = 2) {
        self.id = id
        self.startSec = startSec
        self.endSec = endSec
        self.text = text
        self.spans = spans
        self.alignment = alignment
    }
}

/// Pure Swift SRT / VTT / ASS subtitle parser for iOS/iPadOS live overlay rendering.
public enum SubtitleParser {
    public static func parse(_ rawText: String, ext: String = "srt") -> [SubtitleCue] {
        let cleaned = rawText
            .replacingOccurrences(of: "\u{FEFF}", with: "")
            .replacingOccurrences(of: "\r\n", with: "\n")
            .replacingOccurrences(of: "\r", with: "\n")
        let lowerExt = ext.lowercased()
        if lowerExt == "ass" || lowerExt == "ssa" || cleaned.contains("[Events]") {
            return parseAss(cleaned)
        }
        return parseSrtOrVtt(cleaned)
    }

    private static func parseSrtOrVtt(_ text: String) -> [SubtitleCue] {
        var cues: [SubtitleCue] = []
        let blocks = text.components(separatedBy: "\n\n")
        var idx = 0
        for block in blocks {
            let lines = block.split(separator: "\n", omittingEmptySubsequences: false).map(String.init)
            guard let timeLineIdx = lines.firstIndex(where: { $0.contains("-->") }) else { continue }
            let parts = lines[timeLineIdx].components(separatedBy: "-->")
            guard parts.count >= 2,
                  let start = parseTimestamp(parts[0]),
                  let end = parseTimestamp(parts[1].components(separatedBy: " ").first ?? parts[1]) else { continue }
            let bodyLines = lines[(timeLineIdx + 1)...].map { stripTags($0).trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
            if bodyLines.isEmpty { continue }
            idx += 1
            cues.append(SubtitleCue(id: idx, startSec: start, endSec: end, text: bodyLines.joined(separator: "\n")))
        }
        return cues.sorted { $0.startSec < $1.startSec }
    }

    private struct AssStyleDef {
        var primaryColorRGBA: UInt32?
        var bold: Bool = false
        var italic: Bool = false
        var alignment: Int = 2
    }

    private static func parseAssColorRGBA(_ raw: String?) -> UInt32? {
        guard let raw = raw?.trimmingCharacters(in: .whitespaces), !raw.isEmpty else { return nil }
        var hex = raw
        if hex.hasPrefix("&H") || hex.hasPrefix("&h") { hex = String(hex.dropFirst(2)) }
        if hex.hasSuffix("&") { hex = String(hex.dropLast()) }
        guard let val = UInt32(hex, radix: 16) else { return nil }
        let r = UInt32(val & 0xFF)
        let g = UInt32((val >> 8) & 0xFF)
        let b = UInt32((val >> 16) & 0xFF)
        let assA = hex.count > 6 ? UInt32((val >> 24) & 0xFF) : 0
        let a = assA >= 255 ? UInt32(0) : UInt32(255 - assA)
        if a == 0 { return nil }
        return (r << 24) | (g << 16) | (b << 8) | a
    }

    private static func parseAss(_ text: String) -> [SubtitleCue] {
        var cues: [SubtitleCue] = []
        var styles: [String: AssStyleDef] = [:]
        var inStyles = false
        var inEvents = false
        var sNameCol = 0, sColorCol = 3, sBoldCol = 7, sItalicCol = 8, sAlignCol = 18
        var startCol = 1, endCol = 2, styleCol = 3, textCol = 9
        var idx = 0
        for line in text.components(separatedBy: "\n") {
            let trimmed = line.trimmingCharacters(in: .whitespaces)
            if trimmed.isEmpty || trimmed.hasPrefix(";") { continue }
            if trimmed.hasPrefix("[") {
                let low = trimmed.lowercased()
                inStyles = (low == "[v4+ styles]" || low == "[v4 styles]")
                inEvents = (low == "[events]")
                continue
            }
            if inStyles {
                if trimmed.lowercased().hasPrefix("format:") {
                    let cols = trimmed.dropFirst(7).split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces).lowercased() }
                    if let i = cols.firstIndex(of: "name") { sNameCol = i }
                    if let i = cols.firstIndex(of: "primarycolour") { sColorCol = i }
                    if let i = cols.firstIndex(of: "bold") { sBoldCol = i }
                    if let i = cols.firstIndex(of: "italic") { sItalicCol = i }
                    if let i = cols.firstIndex(of: "alignment") { sAlignCol = i }
                } else if trimmed.lowercased().hasPrefix("style:") {
                    let cols = trimmed.dropFirst(6).split(separator: ",", omittingEmptySubsequences: false).map { $0.trimmingCharacters(in: .whitespaces) }
                    guard sNameCol < cols.count else { continue }
                    var st = AssStyleDef()
                    if sColorCol < cols.count { st.primaryColorRGBA = parseAssColorRGBA(cols[sColorCol]) }
                    if sBoldCol < cols.count, let b = Int(cols[sBoldCol]) { st.bold = b != 0 }
                    if sItalicCol < cols.count, let it = Int(cols[sItalicCol]) { st.italic = it != 0 }
                    if sAlignCol < cols.count, let al = Int(cols[sAlignCol]), (1...9).contains(al) { st.alignment = al }
                    styles[cols[sNameCol].lowercased()] = st
                }
                continue
            }
            if inEvents && trimmed.lowercased().hasPrefix("format:") {
                let cols = trimmed.dropFirst(7).split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces).lowercased() }
                if let i = cols.firstIndex(of: "start") { startCol = i }
                if let i = cols.firstIndex(of: "end") { endCol = i }
                if let i = cols.firstIndex(of: "style") { styleCol = i }
                if let i = cols.firstIndex(of: "text") { textCol = i }
                continue
            }
            guard trimmed.hasPrefix("Dialogue:") else { continue }
            let payload = String(trimmed.dropFirst("Dialogue:".count))
            var fields: [String] = []
            var cur = ""
            for ch in payload {
                if ch == "," && fields.count < textCol {
                    fields.append(cur.trimmingCharacters(in: .whitespaces))
                    cur = ""
                } else {
                    cur.append(ch)
                }
            }
            fields.append(cur)
            guard fields.count > textCol,
                  let start = parseTimestamp(fields[startCol]),
                  let end = parseTimestamp(fields[endCol]) else { continue }
            let rawText = fields[textCol]
            if rawText.contains("\\p1") || rawText.contains("\\p2") { continue }
            let base = (styleCol < fields.count ? styles[fields[styleCol].lowercased()] : nil) ?? AssStyleDef()
            let normalized = rawText
                .replacingOccurrences(of: "\\N", with: "\n")
                .replacingOccurrences(of: "\\n", with: "\n")
                .replacingOccurrences(of: "\\h", with: " ")
            let (spans, align, plain) = parseStyledAssText(normalized, base: base)
            if plain.isEmpty { continue }
            idx += 1
            cues.append(SubtitleCue(id: idx, startSec: start, endSec: end, text: plain, spans: spans, alignment: align))
        }
        return cues.sorted { $0.startSec < $1.startSec }
    }

    private static func parseStyledAssText(_ raw: String, base: AssStyleDef) -> ([SubtitleSpan], Int, String) {
        var spans: [SubtitleSpan] = []
        var curColor = base.primaryColorRGBA
        var curBold = base.bold
        var curItalic = base.italic
        var align = base.alignment
        let ns = raw as NSString
        guard let blockRe = try? NSRegularExpression(pattern: "\\{[^\\}]*\\}"),
              let tagRe = try? NSRegularExpression(pattern: "\\\\([a-zA-Z0-9&]+)([^\\\\]*)") else {
            let plain = stripTags(stripAssBraces(raw)).trimmingCharacters(in: .whitespacesAndNewlines)
            return ([SubtitleSpan(text: plain, colorRGBA: curColor, bold: curBold, italic: curItalic)], align, plain)
        }
        var pos = 0
        for m in blockRe.matches(in: raw, range: NSRange(location: 0, length: ns.length)) {
            if m.range.location > pos {
                let seg = stripTags(ns.substring(with: NSRange(location: pos, length: m.range.location - pos)))
                if !seg.isEmpty {
                    spans.append(SubtitleSpan(text: seg, colorRGBA: curColor, bold: curBold, italic: curItalic))
                }
            }
            let blockStr = ns.substring(with: m.range)
            let bns = blockStr as NSString
            for tm in tagRe.matches(in: blockStr, range: NSRange(location: 0, length: bns.length)) {
                let cmd = bns.substring(with: tm.range(at: 1)).lowercased()
                let arg = bns.substring(with: tm.range(at: 2)).trimmingCharacters(in: .whitespaces)
                if cmd == "r" {
                    curColor = base.primaryColorRGBA
                    curBold = base.bold
                    curItalic = base.italic
                } else if cmd == "b" {
                    curBold = (arg == "1") || ((Int(arg) ?? 0) > 400)
                } else if cmd == "i" {
                    curItalic = (arg == "1")
                } else if cmd == "c" || cmd == "1c" {
                    curColor = parseAssColorRGBA(arg)
                } else if cmd.hasPrefix("c&") || cmd.hasPrefix("1c&") {
                    if let ampIdx = cmd.firstIndex(of: "&") {
                        curColor = parseAssColorRGBA(String(cmd[ampIdx...]) + arg)
                    }
                } else if cmd.hasPrefix("an"), cmd.count == 3, let a = Int(String(cmd.dropFirst(2))), (1...9).contains(a) {
                    align = a
                }
            }
            pos = m.range.location + m.range.length
        }
        if pos < ns.length {
            let tail = stripTags(ns.substring(from: pos))
            if !tail.isEmpty {
                spans.append(SubtitleSpan(text: tail, colorRGBA: curColor, bold: curBold, italic: curItalic))
            }
        }
        let plain = stripTags(stripAssBraces(raw)).trimmingCharacters(in: .whitespacesAndNewlines)
        return (spans, align, plain)
    }

    private static func parseTimestamp(_ raw: String) -> Double? {
        let s = raw.trimmingCharacters(in: .whitespaces).replacingOccurrences(of: ",", with: ".")
        let parts = s.split(separator: ":").map(String.init)
        if parts.count == 3,
           let h = Double(parts[0]), let m = Double(parts[1]), let sec = Double(parts[2]) {
            return h * 3600.0 + m * 60.0 + sec
        } else if parts.count == 2,
                  let m = Double(parts[0]), let sec = Double(parts[1]) {
            return m * 60.0 + sec
        }
        return nil
    }

    private static func stripTags(_ s: String) -> String {
        guard let re = try? NSRegularExpression(pattern: "<[^>]+>") else { return s }
        return re.stringByReplacingMatches(in: s, range: NSRange(s.startIndex..., in: s), withTemplate: "")
    }

    private static func stripAssBraces(_ s: String) -> String {
        guard let re = try? NSRegularExpression(pattern: "\\{[^\\}]*\\}") else { return s }
        return re.stringByReplacingMatches(in: s, range: NSRange(s.startIndex..., in: s), withTemplate: "")
    }

    public static func activeCues(in cues: [SubtitleCue], at timeSec: Double, delaySec: Double = 0) -> [SubtitleCue] {
        guard !cues.isEmpty else { return [] }
        let t = timeSec - delaySec
        var lo = 0, hi = cues.count - 1
        var hit = -1
        while lo <= hi {
            let mid = (lo + hi) / 2
            if cues[mid].startSec <= t {
                hit = mid
                lo = mid + 1
            } else {
                hi = mid - 1
            }
        }
        guard hit >= 0 else { return [] }
        var out: [SubtitleCue] = []
        var i = hit
        while i >= 0 && t - cues[i].startSec < 12.0 {
            if t >= cues[i].startSec && t <= cues[i].endSec {
                out.insert(cues[i], at: 0)
            }
            i -= 1
        }
        return out
    }

    public static func activeText(in cues: [SubtitleCue], at timeSec: Double, delaySec: Double = 0) -> String {
        return activeCues(in: cues, at: timeSec, delaySec: delaySec).map { $0.text }.joined(separator: "\n")
    }
}
