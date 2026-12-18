using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using SlimmerLauncher.Models;

namespace SlimmerLauncher.Services;

public static class SlimmerEngine
{
    public static readonly string[] VideoSearchPaths =
    [
        @"GenshinImpact_Data\StreamingAssets\VideoAssets\StandaloneWindows64",
        @"GenshinImpact_Data\Persistent\VideoAssets\StandaloneWindows64"
    ];

    public static readonly string[] UgcSearchPaths =
    [
        @"GenshinImpact_Data\StreamingAssets\AudioAssets\BeyondUGC",
        @"GenshinImpact_Data\Persistent\AudioAssets\BeyondUGC"
    ];

    public static readonly string[] PatternsSnezhnaya73 =
    [
        "*AQ7033*", "*AQ7034*", "*AQ7035*", "*AQ7036*", "*AQ7037*", "*ZD73*", "*AQ73*", "*LQ18*"
    ];

    public static readonly string[] PatternsBoy = ["*Boy*.usm*", "*PlayerBoy*.usm*"];
    public static readonly string[] PatternsGirl = ["*Girl*.usm*", "*PlayerGirl*.usm*"];

    public static IReadOnlyList<RegionCategoryDefinition> Categories { get; } =
    [
        new RegionCategoryDefinition
        {
            Id = "Mondstadt", Name = "1. Mondstadt",
            Subtitle = "Prologue (Cs_102*), Venti, Stormterror",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*Mengde*", "*MDAQ*", "*Venti*", "*WDLQ*", "*Ambor*", "*Cs_102*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Liyue", Name = "2. Liyue",
            Subtitle = "Archon Quests, Shenhe, Yunjin, Xiao, Lantern Rite",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*LiYue*", "*LYAQ*", "*LY_*", "*LQ10*", "*LQ11*", "*XiaoPersonal*", "*ShenheBattle*", "*YunjinOpera*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Inazuma", Name = "3. Inazuma",
            Subtitle = "Raiden Shogun, Kazuha, Story & Archon Quests",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*Inazuma*", "*DaoQi*", "*200803*", "*200806*", "*200919*", "*201104*", "*200211*", "*LQ12*", "*ShougunBoss*", "*WanYeXian*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Sumeru", Name = "4. Sumeru",
            Subtitle = "Akasha, Nahida, Scaramouche, Desert Quests",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*Sumeru*", "*Xm_*", "*LQ13*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Fontaine", Name = "5. Fontaine",
            Subtitle = "Masquerade of the Guilty, Furina, Neuvillette",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*Fontaine*", "*LQ14*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Natlan", Name = "6. Natlan",
            Subtitle = "Incandescent Ode of Resurrection, Mavuika",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*Natlan*", "*LQ15*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "NodKrai", Name = "7. Nod-Krai",
            Subtitle = "Nod-Krai Prelude & World Quests",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*NodKrai*", "*NK_*", "*LQ16*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Snezhnaya72", Name = "8. Snezhnaya 7.0–7.2 (Up to 7.2)",
            Subtitle = "AQ7008–AQ7031 - Safe before playing 7.3 AQ",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*AQ7008*", "*AQ7009*", "*AQ7013*", "*AQ7017*", "*AQ7019*", "*AQ7020*", "*AQ7023*", "*AQ7025*", "*AQ7031*", "*ZD70*", "*ZD71*", "*ZD72*", "*AQ70_*", "*AQ71*", "*AQ72*", "*LQ17*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Snezhnaya73", Name = "8b. Snezhnaya 7.3 (7.3 AQ)",
            Subtitle = "WARNING: Finish 7.3 Archon Quest before stubbing!",
            SearchPaths = VideoSearchPaths,
            Patterns = PatternsSnezhnaya73,
            SafePreset = false,
            IsWarning = true
        },
        new RegionCategoryDefinition
        {
            Id = "Misc", Name = "9. Expired Events & Misc",
            Subtitle = "BattlePass, Reunion, Backstory, Seasonal Events (incl. 7.3 EQ)",
            SearchPaths = VideoSearchPaths,
            Patterns = ["*battlePass*", "*ChangeWeather*", "*EQ*", "*FD_*", "*GY*", "*Memories*", "*Reunion*", "*ShieldingResources*", "*Backstory*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "UGC", Name = "10. UGC Cache (BeyondUGC)",
            Subtitle = "Miliastra Wonderland / BeyondUGC Audio Cache",
            SearchPaths = UgcSearchPaths,
            Patterns = ["*"],
            SafePreset = true
        },
        new RegionCategoryDefinition
        {
            Id = "Boy", Name = "11. 'Boy' Traveler Cutscenes",
            Subtitle = "Stub Aether variants (up to 7.2, keeps 7.3 AQ)",
            SearchPaths = VideoSearchPaths,
            Patterns = PatternsBoy,
            ExcludePatterns = PatternsSnezhnaya73,
            IsGenderOption = true
        },
        new RegionCategoryDefinition
        {
            Id = "Girl", Name = "12. 'Girl' Traveler Cutscenes",
            Subtitle = "Stub Lumine variants (up to 7.2, keeps 7.3 AQ)",
            SearchPaths = VideoSearchPaths,
            Patterns = PatternsGirl,
            ExcludePatterns = PatternsSnezhnaya73,
            IsGenderOption = true
        }
    ];

    public static bool MatchesAnyPattern(string name, string[] patterns)
    {
        foreach (var pat in patterns)
        {
            if (pat == "*") return true;
            var regex = "^" + Regex.Escape(pat).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            if (Regex.IsMatch(name, regex, RegexOptions.IgnoreCase)) return true;
        }
        return false;
    }

    public static void RemoveFileLock(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var fi = new FileInfo(path);
            if (fi.IsReadOnly) fi.IsReadOnly = false;
            var sec = fi.GetAccessControl();
            var rules = sec.GetAccessRules(true, true, typeof(SecurityIdentifier));
            bool modified = false;
            foreach (FileSystemAccessRule r in rules)
            {
                if (r.AccessControlType == AccessControlType.Deny)
                {
                    sec.RemoveAccessRuleSpecific(r);
                    modified = true;
                }
            }
            if (modified) fi.SetAccessControl(sec);
        }
        catch { }
    }

