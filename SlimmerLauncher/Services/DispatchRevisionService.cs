using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SlimmerLauncher.Models;

namespace SlimmerLauncher.Services;

public static class DispatchRevisionService
{
    private const string DispatchRsaXml =
        "<RSAKeyValue><Modulus>sJbFp3WcsiojjdQtVnTuvtawL2m4XxK93F6lCnFwcZqUP39txFGGlrogHMqreyawIUN7E5shtwGzigzjW8Ly5CryBJpXP3ehNTqJS7emb+9LlC19Oxa1eQuUQnatgcsd16DPH7kJ5JzN3vXnhvUyk4Qficdmm0uk7FRaNYFi7EJs4xyqFTrp3rDZ0dzBHumlIeK1om7FNt6Nyivgp+UybO7kl0NLFEeSlV4S+7ofitWQsO5xYqKAzSzz+KIRQcxJidGBlZ1JN/g5DPDpx/ztvOWYUlM7TYk6xN3focZpU0kBzAw/rn94yW9z8jpXfzk+MvWzVL/HAcPy4ySwkay0Nw==</Modulus><Exponent>AQAB</Exponent><P>19wQUISXtpnmCrEZfbyZ6IwOy8ZCVaVUtbTjVa8UyfNglzzJG3yzcXU3X35v5/HNCHaXbG2qcbQLThnHBA+obW3RDo+Q49V84Zh1fUNH0ONHHuC09kB//gHqzn/4nLf1aJ2O0NrMyrZNsZ0ZKUKQuVCqWjBOmTNUitcc8RpXZ8s=</P><Q>0W09POM/It7RoVGI+cfbbgSRmzFo9kzSp5lP7iZ81bnvUMabu2nv3OeGc3Pmdh1ZJFRw6iDM6VVbG0uz8g+f8+JT32XdqM7MJAmgfcYfTVBMiVnh330WNkeRrGWqQzB2f2Wr+0vJjU8CAAcOWDh0oNguJ1l1TSyKxqdL8FsA38U=</Q><DP>udt1AJ7psgOYmqQZ+rUlH6FYLAQsoWmVIk75XpE9KRUwmYdw8QXRy2LNpp9K4z7C9wKFJorWMsh+42Q2gzyoHHBtjEf4zPLIb8XBg3UmpKjMV73Kkiy/B4nHDr4I5YdO+iCPEy0RH4kQJFnLjEcQLT9TLgxh4G7d4B2PgdjYYTk=</DP><DQ>rdgiV2LETCvulBzcuYufqOn9/He9i4cl7p4jbathQQFBmSnkqGQ+Cn/eagQxsKaYEsJNoOxtbNu/7x6eVzeFLawYt38Vy0UuzFN5eC54WXNotTN5fk2VnKU4VYVnGrMmCobZhpbYzoZhQKiazby/g60wUtW9u7xXzqOdM/428Yk=</DQ><InverseQ>cGxDsdUW6B/B/nz9QgIhfnKrauCa8/SEVjzoHA6bdlLJNaw8Hlq2cW00ZcCGlXOXLCBBNl9Nn7rf00169TKFx2urNnEK52WKuOOPPDbDuEwAtuoarP8fx21TnF9d4E9ukmJ4ABx3oe8Y1ia/yoCCML3L4L6FbOpbu2vGi1L6zmo=</InverseQ><D>PMpalrBtVgQdoziUtvugKMA9fMT3PHt2MsO+Kx8sJ1+gg0952Sh7na3LWj4G1GlYHstdNj2kWJzUUsTnC/LLrPJ/yEfdmzKyo2FYXGGHgWcubH9QaiQCKv5qdormZhUnW9C3HOOVXUcBtCyRHKuSUqgcN1EWqIVc7CKJv3ugM1aEP5HF/IbDAmfKdllJd0tstKLP9AdA2v/5R+QpEFrG3QJ9TuY4tnGjLp80DEd0FwEk8cLKH5oO8RuLHudKdxJTwm7/jxgnwOuCVtmxcJigDlTPw0wO5oQyCg1YIVBWgRxGQRShofsGVZ3dRQVE+cNnUHgGaStWhETxrnzc6pLBqQ==</D></RSAKeyValue>";

