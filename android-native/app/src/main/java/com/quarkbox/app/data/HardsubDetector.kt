package com.quarkbox.app.data

import android.graphics.Bitmap
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sqrt

data class RawVideoFrame(
    val width: Int,
    val height: Int,
    val pixels: IntArray
)

data class HardsubFrameAnalysis(
    val width: Int = 0,
    val height: Int = 0,
    val pictureActive: Boolean = false,
    val hasBottomBlackBar: Boolean = false,
    val barTopY: Int = 0,
    val letterboxHit: Boolean = false,
    val letterboxTextRows: Int = 0,
    val letterboxScore: Int = 0,
    val fullFrameHit: Boolean = false,
    val fullFrameTextRows: Int = 0,
    val fullFrameScore: Int = 0,
    val bandRowStart: Int = 0,
    val bandRowEnd: Int = 0,
    val bandMask: ByteArray = ByteArray(0)
)

data class HardsubPairResult(
    val frame1: HardsubFrameAnalysis,
    val frame2: HardsubFrameAnalysis,
    val confirmedLetterbox: Boolean = false,
    val hasFullFrameCandidate: Boolean = false,
    val bandRowStart: Int = 0,
    val bandRowEnd: Int = 0,
    val stationarityRatio: Double = 0.0,
    val bandMask: ByteArray = ByteArray(0),
    val bandWidth: Int = 0
)

object HardsubDetector {
    fun hasExplicitHardsubFilename(fileName: String?): Boolean {
        if (fileName.isNullOrBlank()) return false
        return Regex(SharedRules.current.hardsubFilenameRegex, RegexOption.IGNORE_CASE).containsMatchIn(fileName)
    }

    fun extractRawFrame(bmp: Bitmap?): RawVideoFrame? {
        if (bmp == null || bmp.isRecycled || bmp.width < 32 || bmp.height < 32) return null
        val targetW = min(640, bmp.width)
        val targetH = if (bmp.width > 640) max(32, (bmp.height.toDouble() * targetW / bmp.width).toInt()) else bmp.height
        val scaled = if (targetW != bmp.width) {
            Bitmap.createScaledBitmap(bmp, targetW, targetH, true)
        } else {
            bmp
        }
        val pixels = IntArray(targetW * targetH)
        scaled.getPixels(pixels, 0, targetW, 0, 0, targetW, targetH)
        if (scaled !== bmp) scaled.recycle()
        return RawVideoFrame(targetW, targetH, pixels)
    }

    private fun luma(argb: Int): Int {
        val r = (argb ushr 16) and 0xFF
        val g = (argb ushr 8) and 0xFF
        val b = argb and 0xFF
        return (r * 77 + g * 150 + b * 29) ushr 8
    }

    private fun isTextColorPixel(argb: Int, l: Int): Boolean {
        val cfg = SharedRules.current
        if (l >= cfg.letterboxStrokeLum) return true
        val r = (argb ushr 16) and 0xFF
        val g = (argb ushr 8) and 0xFF
        val b = argb and 0xFF
        return max(r, max(g, b)) >= cfg.letterboxMaxChannel
    }

    private fun isOutlinedBrightPixel(argb: Int, l: Int): Boolean {
        if (l >= 190) return true
        val r = (argb ushr 16) and 0xFF
        val g = (argb ushr 8) and 0xFF
        val b = argb and 0xFF
        return r >= 185 && g >= 125 && b <= 155
    }

