using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SlimmerLauncher.Models;

namespace SlimmerLauncher.Services;

public sealed class GameLocatorService
{
    public const string EmptyMd5 = "d41d8cd98f00b204e9800998ecf8427e";
    public const string EmptyHash = "ef46db3751d8e999";

    private sealed class LauncherSettings
    {
        public string GamePath { get; set; } = "";
        public int GenderSkipMode { get; set; } = 0;
        public bool SkipStubbedOrMissingUgcOnUpdate { get; set; } = true;
    }

    private static string SettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher");
    private static string SettingsPath => Path.Combine(SettingsDir, "settings.json");

    public static bool IsValidGameDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return Directory.Exists(Path.Combine(path.Trim().Trim('"'), "GenshinImpact_Data"));
    }

    public static (string GamePath, GenderSkipMode GenderMode, bool SkipMissingUgc) LoadSavedSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var s = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(SettingsPath));
                if (s != null)
                {
                    return (s.GamePath ?? "", (GenderSkipMode)s.GenderSkipMode, s.SkipStubbedOrMissingUgcOnUpdate);
                }
            }
        }
        catch { }

        // Backward compat with legacy path.ini next to executable
        var legacyIni = Path.Combine(AppContext.BaseDirectory, "path.ini");
        if (File.Exists(legacyIni))
        {
            var p = File.ReadAllText(legacyIni).Trim().Trim('"');
            if (IsValidGameDirectory(p)) return (p, GenderSkipMode.KeepAll, true);
        }

        return ("", GenderSkipMode.KeepAll, true);
    }

    public static void SaveSettings(string gamePath, GenderSkipMode genderMode, bool skipMissingUgc)
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            var json = JsonSerializer.Serialize(new LauncherSettings
            {
                GamePath = gamePath,
                GenderSkipMode = (int)genderMode,
                SkipStubbedOrMissingUgcOnUpdate = skipMissingUgc
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json, Encoding.UTF8);
        }
        catch { }
    }

    public static string? AutoDetectGamePath()
    {
        var (saved, _, _) = LoadSavedSettings();
        if (IsValidGameDirectory(saved)) return saved;

        // 1. Check HoYoPlay gamedata.dat (%APPDATA%\Cognosphere\HYP\1_0\data\gamedata.dat)
        try
        {
            var hypGameData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Cognosphere", "HYP", "1_0", "data", "gamedata.dat");
            if (File.Exists(hypGameData))
            {
                var raw = Encoding.UTF8.GetString(File.ReadAllBytes(hypGameData));
                foreach (Match m in Regex.Matches(raw, "\\{\"download_transaction_no\"[^\\x00]+?\"installPath\":\"([^\"]+)\"[^\\x00]+?\\}"))
                {
                    var block = m.Value;
                    if (block.Contains("hk4e_global") || block.Contains("Genshin Impact", StringComparison.OrdinalIgnoreCase))
                    {
                        var candidate = m.Groups[1].Value.Replace(@"\\", @"\");
                        if (IsValidGameDirectory(candidate)) return candidate;
                    }
                }
            }
        }
        catch { }

        // 2. Check Windows Registry (HoYoPlay / Legacy Launcher)
        string[] regKeys =
        [
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HYP_1_0_global",
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Genshin Impact",
            @"HKEY_CURRENT_USER\Software\Cognosphere\HYP\1_0\hk4e_global",
            @"HKEY_CURRENT_USER\Software\miHoYo\Genshin Impact"
        ];
        foreach (var fullKey in regKeys)
        {
            try
            {
                foreach (var valName in new[] { "InstallLocation", "InstallPath", "GameInstallPath" })
                {
                    var v = Registry.GetValue(fullKey, valName, null) as string;
                    if (IsValidGameDirectory(v)) return v!.Trim();
                }
            }
            catch { }
        }

        // 3. Common installation directories across fixed drives
        string[] relCandidates =
        [
            @"Program Files\HoYoPlay\games\Genshin Impact game",
            @"HoYoPlay\games\Genshin Impact game",
            @"Games\HoYoPlay\games\Genshin Impact game",
            @"Program Files\Genshin Impact\Genshin Impact game",
            @"Genshin Impact\Genshin Impact game",
            @"Genshin Impact game"
        ];

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            foreach (var rel in relCandidates)
            {
                var p = Path.Combine(drive.RootDirectory.FullName, rel);
                if (IsValidGameDirectory(p)) return p;
            }
        }

        return null;
    }

    public static GameInstallStatus InspectInstall(string gamePath)
    {
        if (!IsValidGameDirectory(gamePath))
            return new GameInstallStatus { IsValid = false, GamePath = gamePath };

        string configIni = Path.Combine(gamePath, "config.ini");
        string gameVer = "Unknown";
        int channel = 1;
        if (File.Exists(configIni))
        {
            foreach (var line in File.ReadAllLines(configIni))
            {
                if (line.StartsWith("game_version=", StringComparison.OrdinalIgnoreCase))
                    gameVer = line.Split('=', 2)[1].Trim();
                else if (line.StartsWith("channel=", StringComparison.OrdinalIgnoreCase) && int.TryParse(line.Split('=', 2)[1].Trim(), out int ch))
                    channel = ch;
            }
        }

        // Detect installed audio packs
        var audioLangs = new List<string>();
        var langMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["English(US)"] = "en-us",
            ["Chinese"] = "zh-cn",
            ["Japanese"] = "ja-jp",
            ["Korean"] = "ko-kr"
        };
        string audioRoot = Path.Combine(gamePath, @"GenshinImpact_Data\StreamingAssets\AudioAssets");
        foreach (var kv in langMap)
        {
            if (File.Exists(Path.Combine(gamePath, $"Audio_{kv.Key}_pkg_version")) ||
                Directory.Exists(Path.Combine(audioRoot, kv.Key)))
            {
                audioLangs.Add(kv.Value);
            }
        }
        if (audioLangs.Count == 0) audioLangs.Add("en-us");

        string persistDir = Path.Combine(gamePath, @"GenshinImpact_Data\Persistent");
        string ReadPersist(string name, string fallback = "?")
        {
            var fp = Path.Combine(persistDir, name);
            return File.Exists(fp) ? File.ReadAllText(fp, Encoding.UTF8).Trim() : fallback;
        }

        string channelName = ReadPersist("ChannelName", channel == 1 ? "OSRELWin" : "CNRELWin");
        string scriptVer = ReadPersist("ScriptVersion", gameVer);
        string resRev = ReadPersist("res_revision");
        string resEternal = ReadPersist("res_revision_eternal");
        string silRev = ReadPersist("silence_revision");
        string datRev = ReadPersist("data_revision");
        string audRev = ReadPersist("audio_revision");

        int manifestSynced = 0;
        var resPersist = Path.Combine(persistDir, "res_versions_persist");
        if (File.Exists(resPersist))
        {
            manifestSynced = File.ReadLines(resPersist, Encoding.UTF8).Count(l => l.Contains(EmptyMd5, StringComparison.OrdinalIgnoreCase));
        }

        int pkgSynced = 0;
        var pkgPath = Path.Combine(gamePath, "pkg_version");
        bool hasPkg = File.Exists(pkgPath);
        if (hasPkg)
        {
            pkgSynced = File.ReadLines(pkgPath, Encoding.UTF8).Count(l => l.Contains(EmptyMd5, StringComparison.OrdinalIgnoreCase));
        }

        return new GameInstallStatus
        {
            IsValid = true,
            GamePath = gamePath,
            GameVersion = gameVer,
            Channel = channel,
            InstalledAudioLangs = audioLangs,
            ChannelName = channelName,
            ScriptVersion = scriptVer,
            LocalResRevision = resRev,
            LocalResRevisionEternal = resEternal,
            LocalSilenceRevision = silRev,
            LocalDataRevision = datRev,
            LocalAudioRevision = audRev,
            ManifestSyncedCount = manifestSynced,
            PkgVersionSyncedCount = pkgSynced,
            HasPkgVersion = hasPkg
        };
    }

    public static void UpdateConfigIniVersion(string gamePath, string newVersion)
    {
        string configIni = Path.Combine(gamePath, "config.ini");
        if (!File.Exists(configIni)) return;
        var lines = File.ReadAllLines(configIni, Encoding.UTF8).ToList();
        bool found = false;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("game_version=", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"game_version={newVersion}";
                found = true;
            }
        }
        if (!found) lines.Insert(1, $"game_version={newVersion}");
        SlimmerEngine.RemoveFileLock(configIni);
        File.WriteAllLines(configIni, lines, new UTF8Encoding(false));
    }
}