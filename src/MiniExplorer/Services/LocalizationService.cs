using Microsoft.Extensions.Logging;
using Microsoft.Windows.ApplicationModel.Resources;

namespace Com.MiniExplorer.Services;

public sealed class LocalizationService : ILocalizationService
{
    private readonly ILogger<LocalizationService> _logger;
    private readonly ResourceLoader? _resourceLoader;

    public LocalizationService(ILogger<LocalizationService> logger)
    {
        _logger = logger;
        try
        {
            _resourceLoader = new ResourceLoader();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "無法初始化 ResourceLoader，將使用後備字串。");
        }
    }

    public string GetString(string key, string? fallback = null)
    {
        if (_resourceLoader is not null)
        {
            try
            {
                var value = _resourceLoader.GetString(key);
                if (!string.IsNullOrEmpty(value))
                {
                    return value;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "讀取資源字串失敗：{Key}", key);
            }
        }

        return fallback ?? key;
    }

    public string GetFormatted(string key, string fallback, params object[] args)
    {
        var template = GetString(key, fallback);
        return string.Format(template, args);
    }
}
