using System.Text.Json;
using System.Text.Json.Serialization;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.Services;

public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ILogger<JsonSettingsService> _logger;
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    public JsonSettingsService(ILogger<JsonSettingsService> logger, string? customSettingsFilePath = null)
    {
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(customSettingsFilePath))
        {
            SettingsFilePath = customSettingsFilePath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            SettingsFilePath = Path.Combine(appData, "MiniExplorer", "settings.json");
        }
    }

    public string SettingsFilePath { get; }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(SettingsFilePath))
        {
            return CreateDefaultSettings();
        }

        try
        {
            await using var stream = File.OpenRead(SettingsFilePath);
            var settings = await JsonSerializer
                .DeserializeAsync<AppSettings>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);
            return settings ?? CreateDefaultSettings();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "讀取設定檔失敗，將備份損毀檔案並使用預設設定：{Path}", SettingsFilePath);
            TryBackupCorruptFile();
            return CreateDefaultSettings();
        }
    }

    public AppSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            return CreateDefaultSettings();
        }

        try
        {
            using var stream = File.OpenRead(SettingsFilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(stream, SerializerOptions);
            return settings ?? CreateDefaultSettings();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "同步讀取設定檔失敗，將備份損毀檔案並使用預設設定：{Path}", SettingsFilePath);
            TryBackupCorruptFile();
            return CreateDefaultSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        await _saveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = SettingsFilePath + ".tmp";
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer
                    .SerializeAsync(stream, settings, SerializerOptions, cancellationToken)
                    .ConfigureAwait(false);
            }

            File.Move(tempPath, SettingsFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "儲存設定檔失敗：{Path}", SettingsFilePath);
        }
        finally
        {
            _saveLock.Release();
        }
    }

    public void Save(AppSettings settings)
    {
        _saveLock.Wait();
        try
        {
            var directory = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = SettingsFilePath + ".tmp";
            using (var stream = File.Create(tempPath))
            {
                JsonSerializer.Serialize(stream, settings, SerializerOptions);
            }

            File.Move(tempPath, SettingsFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "同步儲存設定檔失敗：{Path}", SettingsFilePath);
        }
        finally
        {
            _saveLock.Release();
        }
    }

    public async Task ExportBookmarksAsync(
        string filePath,
        IReadOnlyList<BookmarkItem> bookmarks,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var document = new BookmarkExportDocument
        {
            SchemaVersion = 1,
            ExportedAt = DateTimeOffset.UtcNow,
            Bookmarks = bookmarks.Select(b => new BookmarkItem
            {
                Id = string.IsNullOrWhiteSpace(b.Id) ? Guid.NewGuid().ToString("N") : b.Id,
                Name = b.Name,
                Path = b.Path
            }).ToList()
        };

        await using var stream = File.Create(filePath);
        await JsonSerializer
            .SerializeAsync(stream, document, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<BookmarkImportResult> ImportBookmarksAsync(
        string filePath,
        IReadOnlyList<BookmarkItem> currentBookmarks,
        BookmarkImportMode mode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        await using var stream = File.OpenRead(filePath);
        var document = await JsonSerializer
            .DeserializeAsync<BookmarkExportDocument>(stream, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        if (document is null || document.Bookmarks is null)
        {
            throw new InvalidDataException("書籤檔案格式無效。");
        }

        var validIncoming = document.Bookmarks
            .Where(b => !string.IsNullOrWhiteSpace(b.Path))
            .Select(b => new BookmarkItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = string.IsNullOrWhiteSpace(b.Name) ? b.Path : b.Name.Trim(),
                Path = b.Path.Trim()
            })
            .ToList();

        if (mode == BookmarkImportMode.Replace)
        {
            var deduplicated = new List<BookmarkItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var skipped = 0;

            foreach (var item in validIncoming)
            {
                if (seen.Add(item.Path))
                {
                    deduplicated.Add(item);
                }
                else
                {
                    skipped++;
                }
            }

            return new BookmarkImportResult
            {
                ImportedCount = deduplicated.Count,
                SkippedDuplicateCount = skipped,
                ResultingBookmarks = deduplicated
            };
        }

        var merged = currentBookmarks
            .Select(b => new BookmarkItem { Id = b.Id, Name = b.Name, Path = b.Path })
            .ToList();
        var existingPaths = new HashSet<string>(
            merged.Select(b => b.Path),
            StringComparer.OrdinalIgnoreCase);

        var importedCount = 0;
        var skippedDuplicates = 0;

        foreach (var item in validIncoming)
        {
            if (existingPaths.Add(item.Path))
            {
                merged.Add(item);
                importedCount++;
            }
            else
            {
                skippedDuplicates++;
            }
        }

        return new BookmarkImportResult
        {
            ImportedCount = importedCount,
            SkippedDuplicateCount = skippedDuplicates,
            ResultingBookmarks = merged
        };
    }

    private static AppSettings CreateDefaultSettings()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var downloads = Path.Combine(userProfile, "Downloads");

        var bookmarks = new List<BookmarkItem>();
        AddBookmarkIfExists(bookmarks, "桌面", desktop);
        AddBookmarkIfExists(bookmarks, "文件", documents);
        AddBookmarkIfExists(bookmarks, "下載", downloads);

        return new AppSettings
        {
            Bookmarks = bookmarks
        };
    }

    private static void AddBookmarkIfExists(List<BookmarkItem> bookmarks, string name, string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            bookmarks.Add(new BookmarkItem { Name = name, Path = path });
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            var backupPath = $"{SettingsFilePath}.corrupt.{DateTime.Now:yyyyMMddHHmmss}.bak";
            File.Copy(SettingsFilePath, backupPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "備份損毀設定檔失敗。");
        }
    }
}
