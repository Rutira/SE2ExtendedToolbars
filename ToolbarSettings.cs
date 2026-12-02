using System.Text.Json;
using SE2Core;

namespace SE2ExtendedToolbars;

internal static class ToolbarSettings
{
    public const int MinimumPageCount = 9;
    public const int MaximumPageCount = 30;
    public const int DefaultPageCount = 20;

    private static readonly object Gate = new();
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SpaceEngineers2",
        "ExtendedToolbars",
        "settings.json");
    private static bool _loaded;
    private static int _pageCount = DefaultPageCount;

    public static int PageCount
    {
        get
        {
            Load();
            lock (Gate)
                return _pageCount;
        }
    }

    public static void Load()
    {
        lock (Gate)
        {
            if (_loaded)
                return;

            _loaded = true;
            if (!File.Exists(SettingsPath))
                return;

            try
            {
                SettingsDocument? document = JsonSerializer.Deserialize<SettingsDocument>(File.ReadAllText(SettingsPath));
                if (document is null || document.PageCount < MinimumPageCount || document.PageCount > MaximumPageCount)
                {
                    Log.Write($"Invalid toolbar page count in {SettingsPath}; using the default of {DefaultPageCount}.");
                    return;
                }

                _pageCount = document.PageCount;
            }
            catch (IOException ex)
            {
                Log.Write($"Could not read toolbar settings from {SettingsPath}: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Log.Write($"Could not read toolbar settings from {SettingsPath}: {ex.Message}");
            }
            catch (JsonException ex)
            {
                Log.Write($"Could not parse toolbar settings from {SettingsPath}: {ex.Message}");
            }
        }
    }

    public static int SetPageCount(int pageCount)
    {
        if (pageCount < MinimumPageCount || pageCount > MaximumPageCount)
            throw new ArgumentOutOfRangeException(nameof(pageCount), pageCount, $"Page count must be between {MinimumPageCount} and {MaximumPageCount}.");

        Load();
        lock (Gate)
        {
            if (_pageCount == pageCount)
                return _pageCount;

            _pageCount = pageCount;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new SettingsDocument { PageCount = pageCount }, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (IOException ex)
            {
                Log.Write($"Could not save toolbar settings to {SettingsPath}: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Log.Write($"Could not save toolbar settings to {SettingsPath}: {ex.Message}");
            }

            return _pageCount;
        }
    }

    private sealed class SettingsDocument
    {
        public int PageCount { get; init; } = DefaultPageCount;
    }
}
