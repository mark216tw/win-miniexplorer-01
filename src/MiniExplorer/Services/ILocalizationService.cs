namespace Com.MiniExplorer.Services;

public interface ILocalizationService
{
    string GetString(string key, string? fallback = null);

    string GetFormatted(string key, string fallback, params object[] args);
}