    fun analyzeFrame(frame: RawVideoFrame?): HardsubFrameAnalysis {
        if (frame == null || frame.width < 32 || frame.height < 32) return HardsubFrameAnalysis()
        val w = frame.width
        val h = frame.height
        val px = frame.pixels

        val marginYStart = max(0, (h * 0.88).toInt())
        val marginYEnd = min(h - 2, (h * 0.97).toInt())
        val leftX0 = max(0, (w * 0.02).toInt())
        val leftX1 = max(leftX0 + 1, (w * 0.10).toInt())
        val rightX0 = min(w - 2, (w * 0.90).toInt())
        val rightX1 = min(w - 1, (w * 0.98).toInt())

        val darkLum = SharedRules.current.letterboxDarkLum
        val rowDarkLum = SharedRules.current.letterboxRowDarkLum
        var marginTotal = 0
        var marginBlack = 0
        var y = marginYStart
        while (y <= marginYEnd) {
            var x = leftX0
            while (x <= leftX1) {
                marginTotal++
                if (luma(px[y * w + x]) < darkLum) marginBlack++
                x += 2
            }
            x = rightX0
            while (x <= rightX1) {
                marginTotal++
                if (luma(px[y * w + x]) < darkLum) marginBlack++
                x += 2
            }
            y += 2
        }
        val hasMarginBlack = marginTotal > 0 && marginBlack.toDouble() / marginTotal >= 0.85

        var hasBottomBlackBar = false
        var barTopY = h - 1
        if (hasMarginBlack) {
            val scanLimit = max(4, (h * 0.25).toInt())
            barTopY = marginYStart
            for (sy in marginYStart downTo scanLimit) {
                var rowTot = 0
                var rowBlk = 0
                var x = leftX0
                while (x <= leftX1) { rowTot++; if (luma(px[sy * w + x]) < rowDarkLum) rowBlk++; x += 2 }
                x = rightX0
                while (x <= rightX1) { rowTot++; if (luma(px[sy * w + x]) < rowDarkLum) rowBlk++; x += 2 }
                if (rowTot > 0 && rowBlk.toDouble() / rowTot >= 0.85) {
                    barTopY = sy
                } else break
            }
            hasBottomBlackBar = (h - barTopY) >= max(14, (h * 0.06).toInt())
        }

        val picY0 = max(2, (h * 0.08).toInt())
        val picY1 = if (hasBottomBlackBar) max(picY0 + 6, min((h * 0.72).toInt(), barTopY - 3)) else (h * 0.72).toInt()
        val picX0 = (w * 0.12).toInt()
        val picX1 = (w * 0.88).toInt()
        var sumL = 0L
        var sumSq = 0L
        var picCount = 0
        var py = picY0
        while (py < picY1) {
            var pxX = picX0
            while (pxX < picX1) {
                val l = luma(px[py * w + pxX])
                sumL += l
                sumSq += l.toLong() * l
                picCount++
                pxX += 4
            }
            py += 4
        }
        val picActive = if (picCount > 0) {
            val meanL = sumL.toDouble() / picCount
            val variance = max(0.0, sumSq.toDouble() / picCount - meanL * meanL)
            meanL > 16.0 || sqrt(variance) > 10.0
        } else false

        val bandX0 = max(2, (w * 0.10).toInt())
        val bandX1 = min(w - 3, (w * 0.90).toInt())
        val bandW = bandX1 - bandX0 + 1

        if (hasBottomBlackBar && picActive && bandW > 20) {
            val lbY0 = min(h - 4, barTopY + 2)
            val lbY1 = h - 3
            var textRows = 0
            var runStart = -1
            var maxRun = 0
            var sumWeightedX = 0L
            var brightCountTotal = 0L

            for (ry in lbY0..lbY1) {
                var bright = 0
                var transitions = 0
                var prevLuma = luma(px[ry * w + bandX0])
                var prevLuma2 = prevLuma
                for (rx in bandX0..bandX1) {
                    val c = px[ry * w + rx]
                    val l = luma(c)
                    if (isTextColorPixel(c, l)) {
                        bright++
                        sumWeightedX += (rx - bandX0)
                        brightCountTotal++
                    }
                    if (rx - bandX0 >= 2 && abs(l - prevLuma2) >= 85) transitions++
                    prevLuma2 = prevLuma
                    prevLuma = l
                }
                val frac = bright.toDouble() / bandW
                if (transitions >= 10 && frac in 0.008..0.55) {
                    textRows++
                    if (runStart < 0) runStart = ry
                    if (ry - runStart + 1 > maxRun) maxRun = ry - runStart + 1
                } else {
                    runStart = -1
                }
            }

            val centerRel = if (brightCountTotal > 0) (sumWeightedX.toDouble() / brightCountTotal) / bandW else 0.0
            if (textRows >= SharedRules.current.minLetterboxTextRows && maxRun >= 3 && brightCountTotal > 0 && abs(centerRel - 0.50) <= 0.24) {
                val mask = extractMask(frame, bandX0, bandX1, lbY0, lbY1, false)
                return HardsubFrameAnalysis(
                    width = w, height = h, pictureActive = picActive,
                    hasBottomBlackBar = true, barTopY = barTopY,
                    letterboxHit = true, letterboxTextRows = textRows,
                    letterboxScore = min(100, 50 + textRows * 3),
                    bandRowStart = lbY0, bandRowEnd = lbY1, bandMask = mask
                )
            }
        }

        if (picActive && bandW > 20) {
            val ffY0 = max(3, (h * 0.72).toInt())
            val ffY1 = min(h - 4, (h * 0.96).toInt())
            var rows = 0
            var curRun = 0
            var runStart = -1
            var bestStart = -1
            var bestEnd = -1
            var bestRun = 0
            var sumWeightedX = 0L
            var totalCand = 0L
            var gap = 0

            for (ry in ffY0..ffY1) {
                var rowCand = 0
                var transitions = 0
                var prevCand = false
                for (rx in bandX0..bandX1) {
                    val c = px[ry * w + rx]
                    val l = luma(c)
                    var isOutlined = false
                    if (isOutlinedBrightPixel(c, l)) {
                        var hasDark = false
                        val yMin = max(0, ry - 3)
                        val yMax = min(h - 1, ry + 3)
                        for (ny in yMin..yMax) {
                            if (luma(px[ny * w + rx]) <= 55) { hasDark = true; break }
                        }
                        if (!hasDark) {
                            val xMin = max(0, rx - 3)
                            val xMax = min(w - 1, rx + 3)
                            for (nx in xMin..xMax) {
                                if (luma(px[ry * w + nx]) <= 55) { hasDark = true; break }
                            }
                        }
                        isOutlined = hasDark
                    }
                    if (isOutlined) {
                        rowCand++
                        sumWeightedX += (rx - bandX0)
                        totalCand++
                    }
                    if (isOutlined != prevCand) transitions++
                    prevCand = isOutlined
                }

                val frac = rowCand.toDouble() / bandW
                if (transitions >= 12 && frac in 0.008..0.42) {
                    rows++
                    gap = 0
                    if (runStart < 0) runStart = ry
                    curRun = ry - runStart + 1
                    if (curRun > bestRun) {
                        bestRun = curRun
                        bestStart = runStart
                        bestEnd = ry
                    }
                } else {
                    gap++
                    if (gap > 3) {
                        runStart = -1
                        curRun = 0
                    }
                }
            }

            val bandHeightPct = if (bestRun > 0) bestRun.toDouble() / h else 0.0
            val centerRel = if (totalCand > 0) (sumWeightedX.toDouble() / totalCand) / bandW else 0.0
            if (rows >= 5 && bandHeightPct in 0.020..0.16 && totalCand > 0 && abs(centerRel - 0.50) <= 0.18 && bestStart >= 0 && bestEnd >= bestStart) {
                val snapY0 = max(0, bestStart - 2)
                val snapY1 = min(h - 1, bestEnd + 2)
                val mask = extractMask(frame, bandX0, bandX1, snapY0, snapY1, true)
                return HardsubFrameAnalysis(
                    width = w, height = h, pictureActive = picActive,
                    hasBottomBlackBar = hasBottomBlackBar, barTopY = barTopY,
                    fullFrameHit = true, fullFrameTextRows = rows,
                    fullFrameScore = min(100, 45 + rows * 3),
                    bandRowStart = snapY0, bandRowEnd = snapY1, bandMask = mask
                )
            }
        }

        return HardsubFrameAnalysis(width = w, height = h, pictureActive = picActive, hasBottomBlackBar = hasBottomBlackBar, barTopY = barTopY)
    }

