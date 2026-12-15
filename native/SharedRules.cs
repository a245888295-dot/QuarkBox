using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace QuarkBoxNative
{
    public sealed class SharedRulesConfig
    {
        public string HardsubFilenameRegex = @"(?:内嵌|硬字幕|硬中|硬压|中英硬字|双语硬字|hardsub|hcsub|burned[\s._\-]?in|[\s._\-\[]hc[\s._\-\]])";

        // hardsubThresholds
        public int LetterboxDarkLum = 18;
        public int LetterboxRowDarkLum = 22;
        public int LetterboxStrokeLum = 140;
        public int LetterboxMaxChannel = 160;
        public int MinLetterboxTextRows = 5;
        public double StationarityThreshold = 0.70;
        public double MaskChangeThreshold = 0.15;

        // subtitleScoring
        public double MinRuntimeRatio = 0.55;
        public double MaxRuntimeOverSec = 90.0;
        public double ClusterTightSec = 6.0;
        public int ClusterTightBonus = 220;
        public double ClusterWideSec = 15.0;
        public int ClusterWideBonus = 80;
        public double OutlierSec = 45.0;
        public int OutlierPenalty = 180;
        public int ExactYearBonus = 120;
        public Dictionary<string, string> ChineseAliasMap = new Dictionary<string, string>
        {
            { "复联", "复仇者联盟" },
            { "钢炼", "钢之炼金术师" },
            { "权游", "权力的游戏" }
        };

        public List<string> DocumentaryKeywords = new List<string>();
        public List<string> AnimeKeywords = new List<string>();
        public List<string> VarietyKeywords = new List<string>();
        public bool LoadedFromFile = false;
        public string LoadedPath = "";
    }

    public static class SharedRules
    {
        private static SharedRulesConfig _overrideCfg;
        private static readonly Lazy<SharedRulesConfig> _lazy = new Lazy<SharedRulesConfig>(LoadInternal);
        public static SharedRulesConfig Current { get { return _overrideCfg ?? _lazy.Value; } }

        public static SharedRulesConfig LoadFromFile(string path)
        {
            var cfg = ParseFile(path);
            if (cfg.LoadedFromFile) _overrideCfg = cfg;
            return cfg;
        }

        private static SharedRulesConfig LoadInternal()
        {
            var cfg = new SharedRulesConfig();
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? "";
                string cwd = Directory.GetCurrentDirectory();
                string[] candidates = new[]
                {
                    Path.Combine(baseDir, "rules.json"),
                    Path.Combine(baseDir, "shared", "rules.json"),
                    Path.GetFullPath(Path.Combine(baseDir, "..", "shared", "rules.json")),
                    Path.GetFullPath(Path.Combine(baseDir, "..", "..", "shared", "rules.json")),
                    Path.Combine(cwd, "rules.json"),
                    Path.Combine(cwd, "shared", "rules.json")
                };
                string chosen = null;
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (!string.IsNullOrEmpty(candidates[i]) && File.Exists(candidates[i]))
                    {
                        chosen = candidates[i];
                        break;
                    }
                }
                if (chosen == null) return cfg;
                return ParseFile(chosen);
            }
            catch
            {
                return cfg;
            }
        }

        private static SharedRulesConfig ParseFile(string chosen)
        {
            var cfg = new SharedRulesConfig();
            try
            {
                if (string.IsNullOrEmpty(chosen) || !File.Exists(chosen)) return cfg;

                string text = File.ReadAllText(chosen, Encoding.UTF8);
                var js = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                var root = js.DeserializeObject(text) as Dictionary<string, object>;
                if (root == null) return cfg;

                string hsRe = JsonHelper.Str(root, "hardsubFilenameRegex");
                if (!string.IsNullOrEmpty(hsRe)) cfg.HardsubFilenameRegex = hsRe;

                var hs = JsonHelper.Dict(root, "hardsubThresholds");
                if (hs != null)
                {
                    cfg.LetterboxDarkLum = JsonHelper.Int(hs, "letterboxDarkLum", cfg.LetterboxDarkLum);
                    cfg.LetterboxRowDarkLum = JsonHelper.Int(hs, "letterboxRowDarkLum", cfg.LetterboxRowDarkLum);
                    cfg.LetterboxStrokeLum = JsonHelper.Int(hs, "letterboxStrokeLum", cfg.LetterboxStrokeLum);
                    cfg.LetterboxMaxChannel = JsonHelper.Int(hs, "letterboxMaxChannel", cfg.LetterboxMaxChannel);
                    cfg.MinLetterboxTextRows = JsonHelper.Int(hs, "minLetterboxTextRows", cfg.MinLetterboxTextRows);
                    double st = JsonHelper.Double(hs, "stationarityThreshold");
                    if (st > 0) cfg.StationarityThreshold = st;
                    double mc = JsonHelper.Double(hs, "maskChangeThreshold");
                    if (mc > 0) cfg.MaskChangeThreshold = mc;
                }

                var sub = JsonHelper.Dict(root, "subtitleScoring");
                if (sub != null)
                {
                    double mr = JsonHelper.Double(sub, "minRuntimeRatio");
                    if (mr > 0) cfg.MinRuntimeRatio = mr;
                    double mo = JsonHelper.Double(sub, "maxRuntimeOverSec");
                    if (mo > 0) cfg.MaxRuntimeOverSec = mo;
                    double ct = JsonHelper.Double(sub, "clusterTightSec");
                    if (ct > 0) cfg.ClusterTightSec = ct;
                    cfg.ClusterTightBonus = JsonHelper.Int(sub, "clusterTightBonus", cfg.ClusterTightBonus);
                    double cw = JsonHelper.Double(sub, "clusterWideSec");
                    if (cw > 0) cfg.ClusterWideSec = cw;
                    cfg.ClusterWideBonus = JsonHelper.Int(sub, "clusterWideBonus", cfg.ClusterWideBonus);
                    double os = JsonHelper.Double(sub, "outlierSec");
                    if (os > 0) cfg.OutlierSec = os;
                    cfg.OutlierPenalty = JsonHelper.Int(sub, "outlierPenalty", cfg.OutlierPenalty);
                    cfg.ExactYearBonus = JsonHelper.Int(sub, "exactYearBonus", cfg.ExactYearBonus);

                    var am = JsonHelper.Dict(sub, "chineseAliasMap");
                    if (am != null && am.Count > 0)
                    {
                        var map = new Dictionary<string, string>();
                        foreach (var kv in am)
                        {
                            string v = kv.Value != null ? kv.Value.ToString() : "";
                            if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(v))
                                map[kv.Key] = v;
                        }
                        if (map.Count > 0) cfg.ChineseAliasMap = map;
                    }
                }

                var mp = JsonHelper.Dict(root, "mediaParser");
                if (mp != null)
                {
                    cfg.DocumentaryKeywords = JsonHelper.StrList(mp, "documentaryKeywords");
                    cfg.AnimeKeywords = JsonHelper.StrList(mp, "animeKeywords");
                    cfg.VarietyKeywords = JsonHelper.StrList(mp, "varietyKeywords");
                }
                cfg.LoadedFromFile = true;
                cfg.LoadedPath = chosen;
            }
            catch { }
            return cfg;
        }
    }
}
