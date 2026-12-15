using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuarkBoxNative
{
    public class RawVideoFrame
    {
        public int Width;
        public int Height;
        public byte[] Bgra;
    }

    public class HardsubFrameAnalysis
    {
        public int Width;
        public int Height;
        public bool PictureActive;
        public bool HasBottomBlackBar;
        public int BarTopY;
        public bool LetterboxHit;
        public int LetterboxTextRows;
        public int LetterboxScore;
        public bool FullFrameHit;
        public int FullFrameTextRows;
        public int FullFrameScore;
        public int BandRowStart;
        public int BandRowEnd;
        public byte[] BandMask;
        public byte[] BandLuma;
    }

    public class HardsubPairResult
    {
        public HardsubFrameAnalysis Frame1;
        public HardsubFrameAnalysis Frame2;
        public bool ConfirmedLetterbox;
        public bool HasFullFrameCandidate;
        public int BandRowStart;
        public int BandRowEnd;
        public double StationarityRatio;
        public byte[] BandMask;
        public byte[] BandLuma;
        public int BandWidth;
        public int BandHeight;
    }

    public static class HardsubDetector
    {
        private static readonly Lazy<Regex> ExplicitHardsubRe = new Lazy<Regex>(delegate
        {
            return new Regex(SharedRules.Current.HardsubFilenameRegex, RegexOptions.IgnoreCase | RegexOptions.Compiled);
        });

        public static bool HasExplicitHardsubFilename(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            return ExplicitHardsubRe.Value.IsMatch(fileName);
        }

        public static RawVideoFrame DecodeImageFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (dec.Frames == null || dec.Frames.Count == 0) return null;
                    BitmapSource src = dec.Frames[0];
                    if (src.PixelWidth > 640)
                    {
                        double scale = 640.0 / src.PixelWidth;
                        src = new TransformedBitmap(src, new ScaleTransform(scale, scale));
                    }
                    if (src.Format != PixelFormats.Bgra32)
                    {
                        src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                    }
                    int w = src.PixelWidth;
                    int h = src.PixelHeight;
                    if (w < 32 || h < 32) return null;
                    int stride = w * 4;
                    byte[] buf = new byte[stride * h];
                    src.CopyPixels(buf, stride, 0);
                    return new RawVideoFrame { Width = w, Height = h, Bgra = buf };
                }
            }
            catch
            {
                return null;
            }
        }

        public static HardsubFrameAnalysis AnalyzeImageFile(string path)
        {
            var f = DecodeImageFile(path);
            return f != null ? AnalyzeFrame(f) : new HardsubFrameAnalysis();
        }

        private static int LumaAt(byte[] bgra, int stride, int x, int y)
        {
            int idx = y * stride + x * 4;
            int b = bgra[idx];
            int g = bgra[idx + 1];
            int r = bgra[idx + 2];
            return (r * 77 + g * 150 + b * 29) >> 8;
        }

        private static bool IsTextColorPixel(byte[] bgra, int idx, int luma)
        {
            var rcfg = SharedRules.Current;
            if (luma >= rcfg.LetterboxStrokeLum) return true;
            int b = bgra[idx];
            int g = bgra[idx + 1];
            int r = bgra[idx + 2];
            int maxC = Math.Max(r, Math.Max(g, b));
            return maxC >= rcfg.LetterboxMaxChannel;
        }

        private static bool IsOutlinedBrightPixel(byte[] bgra, int idx, int luma)
        {
            if (luma >= 190) return true;
            int b = bgra[idx];
            int g = bgra[idx + 1];
            int r = bgra[idx + 2];
            // Yellow / amber / orange subtitles used widely by fansubs
            return r >= 185 && g >= 125 && b <= 155;
        }

        public static HardsubFrameAnalysis AnalyzeFrame(RawVideoFrame frame)
        {
            var res = new HardsubFrameAnalysis();
            if (frame == null || frame.Bgra == null || frame.Width < 32 || frame.Height < 32) return res;
            int w = frame.Width;
            int h = frame.Height;
            int stride = w * 4;
            byte[] bgra = frame.Bgra;
            res.Width = w;
            res.Height = h;

            // 1. Check bottom left & right margins (y in [88%..97%], x in [2%..10%] and [90%..98%]) for letterbox black bars
            int marginYStart = Math.Max(0, (int)(h * 0.88));
            int marginYEnd = Math.Min(h - 2, (int)(h * 0.97));
            int leftX0 = Math.Max(0, (int)(w * 0.02));
            int leftX1 = Math.Max(leftX0 + 1, (int)(w * 0.10));
            int rightX0 = Math.Min(w - 2, (int)(w * 0.90));
            int rightX1 = Math.Min(w - 1, (int)(w * 0.98));

            int darkLum = SharedRules.Current.LetterboxDarkLum;
            int rowDarkLum = SharedRules.Current.LetterboxRowDarkLum;
            int marginTotal = 0;
            int marginBlack = 0;
            for (int y = marginYStart; y <= marginYEnd; y += 2)
            {
                for (int x = leftX0; x <= leftX1; x += 2)
                {
                    marginTotal++;
                    if (LumaAt(bgra, stride, x, y) < darkLum) marginBlack++;
                }
                for (int x = rightX0; x <= rightX1; x += 2)
                {
                    marginTotal++;
                    if (LumaAt(bgra, stride, x, y) < darkLum) marginBlack++;
                }
            }
            bool hasMarginBlack = marginTotal > 0 && ((double)marginBlack / marginTotal) >= 0.85;

            int barTopY = h - 1;
            if (hasMarginBlack)
            {
                int scanLimit = Math.Max(4, (int)(h * 0.25));
                barTopY = marginYStart;
                for (int y = marginYStart; y >= scanLimit; y--)
                {
                    int rowTot = 0;
                    int rowBlk = 0;
                    for (int x = leftX0; x <= leftX1; x += 2) { rowTot++; if (LumaAt(bgra, stride, x, y) < rowDarkLum) rowBlk++; }
                    for (int x = rightX0; x <= rightX1; x += 2) { rowTot++; if (LumaAt(bgra, stride, x, y) < rowDarkLum) rowBlk++; }
                    if (rowTot > 0 && ((double)rowBlk / rowTot) >= 0.85)
                        barTopY = y;
                    else
                        break;
                }
                res.HasBottomBlackBar = (h - barTopY) >= Math.Max(14, (int)(h * 0.06));
                res.BarTopY = barTopY;
            }

            // 2. Picture activity check (avoid black fade-in/out screens triggering false positives)
            int picY0 = Math.Max(2, (int)(h * 0.08));
            int picY1 = res.HasBottomBlackBar ? Math.Max(picY0 + 6, Math.Min((int)(h * 0.72), barTopY - 3)) : (int)(h * 0.72);
            int picX0 = (int)(w * 0.12);
            int picX1 = (int)(w * 0.88);
            long sumL = 0;
            long sumSq = 0;
            int picCount = 0;
            for (int y = picY0; y < picY1; y += 4)
            {
                for (int x = picX0; x < picX1; x += 4)
                {
                    int l = LumaAt(bgra, stride, x, y);
                    sumL += l;
                    sumSq += (long)l * l;
                    picCount++;
                }
            }
            if (picCount > 0)
            {
                double meanL = (double)sumL / picCount;
                double variance = Math.Max(0, (double)sumSq / picCount - meanL * meanL);
                double stdDev = Math.Sqrt(variance);
                res.PictureActive = meanL > 16.0 || stdDev > 10.0;
            }

            int bandX0 = Math.Max(2, (int)(w * 0.10));
            int bandX1 = Math.Min(w - 3, (int)(w * 0.90));
            int bandW = bandX1 - bandX0 + 1;

            // 3. Detector A: Letterbox Black-Bar Subtitle
            if (res.HasBottomBlackBar && res.PictureActive && bandW > 20)
            {
                int lbY0 = Math.Min(h - 4, barTopY + 2);
                int lbY1 = h - 3;
                int textRows = 0;
                int runStart = -1;
                int maxRun = 0;
                int bestY0 = lbY0;
                int bestY1 = lbY0;
                long sumWeightedX = 0;
                long brightCountTotal = 0;

                for (int y = lbY0; y <= lbY1; y++)
                {
                    int bright = 0;
                    int transitions = 0;
                    int prevLuma = LumaAt(bgra, stride, bandX0, y);
                    int prevLuma2 = prevLuma;
                    for (int x = bandX0; x <= bandX1; x++)
                    {
                        int idx = y * stride + x * 4;
                        int l = (bgra[idx + 2] * 77 + bgra[idx + 1] * 150 + bgra[idx] * 29) >> 8;
                        if (IsTextColorPixel(bgra, idx, l))
                        {
                            bright++;
                            sumWeightedX += (x - bandX0);
                            brightCountTotal++;
                        }
                        if (x - bandX0 >= 2 && Math.Abs(l - prevLuma2) >= 85)
                        {
                            transitions++;
                        }
                        prevLuma2 = prevLuma;
                        prevLuma = l;
                    }
                    double frac = (double)bright / bandW;
                    bool isTextRow = transitions >= 10 && frac >= 0.008 && frac <= 0.55;
                    if (isTextRow)
                    {
                        textRows++;
                        if (runStart < 0) runStart = y;
                        if (y - runStart + 1 > maxRun)
                        {
                            maxRun = y - runStart + 1;
                            bestY0 = runStart;
                            bestY1 = y;
                        }
                    }
                    else
                    {
                        runStart = -1;
                    }
                }

                double centerRel = brightCountTotal > 0 ? ((double)sumWeightedX / brightCountTotal) / bandW : 0.0;
                bool centered = brightCountTotal > 0 && Math.Abs(centerRel - 0.50) <= 0.24;
                if (textRows >= SharedRules.Current.MinLetterboxTextRows && maxRun >= 3 && centered)
                {
                    res.LetterboxHit = true;
                    res.LetterboxTextRows = textRows;
                    res.LetterboxScore = Math.Min(100, 50 + textRows * 3);
                    res.BandRowStart = lbY0;
                    res.BandRowEnd = lbY1;
                    ExtractBandSnapshot(frame, bandX0, bandX1, lbY0, lbY1, false, out res.BandMask, out res.BandLuma);
                    return res;
                }
            }

            // 4. Detector B: Full-Frame Outlined Text Detection
            if (res.PictureActive && bandW > 20)
            {
                int ffY0 = Math.Max(3, (int)(h * 0.72));
                int ffY1 = Math.Min(h - 4, (int)(h * 0.96));
                int rows = 0;
                int curRun = 0;
                int runStart = -1;
                int bestStart = -1;
                int bestEnd = -1;
                int bestRun = 0;
                long sumWeightedX = 0;
                long totalCand = 0;
                int gap = 0;

                for (int y = ffY0; y <= ffY1; y++)
                {
                    int rowCand = 0;
                    int transitions = 0;
                    bool prevCand = false;
                    for (int x = bandX0; x <= bandX1; x++)
                    {
                        int idx = y * stride + x * 4;
                        int l = (bgra[idx + 2] * 77 + bgra[idx + 1] * 150 + bgra[idx] * 29) >> 8;
                        bool isOutlinedCand = false;
                        if (IsOutlinedBrightPixel(bgra, idx, l))
                        {
                            // Check dark outline/shadow neighbor within +-3px
                            bool hasDarkOutline = false;
                            int xMin = Math.Max(0, x - 3);
                            int xMax = Math.Min(w - 1, x + 3);
                            int yMin = Math.Max(0, y - 3);
                            int yMax = Math.Min(h - 1, y + 3);
                            for (int ny = yMin; ny <= yMax && !hasDarkOutline; ny++)
                            {
                                if (LumaAt(bgra, stride, x, ny) <= 55) hasDarkOutline = true;
                            }
                            if (!hasDarkOutline)
                            {
                                for (int nx = xMin; nx <= xMax && !hasDarkOutline; nx++)
                                {
                                    if (LumaAt(bgra, stride, nx, y) <= 55) hasDarkOutline = true;
                                }
                            }
                            isOutlinedCand = hasDarkOutline;
                        }
                        if (isOutlinedCand)
                        {
                            rowCand++;
                            sumWeightedX += (x - bandX0);
                            totalCand++;
                        }
                        if (isOutlinedCand != prevCand)
                        {
                            transitions++;
                        }
                        prevCand = isOutlinedCand;
                    }

                    double frac = (double)rowCand / bandW;
                    bool hitRow = transitions >= 12 && frac >= 0.008 && frac <= 0.42;
                    if (hitRow)
                    {
                        rows++;
                        gap = 0;
                        if (runStart < 0) runStart = y;
                        curRun = y - runStart + 1;
                        if (curRun > bestRun)
                        {
                            bestRun = curRun;
                            bestStart = runStart;
                            bestEnd = y;
                        }
                    }
                    else
                    {
                        gap++;
                        if (gap > 3)
                        {
                            runStart = -1;
                            curRun = 0;
                        }
                    }
                }

                double bandHeightPct = bestRun > 0 ? (double)bestRun / h : 0.0;
                double centerRel = totalCand > 0 ? ((double)sumWeightedX / totalCand) / bandW : 0.0;
                bool centered = totalCand > 0 && Math.Abs(centerRel - 0.50) <= 0.18;
                if (rows >= 5 && bandHeightPct >= 0.020 && bandHeightPct <= 0.16 && centered && bestStart >= 0 && bestEnd >= bestStart)
                {
                    int snapY0 = Math.Max(0, bestStart - 2);
                    int snapY1 = Math.Min(h - 1, bestEnd + 2);
                    res.FullFrameHit = true;
                    res.FullFrameTextRows = rows;
                    res.FullFrameScore = Math.Min(100, 45 + rows * 3);
                    res.BandRowStart = snapY0;
                    res.BandRowEnd = snapY1;
                    ExtractBandSnapshot(frame, bandX0, bandX1, snapY0, snapY1, true, out res.BandMask, out res.BandLuma);
                }
            }

            return res;
        }

        private static void ExtractBandSnapshot(
            RawVideoFrame frame, int x0, int x1, int y0, int y1, bool requireOutline,
            out byte[] maskOut, out byte[] lumaOut)
        {
            int bw = Math.Max(1, x1 - x0 + 1);
            int bh = Math.Max(1, y1 - y0 + 1);
            maskOut = new byte[bw * bh];
            lumaOut = new byte[bw * bh];
            int stride = frame.Width * 4;
            byte[] bgra = frame.Bgra;
            for (int dy = 0; dy < bh; dy++)
            {
                int y = y0 + dy;
                for (int dx = 0; dx < bw; dx++)
                {
                    int x = x0 + dx;
                    int idx = y * stride + x * 4;
                    int l = (bgra[idx + 2] * 77 + bgra[idx + 1] * 150 + bgra[idx] * 29) >> 8;
                    int oIdx = dy * bw + dx;
                    lumaOut[oIdx] = (byte)Math.Max(0, Math.Min(255, l));
                    bool mark = requireOutline ? IsOutlinedBrightPixel(bgra, idx, l) : IsTextColorPixel(bgra, idx, l);
                    maskOut[oIdx] = (byte)(mark ? 1 : 0);
                }
            }
        }

        public static HardsubPairResult CompareFramePair(RawVideoFrame f1, RawVideoFrame f2)
        {
            var res = new HardsubPairResult();
            var a1 = AnalyzeFrame(f1);
            var a2 = AnalyzeFrame(f2);
            res.Frame1 = a1;
            res.Frame2 = a2;

            if (f1 == null || f2 == null || f1.Width != f2.Width || f1.Height != f2.Height || f1.Width < 32 || f1.Height < 32)
            {
                res.ConfirmedLetterbox = a1.LetterboxHit && a2.LetterboxHit;
                return res;
            }

            int w = f1.Width;
            int h = f1.Height;
            int bandX0 = Math.Max(2, (int)(w * 0.10));
            int bandX1 = Math.Min(w - 3, (int)(w * 0.90));
            int bw = bandX1 - bandX0 + 1;

            if (a1.LetterboxHit && a2.LetterboxHit)
            {
                int y0 = Math.Max(a1.BandRowStart, a2.BandRowStart);
                int y1 = Math.Min(a1.BandRowEnd, a2.BandRowEnd);
                double stat = ComputeMaskColorStationarity(f1, f2, bandX0, bandX1, y0, y1, false);
                res.StationarityRatio = stat;
                res.ConfirmedLetterbox = stat >= SharedRules.Current.StationarityThreshold;
                res.BandRowStart = a1.BandRowStart;
                res.BandRowEnd = a1.BandRowEnd;
                res.BandMask = a1.BandMask;
                res.BandLuma = a1.BandLuma;
                res.BandWidth = bw;
                res.BandHeight = Math.Max(1, a1.BandRowEnd - a1.BandRowStart + 1);
                return res;
            }

            if (a1.FullFrameHit && a2.FullFrameHit)
            {
                int overlapY0 = Math.Max(a1.BandRowStart, a2.BandRowStart);
                int overlapY1 = Math.Min(a1.BandRowEnd, a2.BandRowEnd);
                if (overlapY1 >= overlapY0)
                {
                    double stat = ComputeMaskColorStationarity(f1, f2, bandX0, bandX1, overlapY0, overlapY1, true);
                    res.StationarityRatio = stat;
                    if (stat >= SharedRules.Current.StationarityThreshold)
                    {
                        res.HasFullFrameCandidate = true;
                        res.BandRowStart = a1.BandRowStart;
                        res.BandRowEnd = a1.BandRowEnd;
                        res.BandMask = a1.BandMask;
                        res.BandLuma = a1.BandLuma;
                        res.BandWidth = bw;
                        res.BandHeight = Math.Max(1, a1.BandRowEnd - a1.BandRowStart + 1);
                    }
                }
            }

            return res;
        }

        private static double ComputeMaskColorStationarity(
            RawVideoFrame f1, RawVideoFrame f2, int x0, int x1, int y0, int y1, bool requireOutline)
        {
            if (y1 < y0 || x1 < x0) return 0.0;
            int s1 = f1.Width * 4;
            int s2 = f2.Width * 4;
            byte[] b1 = f1.Bgra;
            byte[] b2 = f2.Bgra;
            int cand = 0;
            int same = 0;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    int i1 = y * s1 + x * 4;
                    int i2 = y * s2 + x * 4;
                    int l1 = (b1[i1 + 2] * 77 + b1[i1 + 1] * 150 + b1[i1] * 29) >> 8;
                    bool isText = requireOutline ? IsOutlinedBrightPixel(b1, i1, l1) : IsTextColorPixel(b1, i1, l1);
                    if (!isText) continue;
                    cand++;
                    int diff = Math.Abs(b1[i1] - b2[i2]) + Math.Abs(b1[i1 + 1] - b2[i2 + 1]) + Math.Abs(b1[i1 + 2] - b2[i2 + 2]);
                    if (diff <= 45) same++;
                }
            }
            if (cand < 15) return 0.0;
            return (double)same / cand;
        }

        public static bool HasSubtitleChangedBetween(HardsubPairResult a, HardsubPairResult b)
        {
            if (a == null || b == null || a.BandMask == null || b.BandMask == null) return false;
            if (a.BandWidth != b.BandWidth || a.BandWidth <= 0) return true;
            // Compare relative text-row occupancy / center overlap; if vertical shift or content changed >= 15%, it's live dialogue
            if (Math.Abs(a.BandRowStart - b.BandRowStart) > 8) return true;
            int minLen = Math.Min(a.BandMask.Length, b.BandMask.Length);
            if (minLen < 20) return true;
            int unionMask = 0;
            int diffMask = 0;
            for (int i = 0; i < minLen; i++)
            {
                bool m1 = a.BandMask[i] != 0;
                bool m2 = b.BandMask[i] != 0;
                if (m1 || m2) unionMask++;
                if (m1 != m2) diffMask++;
            }
            if (unionMask < 10) return false;
            double diffRatio = (double)diffMask / unionMask;
            return diffRatio >= SharedRules.Current.MaskChangeThreshold;
        }
    }
}