    private fun extractMask(frame: RawVideoFrame, x0: Int, x1: Int, y0: Int, y1: Int, requireOutline: Boolean): ByteArray {
        val bw = max(1, x1 - x0 + 1)
        val bh = max(1, y1 - y0 + 1)
        val out = ByteArray(bw * bh)
        for (dy in 0 until bh) {
            val y = y0 + dy
            for (dx in 0 until bw) {
                val x = x0 + dx
                val c = frame.pixels[y * frame.width + x]
                val l = luma(c)
                val mark = if (requireOutline) isOutlinedBrightPixel(c, l) else isTextColorPixel(c, l)
                out[dy * bw + dx] = if (mark) 1 else 0
            }
        }
        return out
    }

    fun compareFramePair(f1: RawVideoFrame?, f2: RawVideoFrame?): HardsubPairResult {
        val a1 = analyzeFrame(f1)
        val a2 = analyzeFrame(f2)
        if (f1 == null || f2 == null || f1.width != f2.width || f1.height != f2.height || f1.width < 32 || f1.height < 32) {
            return HardsubPairResult(a1, a2, confirmedLetterbox = a1.letterboxHit && a2.letterboxHit)
        }
        val bandX0 = max(2, (f1.width * 0.10).toInt())
        val bandX1 = min(f1.width - 3, (f1.width * 0.90).toInt())
        val bw = bandX1 - bandX0 + 1

        if (a1.letterboxHit && a2.letterboxHit) {
            val y0 = max(a1.bandRowStart, a2.bandRowStart)
            val y1 = min(a1.bandRowEnd, a2.bandRowEnd)
            val stat = computeStationarity(f1, f2, bandX0, bandX1, y0, y1, false)
            return HardsubPairResult(
                a1, a2,
                confirmedLetterbox = stat >= SharedRules.current.stationarityThreshold,
                bandRowStart = a1.bandRowStart,
                bandRowEnd = a1.bandRowEnd,
                stationarityRatio = stat,
                bandMask = a1.bandMask,
                bandWidth = bw
            )
        }
        if (a1.fullFrameHit && a2.fullFrameHit) {
            val y0 = max(a1.bandRowStart, a2.bandRowStart)
            val y1 = min(a1.bandRowEnd, a2.bandRowEnd)
            val stat = computeStationarity(f1, f2, bandX0, bandX1, y0, y1, true)
            return HardsubPairResult(
                a1, a2,
                hasFullFrameCandidate = stat >= SharedRules.current.stationarityThreshold,
                bandRowStart = a1.bandRowStart,
                bandRowEnd = a1.bandRowEnd,
                stationarityRatio = stat,
                bandMask = a1.bandMask,
                bandWidth = bw
            )
        }
        return HardsubPairResult(a1, a2)
    }

