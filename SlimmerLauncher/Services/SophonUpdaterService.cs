using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Hi3Helper.SharpHDiffPatch;
using SlimmerLauncher.Models;

namespace SlimmerLauncher.Services;

public static class SophonUpdaterService
{
    private const string GlobalBranchesUrl = "https://sg-hyp-api.hoyoverse.com/hyp/hyp-connect/api/getGameBranches?launcher_id=VYTpXlbWo8&game_ids[]=gopR6Cufr3";
    private const string GlobalPlatApp = "ddxf5qt290cg";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = 16,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return client;
    }

    public static async Task<(SophonBranchDescriptor Main, SophonBranchDescriptor? PreDownload)> FetchGameBranchesAsync(CancellationToken ct = default)
    {
        var raw = await Http.GetStringAsync(GlobalBranchesUrl, ct);
        using var doc = JsonDocument.Parse(raw);
        var b0 = doc.RootElement.GetProperty("data").GetProperty("game_branches")[0];

        SophonBranchDescriptor ParseBranch(JsonElement el, bool isPre)
        {
            var diffTags = new List<string>();
            if (el.TryGetProperty("diff_tags", out var dt) && dt.ValueKind == JsonValueKind.Array)
            {
                foreach (var t in dt.EnumerateArray()) diffTags.Add(t.GetString() ?? "");
            }
            return new SophonBranchDescriptor
            {
                Branch = el.GetProperty("branch").GetString() ?? "main",
                PackageId = el.GetProperty("package_id").GetString() ?? "",
                Password = el.GetProperty("password").GetString() ?? "",
                Tag = el.GetProperty("tag").GetString() ?? "",
                DiffTags = diffTags,
                IsPreDownload = isPre
            };
        }

        var main = ParseBranch(b0.GetProperty("main"), false);
        SophonBranchDescriptor? pre = null;
        if (b0.TryGetProperty("pre_download", out var preEl) && preEl.ValueKind == JsonValueKind.Object)
        {
            pre = ParseBranch(preEl, true);
        }
        return (main, pre);
    }

    public static Task<UpdatePlan> BuildUpdatePlanAsync(
        GameInstallStatus install,
        SophonBranchDescriptor branch,
        GenderSkipMode genderSkipMode,
        bool skipStubbedOrMissingUgc,
        CancellationToken ct = default)
        => Task.Run(() => BuildUpdatePlanCoreAsync(install, branch, genderSkipMode, skipStubbedOrMissingUgc, ct), ct);

    private static async Task<UpdatePlan> BuildUpdatePlanCoreAsync(
        GameInstallStatus install,
        SophonBranchDescriptor branch,
        GenderSkipMode genderSkipMode,
        bool skipStubbedOrMissingUgc,
        CancellationToken ct)
    {
        string currentVer = install.GameVersion;
        if (!branch.IsPreDownload && string.Equals(currentVer, branch.Tag, StringComparison.OrdinalIgnoreCase))
        {
            return new UpdatePlan
            {
                CurrentVersion = currentVer,
                TargetVersion = branch.Tag,
                UpdateAvailable = false
            };
        }

        var neededFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "game" };
        foreach (var lang in install.InstalledAudioLangs) neededFields.Add(lang);

        // Fetch full build manifests (provides chunked fallback + directory structure)
        string getBuildUrl = $"https://sg-public-api.hoyoverse.com/downloader/sophon_chunk/api/getBuild?branch={Uri.EscapeDataString(branch.Branch)}&package_id={Uri.EscapeDataString(branch.PackageId)}&password={Uri.EscapeDataString(branch.Password)}&plat_app={GlobalPlatApp}";
        var buildRaw = await Http.GetStringAsync(getBuildUrl, ct);
        using var buildDoc = JsonDocument.Parse(buildRaw);

        var fullManifests = new Dictionary<string, (string ChunkUrlPrefix, bool Compressed, List<ProtoWire.ParsedManifestAsset> Assets)>(StringComparer.OrdinalIgnoreCase);
        foreach (var manEl in buildDoc.RootElement.GetProperty("data").GetProperty("manifests").EnumerateArray())
        {
            var field = manEl.GetProperty("matching_field").GetString() ?? "";
            if (!neededFields.Contains(field)) continue;

            var manId = manEl.GetProperty("manifest").GetProperty("id").GetString() ?? "";
            var manPrefix = manEl.GetProperty("manifest_download").GetProperty("url_prefix").GetString() ?? "";
            bool manComp = manEl.GetProperty("manifest_download").GetProperty("compression").GetInt32() == 1;
            var chunkPrefix = manEl.GetProperty("chunk_download").GetProperty("url_prefix").GetString() ?? "";
            bool chunkComp = manEl.GetProperty("chunk_download").GetProperty("compression").GetInt32() == 1;

            var manBytes = await Http.GetByteArrayAsync($"{manPrefix.TrimEnd('/')}/{manId}", ct);
            if (manComp) manBytes = ProtoWire.DecompressZstd(manBytes);
            var parsed = ProtoWire.ParseSophonManifestProto(manBytes);
            fullManifests[field] = (chunkPrefix, chunkComp, parsed);
        }

        // Check if current version supports fast delta patch (getPatchBuild)
        bool hasDelta = branch.DiffTags.Any(t => string.Equals(t, currentVer, StringComparison.OrdinalIgnoreCase));
        var patchManifests = new Dictionary<string, (string DiffUrlPrefix, List<ProtoWire.ParsedPatchAsset> Assets, List<string> Unused)>(StringComparer.OrdinalIgnoreCase);

        if (hasDelta)
        {
            string getPatchUrl = $"https://sg-public-api.hoyoverse.com/downloader/sophon_chunk/api/getPatchBuild?branch={Uri.EscapeDataString(branch.Branch)}&package_id={Uri.EscapeDataString(branch.PackageId)}&password={Uri.EscapeDataString(branch.Password)}&plat_app={GlobalPlatApp}";
            using var postReq = new HttpRequestMessage(HttpMethod.Post, getPatchUrl)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            using var postResp = await Http.SendAsync(postReq, ct);
            postResp.EnsureSuccessStatusCode();
            var patchRaw = await postResp.Content.ReadAsStringAsync(ct);
            using var patchDoc = JsonDocument.Parse(patchRaw);

            foreach (var manEl in patchDoc.RootElement.GetProperty("data").GetProperty("manifests").EnumerateArray())
            {
                var field = manEl.GetProperty("matching_field").GetString() ?? "";
                if (!neededFields.Contains(field)) continue;

                var manId = manEl.GetProperty("manifest").GetProperty("id").GetString() ?? "";
                var manPrefix = manEl.GetProperty("manifest_download").GetProperty("url_prefix").GetString() ?? "";
                bool manComp = manEl.GetProperty("manifest_download").GetProperty("compression").GetInt32() == 1;
                var diffPrefix = manEl.GetProperty("diff_download").GetProperty("url_prefix").GetString() ?? "";

                var manBytes = await Http.GetByteArrayAsync($"{manPrefix.TrimEnd('/')}/{manId}", ct);
                if (manComp) manBytes = ProtoWire.DecompressZstd(manBytes);
                var (pAssets, pUnused) = ProtoWire.ParseSophonPatchProto(manBytes);
                var unusedForVer = pUnused.TryGetValue(currentVer, out var ul) ? ul.Select(x => x.Name).ToList() : [];
                patchManifests[field] = (diffPrefix, pAssets, unusedForVer);
            }
        }

        // Index full manifests by (field, name)
        var fullLookup = new Dictionary<string, (string ChunkUrlPrefix, bool Compressed, ProtoWire.ParsedManifestAsset Asset)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (field, data) in fullManifests)
        {
            foreach (var asset in data.Assets)
            {
                if (asset.Type == 64 || asset.Size == 0 && asset.Chunks.Count == 0) continue; // directory entry
                fullLookup[$"{field}::{asset.Name}"] = (data.ChunkUrlPrefix, data.Compressed, asset);
            }
        }

        var ops = new List<UpdateAssetOperation>();
        var unusedDelete = new List<string>();
        int patchCount = 0, newCount = 0, skipStubCount = 0, skipGenderCount = 0, alreadyUpToDate = 0;
        long dlBytes = 0, savedStubBytes = 0, savedGenderBytes = 0;

        bool IsStubFile(string relPath)
        {
            string full = Path.Combine(install.GamePath, relPath.Replace('/', '\\'));
            if (File.Exists(full) && new FileInfo(full).Length == 0) return true;

            string persistAlt = "";
            if (relPath.Contains("VideoAssets/StandaloneWindows64/", StringComparison.OrdinalIgnoreCase))
            {
                persistAlt = Path.Combine(install.GamePath, @"GenshinImpact_Data\Persistent\VideoAssets\StandaloneWindows64", Path.GetFileName(relPath));
            }
            else if (relPath.Contains("AudioAssets/BeyondUGC/", StringComparison.OrdinalIgnoreCase))
            {
                persistAlt = Path.Combine(install.GamePath, @"GenshinImpact_Data\Persistent\AudioAssets\BeyondUGC", Path.GetFileName(relPath));
            }
            return !string.IsNullOrEmpty(persistAlt) && File.Exists(persistAlt) && new FileInfo(persistAlt).Length == 0;
        }

        bool ShouldSkipGender(string relPath)
        {
            if (genderSkipMode == GenderSkipMode.KeepAll) return false;
            var fn = Path.GetFileName(relPath);
            if (!fn.EndsWith(".usm", StringComparison.OrdinalIgnoreCase)) return false;
            if (genderSkipMode == GenderSkipMode.SkipGirlKeepBoy)
                return SlimmerEngine.MatchesAnyPattern(fn, SlimmerEngine.PatternsGirl);
            if (genderSkipMode == GenderSkipMode.SkipBoyKeepGirl)
                return SlimmerEngine.MatchesAnyPattern(fn, SlimmerEngine.PatternsBoy);
            return false;
        }

        if (hasDelta && patchManifests.Count > 0)
        {
            foreach (var (field, pData) in patchManifests)
            {
                unusedDelete.AddRange(pData.Unused);

                foreach (var pa in pData.Assets)
                {
                    if (!pa.ByVersionTag.TryGetValue(currentVer, out var chunk)) continue;
                    string rel = pa.Name;
                    string localPath = Path.Combine(install.GamePath, rel.Replace('/', '\\'));

                    fullLookup.TryGetValue($"{field}::{rel}", out var fullEntry);

                    // 1. Check if this file is an intentionally skipped stub (.usm or BeyondUGC)
                    bool isUgc = rel.Contains("/BeyondUGC/", StringComparison.OrdinalIgnoreCase);
                    bool isUsm = rel.EndsWith(".usm", StringComparison.OrdinalIgnoreCase);

                    if ((isUgc && skipStubbedOrMissingUgc && (!File.Exists(localPath) || new FileInfo(localPath).Length == 0)) ||
                        ((isUgc || isUsm) && IsStubFile(rel)))
                    {
                        skipStubCount++;
                        savedStubBytes += pa.Size;
                        ops.Add(new UpdateAssetOperation
                        {
                            RelativePath = rel,
                            TargetMd5 = pa.Md5,
                            TargetSize = pa.Size,
                            CategoryField = field,
                            OperationKind = "SkipStub"
                        });
                        continue;
                    }

                    // 2. Check Traveler Gender filter for new .usm cutscenes
                    if (string.IsNullOrEmpty(chunk.OriginalFileName) && ShouldSkipGender(rel))
                    {
                        skipGenderCount++;
                        savedGenderBytes += pa.Size;
                        ops.Add(new UpdateAssetOperation
                        {
                            RelativePath = rel,
                            TargetMd5 = pa.Md5,
                            TargetSize = pa.Size,
                            CategoryField = field,
                            OperationKind = "SkipGender"
                        });
                        continue;
                    }

                    // 3. Resume-safe check: if target already exists with exact target size + MD5, mark already done
                    if (File.Exists(localPath) && new FileInfo(localPath).Length == pa.Size &&
                        string.Equals(ComputeFileMd5(localPath), pa.Md5, StringComparison.OrdinalIgnoreCase))
                    {
                        alreadyUpToDate++;
                        continue;
                    }

                    // 4. HDiff vs Full DownloadOver
                    if (!string.IsNullOrEmpty(chunk.OriginalFileName))
                    {
                        string origPath = Path.Combine(install.GamePath, chunk.OriginalFileName.Replace('/', '\\'));
                        if (File.Exists(origPath) && new FileInfo(origPath).Length == chunk.OriginalFileLength)
                        {
                            patchCount++;
                            dlBytes += chunk.PatchLength;
                            ops.Add(new UpdateAssetOperation
                            {
                                RelativePath = rel,
                                TargetMd5 = pa.Md5,
                                TargetSize = pa.Size,
                                CategoryField = field,
                                OperationKind = "Patch",
                                OriginalRelativePath = chunk.OriginalFileName,
                                OriginalLength = chunk.OriginalFileLength,
                                OriginalMd5 = chunk.OriginalFileMd5,
                                PatchUrlPrefix = pData.DiffUrlPrefix,
                                PatchChunkName = chunk.PatchName,
                                PatchOffset = chunk.PatchOffset,
                                PatchLength = chunk.PatchLength,
                                FullManifestUrlPrefix = fullEntry.ChunkUrlPrefix ?? "",
                                FullChunksCompressed = fullEntry.Compressed,
                                FullChunks = fullEntry.Asset?.Chunks ?? []
                            });
                            continue;
                        }
                    }

                    newCount++;
                    dlBytes += chunk.PatchLength > 0 ? chunk.PatchLength : pa.Size;
                    ops.Add(new UpdateAssetOperation
                    {
                        RelativePath = rel,
                        TargetMd5 = pa.Md5,
                        TargetSize = pa.Size,
                        CategoryField = field,
                        OperationKind = "DownloadOver",
                        PatchUrlPrefix = pData.DiffUrlPrefix,
                        PatchChunkName = chunk.PatchName,
                        PatchOffset = chunk.PatchOffset,
                        PatchLength = chunk.PatchLength,
                        FullManifestUrlPrefix = fullEntry.ChunkUrlPrefix ?? "",
                        FullChunksCompressed = fullEntry.Compressed,
                        FullChunks = fullEntry.Asset?.Chunks ?? []
                    });
                }
            }
        }
        else
        {
            // Fallback for multi-version skips (using full Sophon chunk manifest while STILL skipping all 0KB stubs & opposite gender!)
            foreach (var (field, data) in fullManifests)
            {
                foreach (var asset in data.Assets)
                {
                    if (asset.Type == 64 || asset.Chunks.Count == 0) continue;
                    string rel = asset.Name;
                    string localPath = Path.Combine(install.GamePath, rel.Replace('/', '\\'));
                    bool isUgc = rel.Contains("/BeyondUGC/", StringComparison.OrdinalIgnoreCase);
                    bool isUsm = rel.EndsWith(".usm", StringComparison.OrdinalIgnoreCase);

                    if ((isUgc && skipStubbedOrMissingUgc && (!File.Exists(localPath) || new FileInfo(localPath).Length == 0)) ||
                        ((isUgc || isUsm) && IsStubFile(rel)))
                    {
                        skipStubCount++;
                        savedStubBytes += asset.Size;
                        continue;
                    }

                    if (ShouldSkipGender(rel))
                    {
                        skipGenderCount++;
                        savedGenderBytes += asset.Size;
                        ops.Add(new UpdateAssetOperation
                        {
                            RelativePath = rel,
                            TargetMd5 = asset.Md5,
                            TargetSize = asset.Size,
                            CategoryField = field,
                            OperationKind = "SkipGender"
                        });
                        continue;
                    }

                    if (File.Exists(localPath) && new FileInfo(localPath).Length == asset.Size &&
                        string.Equals(ComputeFileMd5(localPath), asset.Md5, StringComparison.OrdinalIgnoreCase))
                    {
                        alreadyUpToDate++;
                        continue;
                    }

                    newCount++;
                    long compBytes = asset.Chunks.Sum(c => c.CompSize);
                    dlBytes += compBytes > 0 ? compBytes : asset.Size;
                    ops.Add(new UpdateAssetOperation
                    {
                        RelativePath = rel,
                        TargetMd5 = asset.Md5,
                        TargetSize = asset.Size,
                        CategoryField = field,
                        OperationKind = "DownloadOver",
                        FullManifestUrlPrefix = data.ChunkUrlPrefix,
                        FullChunksCompressed = data.Compressed,
                        FullChunks = asset.Chunks
                    });
                }
            }
        }

        return new UpdatePlan
        {
            CurrentVersion = currentVer,
            TargetVersion = branch.Tag,
            IsPreDownload = branch.IsPreDownload,
            UpdateAvailable = true,
            SupportsDeltaPatch = hasDelta,
            Operations = ops,
            UnusedFilesToDelete = unusedDelete.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            PatchCount = patchCount,
            NewFileCount = newCount,
            SkippedExistingStubsCount = skipStubCount,
            SkippedGenderCutscenesCount = skipGenderCount,
            AlreadyUpToDateCount = alreadyUpToDate,
            TotalDownloadBytes = dlBytes,
            SavedStubBytes = savedStubBytes,
            SavedGenderBytes = savedGenderBytes
        };
    }

    public static Task ExecuteUpdatePlanAsync(
        GameInstallStatus install,
        UpdatePlan plan,
        IProgress<UpdateProgressReport> progress,
        Action<string> log,
        CancellationToken ct)
        => Task.Run(() => ExecuteUpdatePlanCoreAsync(install, plan, progress, log, ct), ct);

    private static async Task ExecuteUpdatePlanCoreAsync(
        GameInstallStatus install,
        UpdatePlan plan,
        IProgress<UpdateProgressReport> progress,
        Action<string> log,
        CancellationToken ct)
    {
        string gameRoot = install.GamePath;
        string stagingDir = Path.Combine(gameRoot, "_slimmer_staging");
        Directory.CreateDirectory(stagingDir);

        var activeOps = plan.Operations
            .Where(o => o.OperationKind is "Patch" or "DownloadOver")
            .OrderByDescending(o => o.PatchLength > 0 ? o.PatchLength : o.TargetSize)
            .ToList();

        long totalBytes = plan.TotalDownloadBytes;
        long bytesDownloaded = 0;
        int completed = 0;
        int totalItems = activeOps.Count;
        var sw = Stopwatch.StartNew();
        long lastReportTickMs = 0;

        // Keep original paths of staged output -> final relative path, applied carefully so multi-file renames never clobber sources
        var pendingMoves = new ConcurrentBag<(string StagedPath, string TargetPath)>();
        var hpatchzExe = FindHoYoPlayHPatchZ();

        using var sem = new SemaphoreSlim(6);
        int idxCounter = 0;

        var tasks = activeOps.Select(async op =>
        {
            await sem.WaitAsync(ct).ConfigureAwait(false);
            int idx = Interlocked.Increment(ref idxCounter);
            string opKey = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(op.RelativePath.ToLowerInvariant())))[..12];
            string verifiedStaged = Path.Combine(stagingDir, $"staged_{op.TargetMd5}_{opKey}.pkg");
            string legacyStaged = Path.Combine(stagingDir, $"staged_{op.TargetMd5}.pkg");
            string tempOut = Path.Combine(stagingDir, $"out_{idx:D5}.tmp");
            string targetFull = Path.Combine(gameRoot, op.RelativePath.Replace('/', '\\'));

            try
            {
                // Instant resume check: reuse verified staged file (unique path or legacy shared path)
                string? resumeFile = null;
                if (File.Exists(verifiedStaged) && new FileInfo(verifiedStaged).Length == op.TargetSize &&
                    string.Equals(ComputeFileMd5(verifiedStaged), op.TargetMd5, StringComparison.OrdinalIgnoreCase))
                {
                    resumeFile = verifiedStaged;
                }
                else if (File.Exists(legacyStaged) && new FileInfo(legacyStaged).Length == op.TargetSize &&
                    string.Equals(ComputeFileMd5(legacyStaged), op.TargetMd5, StringComparison.OrdinalIgnoreCase))
                {
                    resumeFile = legacyStaged;
                }

                if (resumeFile != null)
                {
                    long credit = op.PatchLength > 0 ? op.PatchLength : op.TargetSize;
                    long cur = Interlocked.Add(ref bytesDownloaded, credit);
                    pendingMoves.Add((resumeFile, targetFull));
                    Interlocked.Increment(ref completed);
                    ReportProgressThrottled(op.RelativePath, cur, force: false);
                    return;
                }

                bool ok = false;

                if (op.OperationKind == "Patch")
                {
                    string origFull = Path.Combine(gameRoot, op.OriginalRelativePath.Replace('/', '\\'));
                    string diffTemp = Path.Combine(stagingDir, $"diff_{idx:D5}.hdiff");
                    try
                    {
                        ReportProgressThrottled($"Downloading diff: {Path.GetFileName(op.RelativePath)}", Volatile.Read(ref bytesDownloaded), force: false);
                        await DownloadRangeToFileWithRetryAsync(
                            $"{op.PatchUrlPrefix.TrimEnd('/')}/{op.PatchChunkName}",
                            op.PatchOffset, op.PatchLength, diffTemp,
                            n =>
                            {
                                long cur = Interlocked.Add(ref bytesDownloaded, n);
                                ReportProgressThrottled(op.RelativePath, cur, force: false);
                            }, ct).ConfigureAwait(false);

                        ReportProgressThrottled($"Patching: {Path.GetFileName(op.RelativePath)}", Volatile.Read(ref bytesDownloaded), force: false);

                        // Apply HDiff using pure C# SharpHDiffPatch.Core, with hpatchz.exe fallback
                        try
                        {
                            var patcher = new HDiffPatch();
                            patcher.Initialize(diffTemp);
                            patcher.Patch(origFull, tempOut, true, ct, false, false);
                            ok = File.Exists(tempOut) && string.Equals(ComputeFileMd5(tempOut), op.TargetMd5, StringComparison.OrdinalIgnoreCase);
                        }
                        catch (Exception ex)
                        {
                            log($"SharpHDiff fallback on {op.RelativePath}: {ex.Message}");
                            ok = false;
                        }

                        if (!ok && !string.IsNullOrEmpty(hpatchzExe))
                        {
                            if (File.Exists(tempOut)) File.Delete(tempOut);
                            var psi = new ProcessStartInfo(hpatchzExe, $"-f \"{origFull}\" \"{diffTemp}\" \"{tempOut}\"")
                            {
                                CreateNoWindow = true,
                                UseShellExecute = false
                            };
                            using var proc = Process.Start(psi)!;
                            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
                            ok = proc.ExitCode == 0 && File.Exists(tempOut) && string.Equals(ComputeFileMd5(tempOut), op.TargetMd5, StringComparison.OrdinalIgnoreCase);
                        }
                    }
                    finally
                    {
                        try { if (File.Exists(diffTemp)) File.Delete(diffTemp); } catch { }
                    }
                }

                if (!ok)
                {
                    if (File.Exists(tempOut)) File.Delete(tempOut);
                    if (!string.IsNullOrEmpty(op.PatchChunkName) && op.PatchLength > 0 && string.IsNullOrEmpty(op.OriginalRelativePath))
                    {
                        await DownloadRangeToFileWithRetryAsync(
                            $"{op.PatchUrlPrefix.TrimEnd('/')}/{op.PatchChunkName}",
                            op.PatchOffset, op.PatchLength, tempOut,
                            n =>
                            {
                                long cur = Interlocked.Add(ref bytesDownloaded, n);
                                ReportProgressThrottled(op.RelativePath, cur, force: false);
                            }, ct).ConfigureAwait(false);
                        ok = File.Exists(tempOut) && string.Equals(ComputeFileMd5(tempOut), op.TargetMd5, StringComparison.OrdinalIgnoreCase);
                    }

                    if (!ok && op.FullChunks.Count > 0 && !string.IsNullOrEmpty(op.FullManifestUrlPrefix))
                    {
                        log($"Downloading full Sophon chunks for {op.RelativePath}...");
                        await DownloadFullChunksAsync(op, tempOut, n =>
                        {
                            long cur = Interlocked.Add(ref bytesDownloaded, n);
                            ReportProgressThrottled(op.RelativePath, cur, force: false);
                        }, ct).ConfigureAwait(false);
                        ok = File.Exists(tempOut) && string.Equals(ComputeFileMd5(tempOut), op.TargetMd5, StringComparison.OrdinalIgnoreCase);
                    }
                }

                if (!ok)
                    throw new IOException($"Failed to patch/verify {op.RelativePath} (MD5 mismatch).");

                File.Move(tempOut, verifiedStaged, true);
                pendingMoves.Add((verifiedStaged, targetFull));
                int done = Interlocked.Increment(ref completed);
                if (done % 25 == 0 || done == totalItems)
                {
                    log($"Progress: {done}/{totalItems} files verified ({SlimmerEngine.FormatBytes(Volatile.Read(ref bytesDownloaded))} / {SlimmerEngine.FormatBytes(totalBytes)})");
                }
                ReportProgressThrottled(op.RelativePath, Volatile.Read(ref bytesDownloaded), force: true);
            }
            finally
            {
                sem.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);

        if (plan.IsPreDownload)
        {
            log($"Pre-Download staged successfully ({completed} files verified in _slimmer_staging). Ready for launch day!");
            return;
        }

        // Apply staged files cleanly onto live game directory
        progress.Report(new UpdateProgressReport
        {
            Stage = "Applying Patched Files...",
            CurrentFile = "Updating game directory",
            CompletedItems = completed,
            TotalItems = totalItems,
            BytesDownloaded = bytesDownloaded,
            TotalBytesToDownload = totalBytes
        });

        // Remove obsolete files from previous version FIRST before moving new/patched files
        foreach (var unusedRel in plan.UnusedFilesToDelete)
        {
            string unusedFull = Path.Combine(gameRoot, unusedRel.Replace('/', '\\'));
            if (File.Exists(unusedFull))
            {
                try
                {
                    SlimmerEngine.RemoveFileLock(unusedFull);
                    File.Delete(unusedFull);
                }
                catch { }
            }
        }

        // Group by source path so duplicate-MD5 targets (e.g. Managed vs Native metadata) never fail on the 2nd Move
        foreach (var group in pendingMoves.GroupBy(x => x.StagedPath, StringComparer.OrdinalIgnoreCase))
        {
            var targets = group.Select(x => x.TargetPath).ToList();
            for (int i = 0; i < targets.Count; i++)
            {
                string target = targets[i];
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                SlimmerEngine.RemoveFileLock(target);
                if (i < targets.Count - 1)
                {
                    File.Copy(group.Key, target, true);
                }
                else
                {
                    File.Move(group.Key, target, true);
                }
            }
        }

        // Create 0KB stubs for skipped opposite-gender new cutscenes
        foreach (var skipOp in plan.Operations.Where(o => o.OperationKind == "SkipGender"))
        {
            string target = Path.Combine(gameRoot, skipOp.RelativePath.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            SlimmerEngine.RemoveFileLock(target);
            File.WriteAllBytes(target, []);
            log($"Auto-stubbed opposite-gender cutscene (0 KB): {Path.GetFileName(target)}");
        }

        // Update version markers & sync Persistent + pkg_version (GenshinSlimmer v15 Core)
        GameLocatorService.UpdateConfigIniVersion(gameRoot, plan.TargetVersion);

        string persistDir = Path.Combine(gameRoot, @"GenshinImpact_Data\Persistent");
        Directory.CreateDirectory(persistDir);
        string scriptVerFile = Path.Combine(persistDir, "ScriptVersion");
        SlimmerEngine.RemoveFileLock(scriptVerFile);
        File.WriteAllText(scriptVerFile, plan.TargetVersion, Encoding.ASCII);

        // Sync base revision numbers from newly updated StreamingAssets/AssetBundles/*
        string abDir = Path.Combine(gameRoot, @"GenshinImpact_Data\StreamingAssets\AssetBundles");
        string? resVal = File.Exists(Path.Combine(abDir, "res_revision")) ? File.ReadAllText(Path.Combine(abDir, "res_revision")).Trim() : null;
        string? silVal = File.Exists(Path.Combine(abDir, "silence_revision")) ? File.ReadAllText(Path.Combine(abDir, "silence_revision")).Trim() : null;
        string? datVal = File.Exists(Path.Combine(abDir, "data_revision")) ? File.ReadAllText(Path.Combine(abDir, "data_revision")).Trim() : null;
        if (!string.IsNullOrEmpty(resVal))
        {
            DispatchRevisionService.ApplyResourceRevision(gameRoot, resVal, silVal, datVal, resVal);
        }

        // If live server revision is already reachable for TargetVersion, apply it too
        var liveRev = await DispatchRevisionService.FetchLiveRevisionsAsync(gameRoot, null, ct).ConfigureAwait(false);
        if (liveRev.Success && !string.IsNullOrEmpty(liveRev.ResRevision))
        {
            DispatchRevisionService.ApplyResourceRevision(gameRoot, liveRev.ResRevision, liveRev.SilenceRevision, liveRev.DataRevision, liveRev.AudioRevision);
            log($"Synced live server R-revision ({liveRev.ResRevision}) from {liveRev.Source}.");
        }

        // Sync manifests & pkg_version for all 0KB stubs so neither HoYoPlay nor in-game door tries to re-download
        SlimmerEngine.SyncManifests(gameRoot);
        SlimmerEngine.EnsureDownloadPrefCommonRes(gameRoot, plan.TargetVersion);
        SlimmerEngine.SyncPkgVersion(gameRoot);

        // Clear stale Persistent\base_revision from earlier major patches (official client omits it when synced)
        string staleBaseRev = Path.Combine(persistDir, "base_revision");
        if (File.Exists(staleBaseRev))
        {
            try { SlimmerEngine.RemoveFileLock(staleBaseRev); File.Delete(staleBaseRev); } catch { }
        }

        try { Directory.Delete(stagingDir, true); } catch { }
        log($"Update to {plan.TargetVersion} COMPLETE! Config, Persistent manifests, and 0KB stubs synced.");

        void ReportProgressThrottled(string file, long curBytes, bool force)
        {
            if (totalBytes <= 0) return;
            long now = Environment.TickCount64;
            long prev = Volatile.Read(ref lastReportTickMs);
            if (!force && (now - prev) < 120) return;
            if (!force && Interlocked.CompareExchange(ref lastReportTickMs, now, prev) != prev) return;
            if (force) Interlocked.Exchange(ref lastReportTickMs, now);

            progress.Report(new UpdateProgressReport
            {
                Stage = plan.IsPreDownload ? "Pre-Downloading" : "Downloading & Patching",
                CurrentFile = file,
                CompletedItems = Volatile.Read(ref completed),
                TotalItems = totalItems,
                BytesDownloaded = Math.Min(curBytes, totalBytes),
                TotalBytesToDownload = totalBytes,
                SpeedBytesPerSec = sw.Elapsed.TotalSeconds > 0.2 ? curBytes / sw.Elapsed.TotalSeconds : 0
            });
        }
    }

    private static async Task DownloadRangeToFileWithRetryAsync(
        string url, long offset, long length, string outPath,
        Action<long> onBytesRead, CancellationToken ct)
    {
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            long attemptRead = 0;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);
                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();

                await using var net = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
                var buf = new byte[81920];
                int read;
                while ((read = await net.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await fs.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(false);
                    attemptRead += read;
                    onBytesRead(read);
                }
                return;
            }
            catch when (attempt < 4 && !ct.IsCancellationRequested)
            {
                if (attemptRead > 0) onBytesRead(-attemptRead);
                await Task.Delay(500 * attempt, ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task DownloadFullChunksAsync(
        UpdateAssetOperation op, string outPath, Action<long> onBytesRead, CancellationToken ct)
    {
        await using var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
        fs.SetLength(op.TargetSize);
        foreach (var ch in op.FullChunks.OrderBy(c => c.Offset))
        {
            string url = $"{op.FullManifestUrlPrefix.TrimEnd('/')}/{ch.ChunkName}";
            var compBytes = await Http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
            onBytesRead(compBytes.Length);
            var payload = op.FullChunksCompressed ? ProtoWire.DecompressZstd(compBytes) : compBytes;
            fs.Position = ch.Offset;
            await fs.WriteAsync(payload, ct).ConfigureAwait(false);
        }
    }

    private static string ComputeFileMd5(string path)
    {
        using var md5 = MD5.Create();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024);
        var hash = md5.ComputeHash(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? FindHoYoPlayHPatchZ()
    {
        string hypRoot = @"C:\Program Files\HoYoPlay";
        if (!Directory.Exists(hypRoot)) return null;
        return Directory.EnumerateFiles(hypRoot, "hpatchz.exe", SearchOption.AllDirectories).FirstOrDefault();
    }
}