    private static readonly Dictionary<string, string> KnownSeeds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["7.2.0"] = "018bc9560abc707f",
        ["7.0.0"] = "d9f572e5464f160f"
    };

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return c;
    }

    public static async Task<LiveRevisionResult> FetchLiveRevisionsAsync(string gamePath, string? overrideSeed = null, CancellationToken ct = default)
    {
        var status = GameLocatorService.InspectInstall(gamePath);
        string channel = string.IsNullOrEmpty(status.ChannelName) ? "OSRELWin" : status.ChannelName;
        string scriptVer = (status.ScriptVersion == "?" || string.IsNullOrEmpty(status.ScriptVersion)) ? status.GameVersion : status.ScriptVersion;
        if (string.IsNullOrEmpty(scriptVer) || scriptVer == "Unknown") scriptVer = "7.3.0";

        var seeds = new List<string>();
        if (!string.IsNullOrWhiteSpace(overrideSeed)) seeds.Add(overrideSeed.Trim());
        if (KnownSeeds.TryGetValue(scriptVer, out var known)) seeds.Add(known);

        // Try fetching dynamic ProtoDispatchKey via CollapseLauncher v3 DataCooker format
        try
        {
            var dynSeed = await TryFetchCollapseProtoDispatchKeyAsync(ct);
            if (!string.IsNullOrEmpty(dynSeed) && !seeds.Contains(dynSeed, StringComparer.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(overrideSeed) && seeds.Count > 0)
                    seeds.Insert(1, dynSeed);
                else
                    seeds.Insert(0, dynSeed);
            }
        }
        catch { }

        if (!seeds.Contains("018bc9560abc707f")) seeds.Add("018bc9560abc707f");

        string[] hosts = channel.StartsWith("CN", StringComparison.OrdinalIgnoreCase)
            ? ["cngfdispatch", "cnqddispatch"]
            : ["oseurodispatch", "osusadispatch", "osasiadispatch"];

        using var rsa = RSA.Create();
        rsa.FromXmlString(DispatchRsaXml);

        foreach (var seed in seeds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var host in hosts)
            {
                try
                {
                    var url = $"https://{host}.yuanshen.com/query_cur_region?version={channel}{scriptVer}&lang=1&platform=3&binary=1&time=260&channel_id=1&sub_channel_id=1&account_type=1&dispatchSeed={seed}&key_id=5";
                    var json = await Http.GetStringAsync(url, ct);
                    using var doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty("content", out var contentEl)) continue;
                    var encBytes = Convert.FromBase64String(contentEl.GetString() ?? "");
                    if (encBytes.Length < 256 || encBytes.Length % 256 != 0) continue;

                    using var ms = new MemoryStream();
                    for (int off = 0; off < encBytes.Length; off += 256)
                    {
                        var dec = rsa.Decrypt(encBytes.AsSpan(off, 256), RSAEncryptionPadding.Pkcs1);
                        ms.Write(dec, 0, dec.Length);
                    }
                    var protoBytes = ms.ToArray();
                    if (protoBytes.Length < 64) continue;

                    var root = ProtoWire.ParseFlatMap(protoBytes);
                    if (!root.TryGetValue(3, out var rootProps)) continue;
                    var props = ProtoWire.ParseFlatMap(rootProps.Bytes);
                    if (!props.TryGetValue(22, out var resVerWrap)) continue;
                    var resVer = ProtoWire.ParseFlatMap(resVerWrap.Bytes);

                    ulong liveRes = resVer.TryGetValue(1, out var rv) ? rv.Varint : 0;
                    if (liveRes == 0) continue;

                    ulong liveData = props.TryGetValue(14, out var dv) ? dv.Varint : 0;
                    ulong liveSil = props.TryGetValue(18, out var sv) ? sv.Varint : 0;
                    string repoUrl = props.TryGetValue(8, out var ru) ? Encoding.UTF8.GetString(ru.Bytes) : "";
                    string resHash = resVer.TryGetValue(5, out var rh) ? Encoding.UTF8.GetString(rh.Bytes) : "";

                    // Check live base_revision (audio_revision) on CDN if available
                    string liveAudio = liveRes.ToString();
                    if (!string.IsNullOrEmpty(repoUrl) && !string.IsNullOrEmpty(resHash))
                    {
                        try
                        {
                            var baseUrl = $"{repoUrl.TrimEnd('/')}/output_{liveRes}_{resHash}/client/StandaloneWindows64/base_revision";
                            var baseTxt = (await Http.GetStringAsync(baseUrl, ct)).Trim();
                            var parts = baseTxt.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 1 && Regex.IsMatch(parts[0], @"^\d+$")) liveAudio = parts[0];
                        }
                        catch { }
                    }

                    return new LiveRevisionResult
                    {
                        Success = true,
                        Source = $"HoYoverse Live Dispatch ({host})",
                        Version = $"{channel}{scriptVer}",
                        ResRevision = liveRes.ToString(),
                        DataRevision = liveData.ToString(),
                        SilenceRevision = liveSil.ToString(),
                        AudioRevision = liveAudio,
                        RepoResVersionUrl = repoUrl,
                        ResVersionHash = resHash
                    };
                }
                catch { }
            }
        }

        // Secondary fallback: ONLY report success from local artifacts when cache_versions_<R> or info.txt
        // contains a revision strictly newer than the currently synced local res_revision.
        try
        {
            ulong currentLocalR = ulong.TryParse(status.LocalResRevision, out ulong parsedLocal) ? parsedLocal : 0;
            string key = $"{channel}{scriptVer}";

            ulong infoR = 0;
            string? infoD = null, infoS = null, infoA = null;
            var infoTxt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData", "LocalLow", "miHoYo", "Genshin Impact", "info.txt");
            if (File.Exists(infoTxt))
            {
                var line = File.ReadLines(infoTxt).FirstOrDefault() ?? "";
                var m = Regex.Match(line, @"([A-Z]+Win[0-9.]+)_\d+_(\d+)_(\d+)_(\d+)_(\d+)");
                if (m.Success && string.Equals(m.Groups[1].Value, key, StringComparison.OrdinalIgnoreCase))
                {
                    ulong.TryParse(m.Groups[2].Value, out infoR);
                    infoD = m.Groups[3].Value;
                    infoS = m.Groups[4].Value;
                    infoA = m.Groups[5].Value;
                }
            }

            // Check Persistent\cache_versions_<digits> written when client sees a newer hotfix manifest
            ulong cacheR = 0;
            string persistDir = Path.Combine(gamePath, @"GenshinImpact_Data\Persistent");
            if (Directory.Exists(persistDir))
            {
                foreach (var f in Directory.EnumerateFiles(persistDir, "cache_versions_*", SearchOption.TopDirectoryOnly))
                {
                    var mCache = Regex.Match(Path.GetFileName(f), @"^cache_versions_(\d+)$");
                    if (mCache.Success && ulong.TryParse(mCache.Groups[1].Value, out ulong parsedCacheR) && parsedCacheR > cacheR)
                    {
                        cacheR = parsedCacheR;
                    }
                }
            }

            if (cacheR > currentLocalR && cacheR > infoR)
            {
                return new LiveRevisionResult
                {
                    Success = true,
                    Source = "Local Client Recovery (cache_versions)",
                    Version = key,
                    ResRevision = cacheR.ToString(),
                    DataRevision = "",
                    SilenceRevision = "",
                    AudioRevision = cacheR.ToString()
                };
            }

            if (infoR > currentLocalR)
            {
                return new LiveRevisionResult
                {
                    Success = true,
                    Source = "Local Client Recovery (info.txt)",
                    Version = key,
                    ResRevision = infoR.ToString(),
                    DataRevision = infoD ?? "",
                    SilenceRevision = infoS ?? "",
                    AudioRevision = infoA ?? infoR.ToString()
                };
            }
        }
        catch { }

        string seedHint = string.IsNullOrWhiteSpace(overrideSeed)
            ? $"Dispatch server rejected seed for {channel}{scriptVer} (Collapse metadata does not have a valid {scriptVer} ProtoDispatchKey yet). Launch to download prompt -> Stop Download -> close game -> Auto-Fetch (reads cache_versions_*) or enter R manually."
            : $"Custom DispatchSeed '{overrideSeed.Trim()}' was rejected by {channel}{scriptVer} dispatch server.";

        return new LiveRevisionResult
        {
            Success = false,
            Source = "Live Dispatch Unavailable",
            Version = $"{channel}{scriptVer}",
            ErrorMessage = seedHint
        };
    }

    private static async Task<string?> TryFetchCollapseProtoDispatchKeyAsync(CancellationToken ct)
    {
        // Supports Collapse MetadataV3 DataCooker format ("Collapse\x01..." header with binary DER RSA key)
        foreach (var branch in new[] { "stable", "preview" })
        {
            try
            {
                string masterUrl = $"https://raw.githubusercontent.com/CollapseLauncher/CollapseLauncher-ReleaseRepo/main/metadata/v3/{branch}/config_master.json";
                string glbUrl = $"https://raw.githubusercontent.com/CollapseLauncher/CollapseLauncher-ReleaseRepo/main/metadata/v3/{branch}/config_GIGlb.json";

                var masterJson = await Http.GetStringAsync(masterUrl, ct);
                using var masterDoc = JsonDocument.Parse(masterJson);
                int bitSize = masterDoc.RootElement.GetProperty("BitSize").GetInt32();
                byte[] masterKeyBytes = UncookV3Bytes(Convert.FromBase64String(masterDoc.RootElement.GetProperty("Key").GetString() ?? ""), null, 0);

                using var rsa = RSA.Create();
                if (masterKeyBytes.Length > 0 && masterKeyBytes[0] == (byte)'-')
                {
                    var rawPem = ExtractPemOrRawKey(Encoding.UTF8.GetString(masterKeyBytes));
                    rsa.ImportRSAPrivateKey(Convert.FromBase64String(rawPem), out _);
                }
                else
                {
                    rsa.ImportRSAPrivateKey(masterKeyBytes, out _);
                }

                int blockBytes = bitSize > 0 && bitSize <= 512 ? bitSize : rsa.KeySize / 8;

                var glbJson = await Http.GetStringAsync(glbUrl, ct);
                using var glbDoc = JsonDocument.Parse(glbJson);
                if (glbDoc.RootElement.TryGetProperty("ProtoDispatchKey", out var pdkEl))
                {
                    var rawPdk = pdkEl.GetString() ?? "";
                    if (Regex.IsMatch(rawPdk, "^[0-9a-fA-F]{16}$")) return rawPdk;
                    var unc = Encoding.UTF8.GetString(UncookV3Bytes(Convert.FromBase64String(rawPdk), rsa, blockBytes)).Trim('\0', ' ', '\r', '\n');
                    if (Regex.IsMatch(unc, "^[0-9a-fA-F]{16}$")) return unc;
                }
            }
            catch { }
        }
        return null;
    }

    private static string ExtractPemOrRawKey(string text)
    {
        return Regex.Replace(text, "-----[A-Z ]+-----", "").Replace("\r", "").Replace("\n", "").Trim();
    }

    private static byte[] UncookV3Bytes(byte[] data, RSA? rsa, int encBlockBytes)
    {
        const long CollapseSig = 7310310183885631299;
        if (data.Length < 32 || BitConverter.ToInt64(data, 0) != CollapseSig)
            return data;

        long attrib = BitConverter.ToInt64(data, 8);
        byte compType = (byte)(attrib & 0xFF); // 0=None, 1=Brotli, 2=Zstd
        bool useEnc = ((attrib >> 8) & 0xFF) == 1;
        int compSize = (int)BitConverter.ToInt64(data, 16);
        int decompSize = (int)BitConverter.ToInt64(data, 24);
        var payload = data.AsSpan(32).ToArray();

        if (useEnc && rsa != null)
        {
            int blockSz = encBlockBytes > 0 ? encBlockBytes : rsa.KeySize / 8;
            using var decMs = new MemoryStream();
            for (int off = 0; off < payload.Length; off += blockSz)
            {
                int len = Math.Min(blockSz, payload.Length - off);
                var dec = rsa.Decrypt(payload.AsSpan(off, len), RSAEncryptionPadding.Pkcs1);
                decMs.Write(dec, 0, dec.Length);
            }
            payload = decMs.ToArray();
        }

        if (compType == 1)
        {
            using var inMs = new MemoryStream(payload, 0, Math.Min(compSize, payload.Length));
            using var br = new BrotliStream(inMs, CompressionMode.Decompress);
            using var outMs = new MemoryStream(decompSize);
            br.CopyTo(outMs);
            return outMs.ToArray();
        }
        if (compType == 2)
        {
            return ProtoWire.DecompressZstd(payload);
        }
        return payload.AsSpan(0, Math.Min(decompSize, payload.Length)).ToArray();
    }

    public static void ApplyResourceRevision(string gamePath, string newR, string? silenceRev = null, string? dataRev = null, string? audioRev = null)
    {
        newR = newR.Trim().TrimStart('R', 'r');
        if (!Regex.IsMatch(newR, @"^\d+$"))
            throw new ArgumentException("Resource revision must be numeric.");

        string persistentDir = Path.Combine(gamePath, @"GenshinImpact_Data\Persistent");
        string abDir = Path.Combine(gamePath, @"GenshinImpact_Data\StreamingAssets\AssetBundles");
        Directory.CreateDirectory(persistentDir);

        void WriteRev(string name, string val)
        {
            var fullPath = Path.Combine(persistentDir, name);
            SlimmerEngine.RemoveFileLock(fullPath);
            File.WriteAllText(fullPath, val, Encoding.ASCII);
        }

        WriteRev("res_revision", newR);
        WriteRev("res_revision_eternal", newR);

        // Ensure audio_revision & PatchDone don't stay stuck at an older patch (e.g. 7.2's 49008628)
        string resolvedAudio = !string.IsNullOrWhiteSpace(audioRev) && Regex.IsMatch(audioRev, @"^\d+$") ? audioRev : newR;
        WriteRev("audio_revision", resolvedAudio);
        WriteRev("PatchDone", resolvedAudio);

        // Restore silence_revision & data_revision only when provided or missing (do not overwrite existing higher revisions with base StreamingAssets)
        string persistSilPath = Path.Combine(persistentDir, "silence_revision");
        string? resolvedSil = !string.IsNullOrWhiteSpace(silenceRev) && Regex.IsMatch(silenceRev, @"^\d+$")
            ? silenceRev
            : (!File.Exists(persistSilPath) && File.Exists(Path.Combine(abDir, "silence_revision"))
                ? File.ReadAllText(Path.Combine(abDir, "silence_revision")).Trim() : null);
        if (!string.IsNullOrEmpty(resolvedSil)) WriteRev("silence_revision", resolvedSil);

        string persistDatPath = Path.Combine(persistentDir, "data_revision");
        string? resolvedDat = !string.IsNullOrWhiteSpace(dataRev) && Regex.IsMatch(dataRev, @"^\d+$")
            ? dataRev
            : (!File.Exists(persistDatPath) && File.Exists(Path.Combine(abDir, "data_revision"))
                ? File.ReadAllText(Path.Combine(abDir, "data_revision")).Trim() : null);
        if (!string.IsNullOrEmpty(resolvedDat)) WriteRev("data_revision", resolvedDat);

        // Keep base_res_version_hash, DownloadPref ("0": 1 + incrementVerify), and HKCU ResourceRevision in sync
        SlimmerEngine.EnsureBaseResVersionHash(gamePath);
        SlimmerEngine.EnsureDownloadPrefCommonRes(gamePath);
        try
        {
            if (int.TryParse(newR, out int revInt))
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\miHoYo\Genshin Impact", writable: true);
                if (key?.GetValue("ResourceRevision_h3026549052") != null)
                {
                    key.SetValue("ResourceRevision_h3026549052", revInt, Microsoft.Win32.RegistryValueKind.DWord);
                }
            }
        }
        catch { }
    }
}