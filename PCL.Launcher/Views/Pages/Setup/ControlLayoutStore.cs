using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Platform;
using PCL.Core.App;

namespace PCL.Views.Pages.Setup;

public sealed class ControlLayoutItem
{
    public string FilePath { get; set; } = "";
    public string Name { get; set; } = "Default";
    public string Version { get; set; } = "1.0";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public JsonObject Json { get; set; } = new();

    public string Info => $"v{Version}" + (string.IsNullOrWhiteSpace(Author) ? "" : $" · {Author}");
}

internal static class ControlLayoutStore
{
    private const string DefaultAsset = "avares://PCL.Launcher/Assets/controls/default.json";
    private const string BuiltinDefaultVersion = "1.1";

    public static string DirectoryPath => Path.Combine(Paths.Data, "Controls");

    public static JsonObject LoadDefaultJson()
    {
        using var stream = AssetLoader.Open(new Uri(DefaultAsset));
        using var reader = new StreamReader(stream);
        return JsonNode.Parse(reader.ReadToEnd()) as JsonObject ?? new JsonObject();
    }

    public static List<ControlLayoutItem> LoadAll()
    {
        Directory.CreateDirectory(DirectoryPath);
        // active.json 是当前激活布局的运行时副本，不能作为独立布局项重复列出来。
        var files = Directory.EnumerateFiles(DirectoryPath, "*.json")
            .Where(file => !string.Equals(Path.GetFileName(file), "active.json", StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName)
            .ToList();
        if (files.Count == 0)
        {
            var defaultItem = CreateBuiltinDefaultItem();
            Save(defaultItem);
            return [defaultItem];
        }
        var result = new List<ControlLayoutItem>();
        foreach (var file in files)
        {
            try
            {
                var json = JsonNode.Parse(File.ReadAllText(file)) as JsonObject;
                if (json is null) continue;
                var name = ReadString(json, "name", Path.GetFileNameWithoutExtension(file));
                var version = ReadString(json, "version", "1.0");
                var author = ReadString(json, "author", "");
                // 自动升级旧版内置 Default (v1.0) 到无重叠的新默认排版 (v1.1)。
                if (string.Equals(Path.GetFileName(file), "Default.json", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(author, "PCL CE", StringComparison.Ordinal)
                    && string.Equals(version, "1.0", StringComparison.Ordinal))
                {
                    var upgraded = CreateBuiltinDefaultItem();
                    Save(upgraded);
                    result.Add(upgraded);
                    continue;
                }

                result.Add(new ControlLayoutItem
                {
                    FilePath = file,
                    Name = name,
                    Version = version,
                    Author = author,
                    Description = ReadString(json, "description", ""),
                    Json = json
                });
            }
            catch
            {
                // Ignore broken layouts; the editor can re-import them.
            }
        }
        result.Sort((left, right) =>
        {
            var baseCompare = string.Compare(BaseName(left.Name), BaseName(right.Name), StringComparison.OrdinalIgnoreCase);
            return baseCompare != 0 ? baseCompare : CopyIndex(left.Name).CompareTo(CopyIndex(right.Name));
        });
        return result;
    }

    private static ControlLayoutItem CreateBuiltinDefaultItem() => new()
    {
        FilePath = Path.Combine(DirectoryPath, "Default.json"),
        Name = "Default",
        Version = BuiltinDefaultVersion,
        Author = "PCL CE",
        Description = "PCL CE 内置虚拟按键布局",
        Json = LoadDefaultJson()
    };

    /// <summary>Strips a trailing copy suffix such as " (1)".</summary>
    public static string BaseName(string name)
    {
        var close = name.LastIndexOf('(');
        if (close < 0 || !name.TrimEnd().EndsWith(')')) return name.Trim();
        var digits = name[(close + 1)..].TrimEnd(')').Trim();
        if (digits.Length == 0 || !digits.All(char.IsDigit)) return name.Trim();
        return name[..close].TrimEnd();
    }

    /// <summary>Returns the numeric copy suffix, or 0 for the original.</summary>
    public static int CopyIndex(string name)
    {
        var close = name.LastIndexOf('(');
        if (close < 0 || !name.TrimEnd().EndsWith(')')) return 0;
        var digits = name[(close + 1)..].TrimEnd(')').Trim();
        return int.TryParse(digits, out var value) ? value : 0;
    }

    public static string ActiveFilePath => Path.Combine(DirectoryPath, "active.json");

    /// <summary>Writes the layout the game should load next.</summary>
    public static void SetActive(ControlLayoutItem item)
    {
        Save(item);
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(ActiveFilePath, item.Json.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
    }

    public static void Save(ControlLayoutItem item)
    {
        Directory.CreateDirectory(DirectoryPath);
        item.FilePath = string.IsNullOrWhiteSpace(item.FilePath)
            ? Path.Combine(DirectoryPath, Sanitize(item.Name) + ".json")
            : item.FilePath;
        item.Json["name"] = item.Name;
        item.Json["version"] = item.Version;
        item.Json["author"] = item.Author;
        item.Json["description"] = item.Description;
        File.WriteAllText(item.FilePath, item.Json.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
    }

    public static ControlLayoutItem CreateFrom(ControlLayoutItem source, string name)
    {
        var item = new ControlLayoutItem
        {
            FilePath = Path.Combine(DirectoryPath, Sanitize(name) + ".json"),
            Name = name,
            Version = source.Version,
            Author = source.Author,
            Description = source.Description,
            Json = JsonNode.Parse(source.Json.ToJsonString()) as JsonObject ?? new JsonObject()
        };
        Save(item);
        return item;
    }

    public static ControlLayoutItem Import(string json, string fileName)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("不是有效的 JSON 布局");
        var name = ReadString(root, "name", Path.GetFileNameWithoutExtension(fileName));
        var candidate = Path.Combine(DirectoryPath, Sanitize(name) + ".json");
        if (File.Exists(candidate)) candidate = Path.Combine(DirectoryPath, Sanitize(name) + "-" + DateTime.Now.Ticks + ".json");
        var item = new ControlLayoutItem
        {
            FilePath = candidate,
            Name = name,
            Version = ReadString(root, "version", "1.0"),
            Author = ReadString(root, "author", ""),
            Description = ReadString(root, "description", ""),
            Json = root
        };
        Save(item);
        return item;
    }

    private static string ReadString(JsonObject json, string name, string fallback) =>
        json[name]?.GetValue<string>() ?? fallback;

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var text = new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(text) ? "layout" : text;
    }
}