    public static List<RegionCategoryRow> ScanCategories(string gameRoot, IReadOnlyDictionary<string, bool>? previousChecks = null)
    {
        var rows = new List<RegionCategoryRow>();
        foreach (var def in Categories)
        {
            var matched = new List<string>();
            long activeBytes = 0;
            int stubbedCount = 0;

            foreach (var rel in def.SearchPaths)
            {
                var dir = Path.Combine(gameRoot, rel);
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
                {
                    var fn = Path.GetFileName(file);
                    if (!MatchesAnyPattern(fn, def.Patterns)) continue;
                    if (def.ExcludePatterns.Length > 0 && MatchesAnyPattern(fn, def.ExcludePatterns)) continue;
                    matched.Add(file);
                    long len = new FileInfo(file).Length;
                    if (len == 0) stubbedCount++;
                    else activeBytes += len;
                }
            }

            bool isChecked = previousChecks != null && previousChecks.TryGetValue(def.Id, out var prev)
                ? prev
                : def.SafePreset;

            var row = new RegionCategoryRow
            {
                Definition = def,
                MatchedFiles = matched,
                IsSelected = isChecked,
                FileCount = matched.Count,
                ActiveBytes = activeBytes,
                StubbedCount = stubbedCount
            };

            if (matched.Count == 0)
            {
                row.SizeText = "None";
                row.StatusColorHex = "#6E7681";
                row.BadgeBgHex = "#161B22";
            }
            else if (activeBytes == 0)
            {
                row.SizeText = "STUBBED (0 KB)";
                row.StatusColorHex = "#3FB950";
                row.BadgeBgHex = "#12261E";
            }
            else
            {
                row.SizeText = FormatBytes(activeBytes);
                row.StatusColorHex = def.IsWarning ? "#FF7B72" : "#58A6FF";
                row.BadgeBgHex = def.IsWarning ? "#341A20" : "#122338";
            }

            rows.Add(row);
        }
        return rows;
    }