    private fun computeStationarity(
        f1: RawVideoFrame, f2: RawVideoFrame, x0: Int, x1: Int, y0: Int, y1: Int, requireOutline: Boolean
    ): Double {
        if (y1 < y0 || x1 < x0) return 0.0
        var cand = 0
        var same = 0
        for (y in y0..y1) {
            for (x in x0..x1) {
                val c1 = f1.pixels[y * f1.width + x]
                val l1 = luma(c1)
                val isText = if (requireOutline) isOutlinedBrightPixel(c1, l1) else isTextColorPixel(c1, l1)
                if (!isText) continue
                cand++
                val c2 = f2.pixels[y * f2.width + x]
                val dr = abs(((c1 ushr 16) and 0xFF) - ((c2 ushr 16) and 0xFF))
                val dg = abs(((c1 ushr 8) and 0xFF) - ((c2 ushr 8) and 0xFF))
                val db = abs((c1 and 0xFF) - (c2 and 0xFF))
                if (dr + dg + db <= 45) same++
            }
        }
        if (cand < 15) return 0.0
        return same.toDouble() / cand
    }

    fun hasSubtitleChangedBetween(a: HardsubPairResult?, b: HardsubPairResult?): Boolean {
        if (a == null || b == null || a.bandMask.isEmpty() || b.bandMask.isEmpty()) return false
        if (a.bandWidth != b.bandWidth || a.bandWidth <= 0) return true
        if (abs(a.bandRowStart - b.bandRowStart) > 8) return true
        val minLen = min(a.bandMask.size, b.bandMask.size)
        if (minLen < 20) return true
        var unionMask = 0
        var diffMask = 0
        for (i in 0 until minLen) {
            val m1 = a.bandMask[i].toInt() != 0
            val m2 = b.bandMask[i].toInt() != 0
            if (m1 || m2) unionMask++
            if (m1 != m2) diffMask++
        }
        if (unionMask < 10) return false
        return diffMask.toDouble() / unionMask >= SharedRules.current.maskChangeThreshold
    }
}
