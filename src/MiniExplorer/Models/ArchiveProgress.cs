namespace Com.MiniExplorer.Models;

public readonly record struct ArchiveProgress(long ProcessedBytes, long TotalBytes, string CurrentName)
{
    public double Percent => TotalBytes <= 0 ? 0 : Math.Clamp(ProcessedBytes * 100.0 / TotalBytes, 0, 100);
}
