import Foundation
import CoreGraphics
#if canImport(ImageIO)
import ImageIO
#endif
#if canImport(CoreVideo)
import CoreVideo
#endif

public struct RawVideoFrame {
    public let width: Int
    public let height: Int
    public let bgra: [UInt8]

    public init(width: Int, height: Int, bgra: [UInt8]) {
        self.width = width
        self.height = height
        self.bgra = bgra
    }
}

public struct HardsubFrameAnalysis {
    public var width: Int = 0
    public var height: Int = 0
    public var pictureActive: Bool = false
    public var hasBottomBlackBar: Bool = false
    public var barTopY: Int = 0
    public var letterboxHit: Bool = false
    public var letterboxTextRows: Int = 0
    public var letterboxScore: Int = 0
    public var fullFrameHit: Bool = false
    public var fullFrameTextRows: Int = 0
    public var fullFrameScore: Int = 0
    public var bandRowStart: Int = 0
    public var bandRowEnd: Int = 0
    public var bandMask: [UInt8] = []

    public init(
        width: Int = 0,
        height: Int = 0,
        pictureActive: Bool = false,
        hasBottomBlackBar: Bool = false,
        barTopY: Int = 0,
        letterboxHit: Bool = false,
        letterboxTextRows: Int = 0,
        letterboxScore: Int = 0,
        fullFrameHit: Bool = false,
        fullFrameTextRows: Int = 0,
        fullFrameScore: Int = 0,
        bandRowStart: Int = 0,
        bandRowEnd: Int = 0,
        bandMask: [UInt8] = []
    ) {
        self.width = width
        self.height = height
        self.pictureActive = pictureActive
        self.hasBottomBlackBar = hasBottomBlackBar
        self.barTopY = barTopY
        self.letterboxHit = letterboxHit
        self.letterboxTextRows = letterboxTextRows
        self.letterboxScore = letterboxScore
        self.fullFrameHit = fullFrameHit
        self.fullFrameTextRows = fullFrameTextRows
        self.fullFrameScore = fullFrameScore
        self.bandRowStart = bandRowStart
        self.bandRowEnd = bandRowEnd
        self.bandMask = bandMask
    }
}

public struct HardsubPairResult {
    public var frame1: HardsubFrameAnalysis
    public var frame2: HardsubFrameAnalysis
    public var confirmedLetterbox: Bool = false
    public var hasFullFrameCandidate: Bool = false
    public var bandRowStart: Int = 0
    public var bandRowEnd: Int = 0
    public var stationarityRatio: Double = 0.0
    public var bandMask: [UInt8] = []
    public var bandWidth: Int = 0

    public init(
        frame1: HardsubFrameAnalysis = HardsubFrameAnalysis(),
        frame2: HardsubFrameAnalysis = HardsubFrameAnalysis(),
        confirmedLetterbox: Bool = false,
        hasFullFrameCandidate: Bool = false,
        bandRowStart: Int = 0,
        bandRowEnd: Int = 0,
        stationarityRatio: Double = 0.0,
        bandMask: [UInt8] = [],
        bandWidth: Int = 0
    ) {
        self.frame1 = frame1
        self.frame2 = frame2
        self.confirmedLetterbox = confirmedLetterbox
        self.hasFullFrameCandidate = hasFullFrameCandidate
        self.bandRowStart = bandRowStart
        self.bandRowEnd = bandRowEnd
        self.stationarityRatio = stationarityRatio
        self.bandMask = bandMask
        self.bandWidth = bandWidth
    }
}

public enum HardsubDetector {
    public static func hasExplicitHardsubFilename(_ fileName: String?) -> Bool {
        guard let name = fileName, !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return false }
        let pattern = SharedRules.current.hardsubFilenameRegex
        guard let re = try? NSRegularExpression(pattern: pattern, options: .caseInsensitive) else { return false }
        let range = NSRange(name.startIndex..., in: name)
        return re.firstMatch(in: name, options: [], range: range) != nil
    }

#if canImport(ImageIO)
    public static func decodeImageFile(at path: String) -> RawVideoFrame? {
        let url = URL(fileURLWithPath: path)
        guard let src = CGImageSourceCreateWithURL(url as CFURL, nil),
              let cgImage = CGImageSourceCreateImageAtIndex(src, 0, nil) else {
            return nil
        }
        return extractRawFrame(from: cgImage)
    }
#endif

