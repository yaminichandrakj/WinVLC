using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
namespace WinVLC.Core;

/// <summary>Generated readers and writers: no reflection, so the first load is fast and native builds work.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(List<ResumeEntry>))]
internal sealed partial class StoreJson : JsonSerializerContext;

/// <summary>One JSON file. A damaged file is set aside as .bad and defaults are used.</summary>
public sealed class JsonStore<T>(string path) where T : new()
{
    private static readonly JsonTypeInfo<T> Json = (JsonTypeInfo<T>)(StoreJson.Default.GetTypeInfo(typeof(T)) ?? throw new NotSupportedException($"Add {typeof(T)} to StoreJson."));

    public T Load()
    {
        if (!File.Exists(path)) return new T();
        try { return JsonSerializer.Deserialize(File.ReadAllText(path), Json) ?? new T(); }
        catch (JsonException) { File.Copy(path, path + ".bad", overwrite: true); return new T(); }
    }

    public void Save(T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Json));
        File.Move(temp, path, overwrite: true);
    }
}

public sealed record ResumeEntry(string Path, long Position, long Length, DateTime When);

/// <summary>Where each long item was left. Ignores the first 10 seconds, the last 5 percent and items under 2 minutes.</summary>
public sealed class ResumeStore
{
    private readonly JsonStore<List<ResumeEntry>> _store;
    private readonly List<ResumeEntry> _entries;

    public ResumeStore(string path) { _store = new(path); _entries = _store.Load(); }

    public long Get(string path) => _entries.Find(e => Same(e.Path, path))?.Position ?? 0;
    public IReadOnlyList<ResumeEntry> Recent(int count) => [.. _entries.OrderByDescending(e => e.When).Take(count)];

    public void Update(string path, long position, long length)
    {
        _entries.RemoveAll(e => Same(e.Path, path));
        if (length >= 120_000 && position >= 10_000 && position < length * 0.95)
            _entries.Add(new(path, position, length, DateTime.UtcNow));
        _store.Save(_entries);
    }

    public void Clear() { _entries.Clear(); _store.Save(_entries); }
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
