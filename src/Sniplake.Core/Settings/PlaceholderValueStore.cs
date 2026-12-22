using System.Text.Json;

namespace Sniplake.Core.Settings;

/// <summary>
/// Remembers the last value typed for each placeholder name (shared by all documents), so the fill-in form
/// can start with it. Lives next to settings.json in %AppData%, never in the root folder.
/// Secret values must never be passed to <see cref="SaveAsync"/>.
/// </summary>
public sealed class PlaceholderValueStore
{
    private readonly string _filePath;
    private Dictionary<string, string>? _values;

    public PlaceholderValueStore(string filePath)
    {
        _filePath = filePath;
    }

    /// <summary>The remembered value for each of the names that has one.</summary>
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(IEnumerable<string> names)
    {
        var values = await LoadAsync();
        return names.Where(values.ContainsKey).Distinct().ToDictionary(name => name, name => values[name]);
    }

    public async Task SaveAsync(IReadOnlyDictionary<string, string> newValues)
    {
        var values = await LoadAsync();
        foreach (var (name, value) in newValues)
        {
            values[name] = value;
        }

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = _filePath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, values, new JsonSerializerOptions { WriteIndented = true });
        }
        File.Move(tempPath, _filePath, overwrite: true);
    }

    private async Task<Dictionary<string, string>> LoadAsync()
    {
        if (_values is not null)
        {
            return _values;
        }

        if (File.Exists(_filePath))
        {
            try
            {
                await using var stream = File.OpenRead(_filePath);
                _values = await JsonSerializer.DeserializeAsync<Dictionary<string, string>>(stream);
            }
            catch (JsonException)
            {
                // Remembered values are a convenience; an unreadable file just starts over.
            }
        }
        return _values ??= new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