#if canImport(CoreVideo)
    public static func extractRawFrame(from pixelBuffer: CVPixelBuffer) -> RawVideoFrame? {
        CVPixelBufferLockBaseAddress(pixelBuffer, .readOnly)
        defer { CVPixelBufferUnlockBaseAddress(pixelBuffer, .readOnly) }
        let origW = CVPixelBufferGetWidth(pixelBuffer)
        let origH = CVPixelBufferGetHeight(pixelBuffer)
        let srcStride = CVPixelBufferGetBytesPerRow(pixelBuffer)
        guard origW >= 32, origH >= 32, let base = CVPixelBufferGetBaseAddress(pixelBuffer) else { return nil }
        let cs = CGColorSpaceCreateDeviceRGB()
        let bitmapInfo = CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.premultipliedFirst.rawValue
        guard let srcCtx = CGContext(
            data: base,
            width: origW,
            height: origH,
            bitsPerComponent: 8,
            bytesPerRow: srcStride,
            space: cs,
            bitmapInfo: bitmapInfo
        ), let cgImage = srcCtx.makeImage() else {
            return nil
        }
        return extractRawFrame(from: cgImage)
    }
#endif

    public static func extractRawFrame(from cgImage: CGImage) -> RawVideoFrame? {
        let origW = cgImage.width
        let origH = cgImage.height
        guard origW >= 32 && origH >= 32 else { return nil }
        let targetW = min(640, origW)
        let targetH = origW > 640 ? max(32, Int(Double(origH) * Double(targetW) / Double(origW))) : origH
        let stride = targetW * 4
        var buf = [UInt8](repeating: 0, count: stride * targetH)
        let cs = CGColorSpaceCreateDeviceRGB()
        let bitmapInfo = CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.premultipliedFirst.rawValue
        guard let ctx = CGContext(
            data: &buf,
            width: targetW,
            height: targetH,
            bitsPerComponent: 8,
            bytesPerRow: stride,
            space: cs,
            bitmapInfo: bitmapInfo
        ) else {
            return nil
        }
        ctx.interpolationQuality = .low
        ctx.draw(cgImage, in: CGRect(x: 0, y: 0, width: targetW, height: targetH))
        return RawVideoFrame(width: targetW, height: targetH, bgra: buf)
    }

    @inline(__always)
    private static func lumaAt(_ bgra: [UInt8], _ stride: Int, _ x: Int, _ y: Int) -> Int {
        let idx = y * stride + x * 4
        let b = Int(bgra[idx])
        let g = Int(bgra[idx + 1])
        let r = Int(bgra[idx + 2])
        return (r * 77 + g * 150 + b * 29) >> 8
    }

    @inline(__always)
    private static func isTextColorPixel(_ bgra: [UInt8], _ idx: Int, _ luma: Int) -> Bool {
        let rCfg = SharedRules.current
        if luma >= rCfg.letterboxStrokeLum { return true }
        let b = Int(bgra[idx])
        let g = Int(bgra[idx + 1])
        let r = Int(bgra[idx + 2])
        return max(r, max(g, b)) >= rCfg.letterboxMaxChannel
    }

    @inline(__always)
    private static func isOutlinedBrightPixel(_ bgra: [UInt8], _ idx: Int, _ luma: Int) -> Bool {
        if luma >= 190 { return true }
        let b = Int(bgra[idx])
        let g = Int(bgra[idx + 1])
        let r = Int(bgra[idx + 2])
        return r >= 185 && g >= 125 && b <= 155
    }

    public static func analyzeFrame(_ frame: RawVideoFrame?) -> HardsubFrameAnalysis {
        var res = HardsubFrameAnalysis()
        guard let frame = frame, frame.width >= 32, frame.height >= 32 else { return res }
        let w = frame.width
        let h = frame.height
        let stride = w * 4
        let bgra = frame.bgra
        res.width = w
        res.height = h

        let marginYStart = max(0, Int(Double(h) * 0.88))
        let marginYEnd = min(h - 2, Int(Double(h) * 0.97))
        let leftX0 = max(0, Int(Double(w) * 0.02))
        let leftX1 = max(leftX0 + 1, Int(Double(w) * 0.10))
        let rightX0 = min(w - 2, Int(Double(w) * 0.90))
        let rightX1 = min(w - 1, Int(Double(w) * 0.98))

        let rCfg = SharedRules.current
        var marginTotal = 0
        var marginBlack = 0
        var y = marginYStart
        while y <= marginYEnd {
            var x = leftX0
            while x <= leftX1 {
                marginTotal += 1
                if lumaAt(bgra, stride, x, y) < rCfg.letterboxDarkLum { marginBlack += 1 }
                x += 2
            }
            x = rightX0
            while x <= rightX1 {
                marginTotal += 1
                if lumaAt(bgra, stride, x, y) < rCfg.letterboxDarkLum { marginBlack += 1 }
                x += 2
            }
            y += 2
        }
        let hasMarginBlack = marginTotal > 0 && (Double(marginBlack) / Double(marginTotal)) >= 0.85

        var barTopY = h - 1
        if hasMarginBlack {
            let scanLimit = max(4, Int(Double(h) * 0.25))
            barTopY = marginYStart
            var sy = marginYStart
            while sy >= scanLimit {
                var rowTot = 0
                var rowBlk = 0
                var x = leftX0
                while x <= leftX1 { rowTot += 1; if lumaAt(bgra, stride, x, sy) < rCfg.letterboxRowDarkLum { rowBlk += 1 }; x += 2 }
                x = rightX0
                while x <= rightX1 { rowTot += 1; if lumaAt(bgra, stride, x, sy) < rCfg.letterboxRowDarkLum { rowBlk += 1 }; x += 2 }
                if rowTot > 0 && (Double(rowBlk) / Double(rowTot)) >= 0.85 {
                    barTopY = sy
                } else {
                    break
                }
                sy -= 1
            }
            res.hasBottomBlackBar = (h - barTopY) >= max(14, Int(Double(h) * 0.06))
            res.barTopY = barTopY
        }

        let picY0 = max(2, Int(Double(h) * 0.08))
        let picY1 = res.hasBottomBlackBar ? max(picY0 + 6, min(Int(Double(h) * 0.72), barTopY - 3)) : Int(Double(h) * 0.72)
        let picX0 = Int(Double(w) * 0.12)
        let picX1 = Int(Double(w) * 0.88)
        var sumL: Int64 = 0
        var sumSq: Int64 = 0
        var picCount = 0
        var py = picY0
        while py < picY1 {
            var px = picX0
            while px < picX1 {
                let l = lumaAt(bgra, stride, px, py)
                sumL += Int64(l)
                sumSq += Int64(l * l)
                picCount += 1
                px += 4
            }
            py += 4
        }
        if picCount > 0 {
            let meanL = Double(sumL) / Double(picCount)
            let variance = max(0.0, Double(sumSq) / Double(picCount) - meanL * meanL)
            res.pictureActive = meanL > 16.0 || sqrt(variance) > 10.0
        }

        let bandX0 = max(2, Int(Double(w) * 0.10))
        let bandX1 = min(w - 3, Int(Double(w) * 0.90))
        let bandW = bandX1 - bandX0 + 1

        if res.hasBottomBlackBar && res.pictureActive && bandW > 20 {
            let lbY0 = min(h - 4, barTopY + 2)
            let lbY1 = h - 3
            var textRows = 0
            var runStart = -1
            var maxRun = 0
            var sumWeightedX: Int64 = 0
            var brightCountTotal: Int64 = 0

            if lbY0 <= lbY1 {
                for ry in lbY0...lbY1 {
                    var bright = 0
                    var transitions = 0
                    var prevLuma = lumaAt(bgra, stride, bandX0, ry)
                    var prevLuma2 = prevLuma
                    for rx in bandX0...bandX1 {
                        let idx = ry * stride + rx * 4
                        let l = lumaAt(bgra, stride, rx, ry)
                        if isTextColorPixel(bgra, idx, l) {
                            bright += 1
                            sumWeightedX += Int64(rx - bandX0)
                            brightCountTotal += 1
                        }
                        if rx - bandX0 >= 2 && abs(l - prevLuma2) >= 85 { transitions += 1 }
                        prevLuma2 = prevLuma
                        prevLuma = l
                    }
                    let frac = Double(bright) / Double(bandW)
                    if transitions >= 10 && frac >= 0.008 && frac <= 0.55 {
                        textRows += 1
                        if runStart < 0 { runStart = ry }
                        if ry - runStart + 1 > maxRun { maxRun = ry - runStart + 1 }
                    } else {
                        runStart = -1
                    }
                }
            }

            let centerRel = brightCountTotal > 0 ? (Double(sumWeightedX) / Double(brightCountTotal)) / Double(bandW) : 0.0
            if textRows >= rCfg.minLetterboxTextRows && maxRun >= 3 && brightCountTotal > 0 && abs(centerRel - 0.50) <= 0.24 {
                res.letterboxHit = true
                res.letterboxTextRows = textRows
                res.letterboxScore = min(100, 50 + textRows * 3)
                res.bandRowStart = lbY0
                res.bandRowEnd = lbY1
                res.bandMask = extractMask(frame, bandX0, bandX1, lbY0, lbY1, requireOutline: false)
                return res
            }
        }

        if res.pictureActive && bandW > 20 {
            let ffY0 = max(3, Int(Double(h) * 0.72))
            let ffY1 = min(h - 4, Int(Double(h) * 0.96))
            var rows = 0
            var curRun = 0
            var runStart = -1
            var bestStart = -1
            var bestEnd = -1
            var bestRun = 0
            var sumWeightedX: Int64 = 0
            var totalCand: Int64 = 0
            var gap = 0

            if ffY0 <= ffY1 {
                for ry in ffY0...ffY1 {
                    var rowCand = 0
                    var transitions = 0
                    var prevCand = false
                    for rx in bandX0...bandX1 {
                        let idx = ry * stride + rx * 4
                        let l = lumaAt(bgra, stride, rx, ry)
                        var isOutlined = false
                        if isOutlinedBrightPixel(bgra, idx, l) {
                            var hasDark = false
                            let yMin = max(0, ry - 3)
                            let yMax = min(h - 1, ry + 3)
                            for ny in yMin...yMax {
                                if lumaAt(bgra, stride, rx, ny) <= 55 { hasDark = true; break }
                            }
                            if !hasDark {
                                let xMin = max(0, rx - 3)
                                let xMax = min(w - 1, rx + 3)
                                for nx in xMin...xMax {
                                    if lumaAt(bgra, stride, nx, ry) <= 55 { hasDark = true; break }
                                }
                            }
                            isOutlined = hasDark
                        }
                        if isOutlined {
                            rowCand += 1
                            sumWeightedX += Int64(rx - bandX0)
                            totalCand += 1
                        }
                        if isOutlined != prevCand { transitions += 1 }
                        prevCand = isOutlined
                    }

                    let frac = Double(rowCand) / Double(bandW)
                    if transitions >= 12 && frac >= 0.008 && frac <= 0.42 {
                        rows += 1
                        gap = 0
                        if runStart < 0 { runStart = ry }
                        curRun = ry - runStart + 1
                        if curRun > bestRun {
                            bestRun = curRun
                            bestStart = runStart
                            bestEnd = ry
                        }
                    } else {
                        gap += 1
                        if gap > 3 {
                            runStart = -1
                            curRun = 0
                        }
                    }
                }
            }

            let bandHeightPct = bestRun > 0 ? Double(bestRun) / Double(h) : 0.0
            let centerRel = totalCand > 0 ? (Double(sumWeightedX) / Double(totalCand)) / Double(bandW) : 0.0
            if rows >= 5 && bandHeightPct >= 0.020 && bandHeightPct <= 0.16 && totalCand > 0 && abs(centerRel - 0.50) <= 0.18 && bestStart >= 0 && bestEnd >= bestStart {
                let snapY0 = max(0, bestStart - 2)
                let snapY1 = min(h - 1, bestEnd + 2)
                res.fullFrameHit = true
                res.fullFrameTextRows = rows
                res.fullFrameScore = min(100, 45 + rows * 3)
                res.bandRowStart = snapY0
                res.bandRowEnd = snapY1
                res.bandMask = extractMask(frame, bandX0, bandX1, snapY0, snapY1, requireOutline: true)
            }
        }

        return res
    }

    private static func extractMask(_ frame: RawVideoFrame, _ x0: Int, _ x1: Int, _ y0: Int, _ y1: Int, requireOutline: Bool) -> [UInt8] {
        let bw = max(1, x1 - x0 + 1)
        let bh = max(1, y1 - y0 + 1)
        var out = [UInt8](repeating: 0, count: bw * bh)
        let stride = frame.width * 4
        for dy in 0..<bh {
            let y = y0 + dy
            for dx in 0..<bw {
                let x = x0 + dx
                let idx = y * stride + x * 4
                let l = lumaAt(frame.bgra, stride, x, y)
                let mark = requireOutline ? isOutlinedBrightPixel(frame.bgra, idx, l) : isTextColorPixel(frame.bgra, idx, l)
                out[dy * bw + dx] = mark ? 1 : 0
            }
        }
        return out
    }

    public static func compareFramePair(_ f1: RawVideoFrame?, _ f2: RawVideoFrame?) -> HardsubPairResult {
        let a1 = analyzeFrame(f1)
        let a2 = analyzeFrame(f2)
        guard let f1 = f1, let f2 = f2, f1.width == f2.width, f1.height == f2.height, f1.width >= 32, f1.height >= 32 else {
            return HardsubPairResult(frame1: a1, frame2: a2, confirmedLetterbox: a1.letterboxHit && a2.letterboxHit)
        }
        let bandX0 = max(2, Int(Double(f1.width) * 0.10))
        let bandX1 = min(f1.width - 3, Int(Double(f1.width) * 0.90))
        let bw = bandX1 - bandX0 + 1

        let rCfg = SharedRules.current
        if a1.letterboxHit && a2.letterboxHit {
            let y0 = max(a1.bandRowStart, a2.bandRowStart)
            let y1 = min(a1.bandRowEnd, a2.bandRowEnd)
            let stat = computeStationarity(f1, f2, bandX0, bandX1, y0, y1, requireOutline: false)
            return HardsubPairResult(
                frame1: a1, frame2: a2,
                confirmedLetterbox: stat >= rCfg.stationarityThreshold,
                bandRowStart: a1.bandRowStart, bandRowEnd: a1.bandRowEnd,
                stationarityRatio: stat, bandMask: a1.bandMask, bandWidth: bw
            )
        }
        if a1.fullFrameHit && a2.fullFrameHit {
            let y0 = max(a1.bandRowStart, a2.bandRowStart)
            let y1 = min(a1.bandRowEnd, a2.bandRowEnd)
            let stat = computeStationarity(f1, f2, bandX0, bandX1, y0, y1, requireOutline: true)
            return HardsubPairResult(
                frame1: a1, frame2: a2,
                hasFullFrameCandidate: stat >= rCfg.stationarityThreshold,
                bandRowStart: a1.bandRowStart, bandRowEnd: a1.bandRowEnd,
                stationarityRatio: stat, bandMask: a1.bandMask, bandWidth: bw
            )
        }
        return HardsubPairResult(frame1: a1, frame2: a2)
    }

    private static func computeStationarity(_ f1: RawVideoFrame, _ f2: RawVideoFrame, _ x0: Int, _ x1: Int, _ y0: Int, _ y1: Int, requireOutline: Bool) -> Double {
        guard y1 >= y0 && x1 >= x0 else { return 0 }
        let s1 = f1.width * 4
        let s2 = f2.width * 4
        var cand = 0
        var same = 0
        for y in y0...y1 {
            for x in x0...x1 {
                let i1 = y * s1 + x * 4
                let l1 = lumaAt(f1.bgra, s1, x, y)
                let isText = requireOutline ? isOutlinedBrightPixel(f1.bgra, i1, l1) : isTextColorPixel(f1.bgra, i1, l1)
                if !isText { continue }
                cand += 1
                let i2 = y * s2 + x * 4
                let diff = abs(Int(f1.bgra[i1]) - Int(f2.bgra[i2])) +
                    abs(Int(f1.bgra[i1 + 1]) - Int(f2.bgra[i2 + 1])) +
                    abs(Int(f1.bgra[i1 + 2]) - Int(f2.bgra[i2 + 2]))
                if diff <= 45 { same += 1 }
            }
        }
        if cand < 15 { return 0 }
        return Double(same) / Double(cand)
    }

    public static func hasSubtitleChangedBetween(_ a: HardsubPairResult?, _ b: HardsubPairResult?) -> Bool {
        guard let a = a, let b = b, !a.bandMask.isEmpty, !b.bandMask.isEmpty else { return false }
        if a.bandWidth != b.bandWidth || a.bandWidth <= 0 { return true }
        if abs(a.bandRowStart - b.bandRowStart) > 8 { return true }
        let minLen = min(a.bandMask.count, b.bandMask.count)
        if minLen < 20 { return true }
        var unionMask = 0
        var diffMask = 0
        for i in 0..<minLen {
            let m1 = a.bandMask[i] != 0
            let m2 = b.bandMask[i] != 0
            if m1 || m2 { unionMask += 1 }
            if m1 != m2 { diffMask += 1 }
        }
        if unionMask < 10 { return false }
        return Double(diffMask) / Double(unionMask) >= SharedRules.current.maskChangeThreshold
    }
}
