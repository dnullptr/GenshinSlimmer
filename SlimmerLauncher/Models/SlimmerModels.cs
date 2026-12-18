using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace SlimmerLauncher.Models;

public enum GenderSkipMode
{
    KeepAll = 0,
    SkipGirlKeepBoy = 1,
    SkipBoyKeepGirl = 2
}

public sealed class RegionCategoryDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string[] SearchPaths { get; set; } = [];
    public string[] Patterns { get; set; } = [];
    public string[] ExcludePatterns { get; set; } = [];
    public bool SafePreset { get; set; }
    public bool IsWarning { get; set; }
    public bool IsGenderOption { get; set; }
}

public sealed class RegionCategoryRow : INotifyPropertyChanged
{
    private bool _isSelected;
    private int _fileCount;
    private long _activeBytes;
    private int _stubbedCount;
    private string _sizeText = "0 MB";
    private string _statusColorHex = "#8B949E";
    private string _badgeBgHex = "#161B22";

    public RegionCategoryDefinition Definition { get; set; } = new();
    public List<string> MatchedFiles { get; set; } = [];

    public string Name => Definition.Name;
    public string Subtitle => Definition.Subtitle;
    public bool IsWarning => Definition.IsWarning;
    public string NameColorHex => Definition.IsWarning ? "#FF7B72" : (Definition.Id == "Snezhnaya72" ? "#3FB950" : "#F0F6FC");

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public int FileCount
    {
        get => _fileCount;
        set { _fileCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(FilesLabel)); }
    }

    public string FilesLabel => $"{_fileCount} files";

    public long ActiveBytes
    {
        get => _activeBytes;
        set { _activeBytes = value; OnPropertyChanged(); }
    }

    public int StubbedCount
    {
        get => _stubbedCount;
        set { _stubbedCount = value; OnPropertyChanged(); }
    }

    public string SizeText
    {
        get => _sizeText;
        set { _sizeText = value; OnPropertyChanged(); }
    }

    public string StatusColorHex
    {
        get => _statusColorHex;
        set { _statusColorHex = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBrush)); }
    }

    public string BadgeBgHex
    {
        get => _badgeBgHex;
        set { _badgeBgHex = value; OnPropertyChanged(); OnPropertyChanged(nameof(BadgeBrush)); }
    }

    public Brush NameBrush => ParseBrush(NameColorHex);
    public Brush SubtitleBrush => ParseBrush(Definition.IsWarning ? "#FFA198" : "#8B949E");
    public Brush RowBgBrush => ParseBrush(Definition.IsWarning ? "#1E161B" : "#12171E");
    public Brush RowBorderBrush => ParseBrush(Definition.IsWarning ? "#5A2630" : "#21262D");
    public Brush StatusBrush => ParseBrush(_statusColorHex);
    public Brush BadgeBrush => ParseBrush(_badgeBgHex);

    private static SolidColorBrush ParseBrush(string hex)
    {
        hex = hex.TrimStart('#');
        byte a = 255;
        int i = 0;
        if (hex.Length == 8) { a = Convert.ToByte(hex.Substring(0, 2), 16); i = 2; }
        byte r = Convert.ToByte(hex.Substring(i, 2), 16);
        byte g = Convert.ToByte(hex.Substring(i + 2, 2), 16);
        byte b = Convert.ToByte(hex.Substring(i + 4, 2), 16);
        return new SolidColorBrush(Color.FromArgb(a, r, g, b));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class GameInstallStatus
{
    public bool IsValid { get; init; }
    public string GamePath { get; init; } = "";
    public string GameVersion { get; init; } = "Unknown";
    public int Channel { get; init; } = 1;
    public List<string> InstalledAudioLangs { get; init; } = [];
    public string ChannelName { get; init; } = "OSRELWin";
    public string ScriptVersion { get; init; } = "?";
    public string LocalResRevision { get; init; } = "?";
    public string LocalResRevisionEternal { get; init; } = "?";
    public string LocalSilenceRevision { get; init; } = "?";
    public string LocalDataRevision { get; init; } = "?";
    public string LocalAudioRevision { get; init; } = "?";
    public int ManifestSyncedCount { get; init; }
    public int PkgVersionSyncedCount { get; init; }
    public bool HasPkgVersion { get; init; }
    public string FullVersionString => $"{ChannelName}{ScriptVersion}_R{LocalResRevision}_S{LocalSilenceRevision}_D{LocalDataRevision}";
}

public sealed class LiveRevisionResult
{
    public bool Success { get; init; }
    public string Source { get; init; } = "";
    public string Version { get; init; } = "";
    public string ResRevision { get; init; } = "";
    public string SilenceRevision { get; init; } = "";
    public string DataRevision { get; init; } = "";
    public string AudioRevision { get; init; } = "";
    public string RepoResVersionUrl { get; init; } = "";
    public string ResVersionHash { get; init; } = "";
    public string ErrorMessage { get; init; } = "";
}

public sealed class SophonBranchDescriptor
{
    public string Branch { get; init; } = "main";
    public string PackageId { get; init; } = "";
    public string Password { get; init; } = "";
    public string Tag { get; init; } = "";
    public List<string> DiffTags { get; init; } = [];
    public bool IsPreDownload { get; init; }
}

public sealed class UpdateAssetOperation
{
    public required string RelativePath { get; init; }
    public required string TargetMd5 { get; init; }
    public required long TargetSize { get; init; }
    public required string CategoryField { get; init; } // "game" or "en-us" etc.
    public string OperationKind { get; init; } = "DownloadOver"; // "Patch", "DownloadOver", "SkipStub", "SkipGender", "SkipAlreadyValid"
    public string OriginalRelativePath { get; init; } = "";
    public long OriginalLength { get; init; }
    public string OriginalMd5 { get; init; } = "";
    public string PatchUrlPrefix { get; init; } = "";
    public string PatchChunkName { get; init; } = "";
    public long PatchOffset { get; init; }
    public long PatchLength { get; init; }
    public string FullManifestUrlPrefix { get; init; } = "";
    public bool FullChunksCompressed { get; init; } = true;
    public List<(string ChunkName, string ChunkMd5, long Offset, long CompSize, long DecompSize)> FullChunks { get; init; } = [];
}

public sealed class UpdatePlan
{
    public string CurrentVersion { get; init; } = "";
    public string TargetVersion { get; init; } = "";
    public bool IsPreDownload { get; init; }
    public bool UpdateAvailable { get; init; }
    public bool SupportsDeltaPatch { get; init; }
    public List<UpdateAssetOperation> Operations { get; init; } = [];
    public List<string> UnusedFilesToDelete { get; init; } = [];

    public int PatchCount { get; init; }
    public int NewFileCount { get; init; }
    public int SkippedExistingStubsCount { get; init; }
    public int SkippedGenderCutscenesCount { get; init; }
    public int AlreadyUpToDateCount { get; init; }
    public long TotalDownloadBytes { get; init; }
    public long SavedStubBytes { get; init; }
    public long SavedGenderBytes { get; init; }
}

public sealed class UpdateProgressReport
{
    public string Stage { get; init; } = "";
    public string CurrentFile { get; init; } = "";
    public int CompletedItems { get; init; }
    public int TotalItems { get; init; }
    public long BytesDownloaded { get; init; }
    public long TotalBytesToDownload { get; init; }
    public double SpeedBytesPerSec { get; init; }
}