    public static (int StubbedCount, long FreedBytes) StubFiles(IEnumerable<string> files)
    {
        int count = 0;
        long freed = 0;
        foreach (var path in files)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length == 0) continue;
                long sz = fi.Length;
                RemoveFileLock(path);
                File.WriteAllBytes(path, []);
                freed += sz;
                count++;
            }
            catch { }
        }
        return (count, freed);
    }

    public static void PurgeDownloadArtifacts(string gameRoot)
    {
        string persistentDir = Path.Combine(gameRoot, @"GenshinImpact_Data\Persistent");
        if (!Directory.Exists(persistentDir)) return;

        // PR #20 by DarRahman: remove stuck VideoAssets/*.tmp download queue
        string pVid = Path.Combine(persistentDir, "VideoAssets");
        if (Directory.Exists(pVid))
        {
            try { Directory.Delete(pVid, true); } catch { }
        }

        // Also clear partial *.tmp downloads inside Persistent\AudioAssets (e.g. BeyondUGC\BeydBanks*.tmp) without removing 0KB stubs
        string pAud = Path.Combine(persistentDir, "AudioAssets");
        if (Directory.Exists(pAud))
        {
            foreach (var tmp in Directory.EnumerateFiles(pAud, "*.tmp", SearchOption.AllDirectories))
            {
                try { RemoveFileLock(tmp); File.Delete(tmp); } catch { }
            }
        }

        foreach (var rem in Directory.EnumerateFiles(persistentDir, "*versions_remote*", SearchOption.TopDirectoryOnly))
        {
            try { RemoveFileLock(rem); File.Delete(rem); } catch { }
        }

        // Clear partial cache_versions_* download queues (e.g. cache_versions_50044743)
        foreach (var cache in Directory.EnumerateFiles(persistentDir, "cache_versions_*", SearchOption.TopDirectoryOnly))
        {
            try { RemoveFileLock(cache); File.Delete(cache); } catch { }
        }
    }

    public static void EnsureBaseResVersionHash(string gameRoot)
    {
        string streamingRes = Path.Combine(gameRoot, @"GenshinImpact_Data\StreamingAssets\res_versions_streaming");
        string persistHash = Path.Combine(gameRoot, @"GenshinImpact_Data\Persistent\base_res_version_hash");
        if (!File.Exists(streamingRes)) return;

        try
        {
            using var md5 = System.Security.Cryptography.MD5.Create();
            using var fs = File.OpenRead(streamingRes);
            string hex = Convert.ToHexString(md5.ComputeHash(fs)).ToLowerInvariant();
            Directory.CreateDirectory(Path.GetDirectoryName(persistHash)!);
            if (!File.Exists(persistHash) || !string.Equals(File.ReadAllText(persistHash).Trim(), hex, StringComparison.OrdinalIgnoreCase))
            {
                RemoveFileLock(persistHash);
                File.WriteAllText(persistHash, hex, Encoding.ASCII);
            }
        }
        catch { }
    }

    private static readonly byte[] DownloadPrefKey10 = [0xea, 0xab, 0x1c, 0x32, 0x12, 0x88, 0x77, 0x61, 0x58, 0x38];
    private static readonly byte[] DownloadPrefKey13 = [0xac, 0xaa, 0x13, 0x08, 0x28, 0x12, 0x69, 0xf2, 0xc6, 0x26, 0x99, 0x87, 0x82];
    private static readonly byte[] DownloadPrefKey3  = [0xea, 0x32, 0x51, 0x69, 0xc8];

    private static ushort ComputeDownloadPrefChecksum(byte[] body)
    {
        uint sum = 0;
        for (int i = 0; i < body.Length; i++)
        {
            sum += (byte)(body[i] * DownloadPrefKey3[i % DownloadPrefKey3.Length]);
        }
        return (ushort)sum;
    }

    public static bool EnsureDownloadPrefCommonRes(string gameRoot, string? scriptVersion = null)
    {
        string dpPath = Path.Combine(gameRoot, @"GenshinImpact_Data\Persistent\DownloadPref");
        if (!File.Exists(dpPath)) return false;

        try
        {
            byte[] raw = File.ReadAllBytes(dpPath);
            if (raw.Length < 4) return false;

            byte[] body = raw.AsSpan(2).ToArray();
            ushort expected = (ushort)(raw[0] | (raw[1] << 8));
            if (ComputeDownloadPrefChecksum(body) != expected) return false;

            var b64Bytes = new byte[body.Length];
            for (int i = 0; i < body.Length; i++)
                b64Bytes[i] = (byte)(body[i] ^ DownloadPrefKey13[i % DownloadPrefKey13.Length]);

            byte[] inner = Convert.FromBase64String(Encoding.ASCII.GetString(b64Bytes));
            for (int i = 0; i < inner.Length; i++)
                inner[i] ^= DownloadPrefKey10[i % DownloadPrefKey10.Length];

            string jsonStr = Encoding.UTF8.GetString(inner);
            var root = System.Text.Json.Nodes.JsonNode.Parse(jsonStr)?.AsObject();
            if (root == null) return false;

            bool changed = false;
            var dict = root["resCategoryStatusDict"]?.AsObject();
            if (dict != null)
            {
                if ((dict["0"]?.GetValue<int>() ?? 0) != 1)
                {
                    dict["0"] = 1;
                    changed = true;
                }
            }

            if ((root["incrementVerify"]?.GetValue<bool>() ?? false) != true)
            {
                root["incrementVerify"] = true;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(scriptVersion) &&
                !string.Equals(root["scriptVersion"]?.GetValue<string>(), scriptVersion, StringComparison.Ordinal))
            {
                root["scriptVersion"] = scriptVersion;
                changed = true;
            }

            if (!changed) return true;

            string updatedJson = root.ToJsonString(new System.Text.Json.JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            byte[] ptNew = Encoding.UTF8.GetBytes(updatedJson);
            for (int i = 0; i < ptNew.Length; i++)
                ptNew[i] ^= DownloadPrefKey10[i % DownloadPrefKey10.Length];

            byte[] b64New = Encoding.ASCII.GetBytes(Convert.ToBase64String(ptNew));
            byte[] bodyNew = new byte[b64New.Length];
            for (int i = 0; i < b64New.Length; i++)
                bodyNew[i] = (byte)(b64New[i] ^ DownloadPrefKey13[i % DownloadPrefKey13.Length]);

            ushort sum = ComputeDownloadPrefChecksum(bodyNew);
            byte[] finalOut = new byte[bodyNew.Length + 2];
            finalOut[0] = (byte)(sum & 0xFF);
            finalOut[1] = (byte)(sum >> 8);
            Buffer.BlockCopy(bodyNew, 0, finalOut, 2, bodyNew.Length);

            RemoveFileLock(dpPath);
            File.WriteAllBytes(dpPath, finalOut);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void UpgradePersistFromRemoteOrStreaming(string gameRoot)
    {
        string persistentDir = Path.Combine(gameRoot, @"GenshinImpact_Data\Persistent");
        string streamingDir = Path.Combine(gameRoot, @"GenshinImpact_Data\StreamingAssets");
        if (!Directory.Exists(persistentDir)) return;

        // 1. If the game already downloaded *_remote manifests from the server for the current version, promote them -> *_persist
        var remotePairs = new (string Remote, string Persist)[]
        {
            ("res_versions_remote", "res_versions_persist"),
            ("data_versions_remote", "data_versions_persist"),
            ("silence_data_versions_remote", "silence_data_versions_persist")
        };

        bool promotedRes = false;
        foreach (var (remName, perName) in remotePairs)
        {
            string remPath = Path.Combine(persistentDir, remName);
            string perPath = Path.Combine(persistentDir, perName);
            if (File.Exists(remPath) && new FileInfo(remPath).Length > 0)
            {
                RemoveFileLock(perPath);
                File.Copy(remPath, perPath, true);
                try { File.Copy(remPath, perPath + ".bak", true); } catch { }
                if (remName == "res_versions_remote") promotedRes = true;
            }
        }

        // 2. Otherwise (e.g., right after 7.2 -> 7.3 update before launch), upgrade outdated *_persist from StreamingAssets
        if (!promotedRes)
        {
            string saRes = Path.Combine(streamingDir, "res_versions_streaming");
            string perRes = Path.Combine(persistentDir, "res_versions_persist");
            if (File.Exists(saRes) && File.Exists(perRes))
            {
                var rxRemote = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
                var rxMd5 = new Regex("\"md5\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

                var saLines = File.ReadAllLines(saRes, Encoding.UTF8);
                var perLines = File.ReadAllLines(perRes, Encoding.UTF8);

                var saMap = new Dictionary<string, (string Md5, string Line)>(StringComparer.OrdinalIgnoreCase);
                foreach (var l in saLines)
                {
                    var mr = rxRemote.Match(l);
                    var mm = rxMd5.Match(l);
                    if (mr.Success && mm.Success) saMap[mr.Groups[1].Value] = (mm.Groups[1].Value, l);
                }

                // Detect if persistent manifest is from an older patch (non-stub entries disagree with StreamingAssets)
                bool persistOutdated = saLines.Length > perLines.Length + 20;
                var perBlockLines = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var l in perLines)
                {
                    var mr = rxRemote.Match(l);
                    var mm = rxMd5.Match(l);
                    if (!mr.Success || !mm.Success) continue;
                    string rn = mr.Groups[1].Value;
                    string md5 = mm.Groups[1].Value;
                    if (!string.Equals(md5, GameLocatorService.EmptyMd5, StringComparison.OrdinalIgnoreCase) &&
                        saMap.TryGetValue(rn, out var saVal) && !string.Equals(md5, saVal.Md5, StringComparison.OrdinalIgnoreCase))
                    {
                        // Check if a newer hotfix block physically exists in Persistent\AssetBundles
                        string blkDisk = Path.Combine(persistentDir, "AssetBundles", rn.Replace('/', '\\'));
                        if (File.Exists(blkDisk)) perBlockLines[rn] = l;
                        else persistOutdated = true;
                    }
                    else if (!saMap.ContainsKey(rn))
                    {
                        string blkDisk = Path.Combine(persistentDir, "AssetBundles", rn.Replace('/', '\\'));
                        if (File.Exists(blkDisk)) perBlockLines[rn] = l;
                    }
                }

                if (persistOutdated)
                {
                    var merged = new List<string>(saLines.Length + perBlockLines.Count);
                    var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var l in saLines)
                    {
                        var mr = rxRemote.Match(l);
                        if (mr.Success && perBlockLines.TryGetValue(mr.Groups[1].Value, out var hotfixLine))
                        {
                            merged.Add(hotfixLine);
                            emitted.Add(mr.Groups[1].Value);
                        }
                        else
                        {
                            merged.Add(l);
                            if (mr.Success) emitted.Add(mr.Groups[1].Value);
                        }
                    }
                    foreach (var kv in perBlockLines)
                    {
                        if (!emitted.Contains(kv.Key)) merged.Add(kv.Value);
                    }
                    RemoveFileLock(perRes);
                    var utf8NoBom = new UTF8Encoding(false);
                    File.WriteAllLines(perRes, merged, utf8NoBom);
                    try { File.WriteAllLines(perRes + ".bak", merged, utf8NoBom); } catch { }

                    foreach (var (saName, perName) in new[] { ("data_versions_streaming", "data_versions_persist"), ("silence_versions_streaming", "silence_data_versions_persist") })
                    {
                        string sPath = Path.Combine(streamingDir, saName);
                        string pPath = Path.Combine(persistentDir, perName);
                        if (File.Exists(sPath))
                        {
                            RemoveFileLock(pPath);
                            File.Copy(sPath, pPath, true);
                            try { File.Copy(sPath, pPath + ".bak", true); } catch { }
                        }
                    }
                }
            }
        }
    }

    public static void EnsureStubsForMissingSlimAssets(string gameRoot)
    {
        string persistentDir = Path.Combine(gameRoot, @"GenshinImpact_Data\Persistent");
        string streamingDir = Path.Combine(gameRoot, @"GenshinImpact_Data\StreamingAssets");
        string resPersist = Path.Combine(persistentDir, "res_versions_persist");
        if (!File.Exists(resPersist)) return;

        var rxRemote = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        var missingUsm = new List<string>();
        var missingUgc = new List<string>();
        bool hasAnyExistingStub = false;

        string saVid = Path.Combine(streamingDir, @"VideoAssets\StandaloneWindows64");
        string pVid = Path.Combine(persistentDir, @"VideoAssets\StandaloneWindows64");
        string saUgc = Path.Combine(streamingDir, @"AudioAssets\BeyondUGC");
        string pUgc = Path.Combine(persistentDir, @"AudioAssets\BeyondUGC");

        foreach (var dir in new[] { saVid, pVid, saUgc, pUgc })
        {
            if (Directory.Exists(dir) && Directory.EnumerateFiles(dir).Any(f => new FileInfo(f).Length == 0))
            {
                hasAnyExistingStub = true;
                break;
            }
        }

        foreach (var line in File.ReadLines(resPersist, Encoding.UTF8))
        {
            var m = rxRemote.Match(line);
            if (!m.Success) continue;
            string rn = m.Groups[1].Value;
            string fn = rn.Split('/')[^1];

            if (rn.EndsWith(".usm", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(Path.Combine(saVid, fn)) && !File.Exists(Path.Combine(pVid, fn)))
                    missingUsm.Add(fn);
            }
            else if (rn.StartsWith("BeyondUGC/", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(Path.Combine(saUgc, fn)) && !File.Exists(Path.Combine(pUgc, fn)))
                    missingUgc.Add(fn);
            }
        }

        // Only recreate missing stubs if the install already has stubs or missing cutscenes (from prior deletions)
        if (missingUsm.Count > 0)
        {
            Directory.CreateDirectory(saVid);
            foreach (var fn in missingUsm)
            {
                try { File.WriteAllBytes(Path.Combine(saVid, fn), []); } catch { }
            }
        }
        if (missingUgc.Count > 0 && (hasAnyExistingStub || missingUsm.Count > 0))
        {
            Directory.CreateDirectory(pUgc);
            foreach (var fn in missingUgc)
            {
                try { File.WriteAllBytes(Path.Combine(pUgc, fn), []); } catch { }
            }
        }
    }

    public static List<string> GetManifestCandidates(string gameRoot)
    {
        var list = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string persistentDir = Path.Combine(gameRoot, @"GenshinImpact_Data\Persistent");
        string def = Path.Combine(persistentDir, "res_versions_persist");
        if (File.Exists(def)) list.Add(def);

        if (Directory.Exists(persistentDir))
        {
            foreach (var f in Directory.EnumerateFiles(persistentDir, "*", SearchOption.AllDirectories))
            {
                var fn = Path.GetFileName(f);
                if (fn.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) continue;
                if ((fn.Contains("versions", StringComparison.OrdinalIgnoreCase) && fn.Contains("persist", StringComparison.OrdinalIgnoreCase)) ||
                    fn.StartsWith("audio_versions", StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(f);
                }
            }
        }
        return list.ToList();
    }

    public static (HashSet<string> ExactPaths, HashSet<string> FileNames) GetStubbedFileMap(string gameRoot)
    {
        var exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Collect(string[] searchPaths, string prefix)
        {
            foreach (var rel in searchPaths)
            {
                var dir = Path.Combine(gameRoot, rel);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    if (new FileInfo(f).Length != 0) continue;
                    var fn = Path.GetFileName(f);
                    if (fn.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) fn = fn[..^4];
                    exact.Add($"{prefix}/{fn}");
                    names.Add(fn);
                }
            }
        }

        Collect(VideoSearchPaths, "StandaloneWindows64");
        Collect(UgcSearchPaths, "BeyondUGC");
        return (exact, names);
    }

    public static int SyncManifests(string gameRoot)
    {
        UpgradePersistFromRemoteOrStreaming(gameRoot);
        PurgeDownloadArtifacts(gameRoot);
        EnsureStubsForMissingSlimAssets(gameRoot);
        var candidates = GetManifestCandidates(gameRoot);
        if (candidates.Count == 0) return 0;

        var (exactMap, nameMap) = GetStubbedFileMap(gameRoot);
        var rxRemote = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        var rxSize = new Regex("\"fileSize\"\\s*:\\s*\\d+", RegexOptions.Compiled);
        var rxMd5 = new Regex("\"md5\"\\s*:\\s*\"[^\"]+\"", RegexOptions.Compiled);
        var rxHash = new Regex("\"hash\"\\s*:\\s*\"[^\"]+\"", RegexOptions.Compiled);

        int totalPatched = 0;
        var utf8NoBom = new UTF8Encoding(false);

        foreach (var persistPath in candidates)
        {
            var lines = File.ReadAllLines(persistPath, Encoding.UTF8);
            string bak = persistPath + ".bak";
            bool isPristine = !lines.Any(l => l.Contains(GameLocatorService.EmptyMd5, StringComparison.OrdinalIgnoreCase));
            if (isPristine || !File.Exists(bak))
            {
                try { File.Copy(persistPath, bak, true); } catch { }
            }

            var output = new List<string>(lines.Length);
            int patchedHere = 0;

            foreach (var line in lines)
            {
                var m = rxRemote.Match(line);
                if (m.Success)
                {
                    var rn = m.Groups[1].Value;
                    var fn = rn.Split('/')[^1];
                    if (exactMap.Contains(rn) || nameMap.Contains(fn))
                    {
                        var updated = rxSize.Replace(line, "\"fileSize\": 0");
                        updated = rxMd5.Replace(updated, $"\"md5\": \"{GameLocatorService.EmptyMd5}\"");
                        if (updated.Contains("\"hash\":"))
                            updated = rxHash.Replace(updated, $"\"hash\": \"{GameLocatorService.EmptyHash}\"");
                        output.Add(updated);
                        patchedHere++;
                        continue;
                    }
                }
                output.Add(line);
            }

            RemoveFileLock(persistPath);
            File.WriteAllLines(persistPath, output, utf8NoBom);
            totalPatched += patchedHere;
        }

        EnsureBaseResVersionHash(gameRoot);
        EnsureDownloadPrefCommonRes(gameRoot);
        return totalPatched;
    }

    public static int RestoreManifestEntries(string gameRoot, IEnumerable<string> fileNamesToRestore)
    {
        var candidates = GetManifestCandidates(gameRoot);
        if (candidates.Count == 0) return 0;

        string streamingDir = Path.Combine(gameRoot, @"GenshinImpact_Data\StreamingAssets");
        if (!Directory.Exists(streamingDir)) return 0;

        var rxRemote = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        var lookupExact = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lookupName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sp in Directory.EnumerateFiles(streamingDir, "*", SearchOption.AllDirectories))
        {
            var fn = Path.GetFileName(sp);
            if (fn.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) continue;
            if (!(fn.Contains("versions_streaming", StringComparison.OrdinalIgnoreCase) || fn.StartsWith("audio_versions", StringComparison.OrdinalIgnoreCase)))
                continue;

            foreach (var line in File.ReadLines(sp, Encoding.UTF8))
            {
                var m = rxRemote.Match(line);
                if (!m.Success) continue;
                var rn = m.Groups[1].Value;
                lookupExact.TryAdd(rn, line);
                lookupName.TryAdd(rn.Split('/')[^1], line);
            }
        }

        var restoreSet = new HashSet<string>(
            fileNamesToRestore.Select(n => n.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n),
            StringComparer.OrdinalIgnoreCase);

        int total = 0;
        var utf8NoBom = new UTF8Encoding(false);
        foreach (var persistPath in candidates)
        {
            var lines = File.ReadAllLines(persistPath, Encoding.UTF8);
            var output = new List<string>(lines.Length);
            int restoredHere = 0;

            foreach (var line in lines)
            {
                var m = rxRemote.Match(line);
                if (m.Success)
                {
                    var rn = m.Groups[1].Value;
                    var fn = rn.Split('/')[^1];
                    if (restoreSet.Contains(fn))
                    {
                        if (lookupExact.TryGetValue(rn, out var orig)) { output.Add(orig); restoredHere++; continue; }
                        if (lookupName.TryGetValue(fn, out orig)) { output.Add(orig); restoredHere++; continue; }
                    }
                }
                output.Add(line);
            }

            RemoveFileLock(persistPath);
            File.WriteAllLines(persistPath, output, utf8NoBom);
            total += restoredHere;
        }
        return total;
    }

    public static int SyncPkgVersion(string gameRoot)
    {
        string pkgPath = Path.Combine(gameRoot, "pkg_version");
        if (!File.Exists(pkgPath)) return 0;

        var stubbedRel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var relDir in VideoSearchPaths.Concat(UgcSearchPaths))
        {
            string fullDir = Path.Combine(gameRoot, relDir);
            if (!Directory.Exists(fullDir)) continue;
            foreach (var f in Directory.EnumerateFiles(fullDir))
            {
                if (new FileInfo(f).Length != 0) continue;
                var fn = Path.GetFileName(f);
                if (fn.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) fn = fn[..^4];
                stubbedRel.Add(relDir.Replace('\\', '/') + "/" + fn);
            }
        }

        var lines = File.ReadAllLines(pkgPath, Encoding.UTF8);
        string bak = pkgPath + ".bak";
        bool isPristine = !lines.Any(l => l.Contains(GameLocatorService.EmptyMd5, StringComparison.OrdinalIgnoreCase));
        if (isPristine || !File.Exists(bak))
        {
            try { File.Copy(pkgPath, bak, true); } catch { }
        }

        var rxRemote = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        var rxSize = new Regex("\"fileSize\"\\s*:\\s*\\d+", RegexOptions.Compiled);
        var rxMd5 = new Regex("\"md5\"\\s*:\\s*\"[^\"]+\"", RegexOptions.Compiled);
        var rxHash = new Regex("\"hash\"\\s*:\\s*\"[^\"]+\"", RegexOptions.Compiled);

        var output = new List<string>(lines.Length);
        int patched = 0;
        foreach (var line in lines)
        {
            var m = rxRemote.Match(line);
            if (m.Success && stubbedRel.Contains(m.Groups[1].Value))
            {
                var updated = rxSize.Replace(line, "\"fileSize\": 0");
                updated = rxMd5.Replace(updated, $"\"md5\": \"{GameLocatorService.EmptyMd5}\"");
                if (updated.Contains("\"hash\":"))
                    updated = rxHash.Replace(updated, $"\"hash\": \"{GameLocatorService.EmptyHash}\"");
                output.Add(updated);
                patched++;
                continue;
            }
            output.Add(line);
        }

        RemoveFileLock(pkgPath);
        File.WriteAllLines(pkgPath, output, new UTF8Encoding(false));
        return patched;
    }

    public static int RestorePkgVersion(string gameRoot, IEnumerable<string>? fileNamesToRestore = null)
    {
        string pkgPath = Path.Combine(gameRoot, "pkg_version");
        string bakPath = pkgPath + ".bak";
        if (!File.Exists(pkgPath) || !File.Exists(bakPath)) return 0;

        var filter = new HashSet<string>(
            (fileNamesToRestore ?? []).Select(n => n.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n),
            StringComparer.OrdinalIgnoreCase);

        var rxRemote = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        var bakLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(bakPath, Encoding.UTF8))
        {
            var m = rxRemote.Match(line);
            if (m.Success) bakLookup.TryAdd(m.Groups[1].Value, line);
        }

        var lines = File.ReadAllLines(pkgPath, Encoding.UTF8);
        var output = new List<string>(lines.Length);
        int restored = 0;

        foreach (var line in lines)
        {
            if (line.Contains(GameLocatorService.EmptyMd5, StringComparison.OrdinalIgnoreCase))
            {
                var m = rxRemote.Match(line);
                if (m.Success)
                {
                    var key = m.Groups[1].Value;
                    var fn = key.Split('/')[^1];
                    if (bakLookup.TryGetValue(key, out var origLine) &&
                        !origLine.Contains(GameLocatorService.EmptyMd5, StringComparison.OrdinalIgnoreCase) &&
                        (filter.Count == 0 || filter.Contains(fn)))
                    {
                        output.Add(origLine);
                        restored++;
                        continue;
                    }
                }
            }
            output.Add(line);
        }

        if (restored > 0)
        {
            RemoveFileLock(pkgPath);
            File.WriteAllLines(pkgPath, output, new UTF8Encoding(false));
        }
        return restored;
    }

    public static void LaunchLzxCompressionWindow(string gameRoot)
    {
        var psi = new ProcessStartInfo("compact.exe", $"/C /S:\"{gameRoot}\" /I /EXE:LZX")
        {
            UseShellExecute = true
        };
        Process.Start(psi);
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        if (bytes < 1024L * 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }
}