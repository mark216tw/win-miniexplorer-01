using System.Text.Json.Serialization;
using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(BookmarkExportDocument))]
internal sealed partial class AppJsonContext : JsonSerializerContext
{
}
