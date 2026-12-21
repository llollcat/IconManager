using System.Net;
using System.Text;
using IconManager.BundledIcons;
using IconManager.Core.Models;
using Microsoft.Win32;

namespace IconManager.Tests;

/// <summary>Временная папка под %TEMP%\IconManagerTests\&lt;guid&gt; с корректной очисткой атрибутов ReadOnly/Hidden/System.</summary>
public sealed class TempDirectory : IDisposable
{
    public string Root { get; }

    public TempDirectory()
    {
        Root = Path.Combine(Path.GetTempPath(), "IconManagerTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Combine(params string[] parts) =>
        Path.Combine(new[] { Root }.Concat(parts).ToArray());

    public string CreateDirectory(params string[] parts)
    {
        var path = Combine(parts);
        Directory.CreateDirectory(path);
        return path;
    }

    public string CreateFile(string relativePath, string content)
    {
        var parts = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var path = Combine(parts);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    public void Dispose() => DeleteTree(Root);

    /// <summary>Удаляет дерево, предварительно сбросив атрибуты (папки с иконками помечаются ReadOnly).</summary>
    public static void DeleteTree(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
                catch
                {
                    // Игнорируем.
                }
            }

            var directories = Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories)
                .OrderByDescending(d => d.Length)
                .ToList();
            foreach (var dir in directories)
            {
                try
                {
                    var attributes = File.GetAttributes(dir);
                    if ((attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        File.SetAttributes(dir, FileAttributes.Directory);
                    }
                }
                catch
                {
                    // Игнорируем.
                }
            }

            try
            {
                File.SetAttributes(path, FileAttributes.Directory);
            }
            catch
            {
                // Игнорируем.
            }

            Directory.Delete(path, recursive: true);

            var parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
            {
                Directory.Delete(parent);
            }
        }
        catch
        {
            // Уборка не должна ронять тесты.
        }
    }
}

/// <summary>Изолированный тестовый ключ реестра HKCU\Software\IconManagerTests\&lt;guid&gt;.</summary>
public sealed class TestRegistryKey : IDisposable
{
    private const string ParentPath = @"Software\IconManagerTests";

    public string RelativePath { get; }

    public TestRegistryKey()
    {
        RelativePath = $@"{ParentPath}\{Guid.NewGuid():N}";
    }

    public string VerbKeyPath => RelativePath + @"\verb";

    public string ShortcutVerbKeyPath => RelativePath + @"\verb-lnk";

    public void Dispose()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(RelativePath, throwOnMissingSubKey: false);
            using var parent = Registry.CurrentUser.OpenSubKey(ParentPath, writable: false);
            if (parent is not null && parent.SubKeyCount == 0 && parent.ValueCount == 0)
            {
                Registry.CurrentUser.DeleteSubKey(ParentPath, throwOnMissingSubKey: false);
            }
        }
        catch
        {
            // Уборка не должна ронять тесты.
        }
    }
}

/// <summary>HTTP-заглушка для тестов SimpleIconsProvider.</summary>
public sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
    private readonly List<string> _requests = new();

    public FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

    public IReadOnlyList<string> Requests
    {
        get
        {
            lock (_requests)
            {
                return _requests.ToList();
            }
        }
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_requests)
        {
            _requests.Add(request.RequestUri?.ToString() ?? string.Empty);
        }

        return Task.FromResult(_handler(request));
    }

    public static HttpResponseMessage Text(string body, HttpStatusCode status = HttpStatusCode.OK, string mediaType = "application/json") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
}

/// <summary>Синхронный IProgress для проверки отчётов о прогрессе в тестах.</summary>
public sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}

/// <summary>Небольшой детерминированный каталог для тестов подбора и поиска.</summary>
public static class TestCatalog
{
    private static readonly (string Slug, string Title, string Hex)[] SimpleIconsSubset =
    [
        ("github", "GitHub", "181717"),
        ("telegram", "Telegram", "26A5E4"),
        ("gitlab", "GitLab", "FC6D26"),
        ("vk", "VK", "0077FF"),
        ("youtube", "YouTube", "FF0000"),
        ("instagram", "Instagram", "E4405F"),
        ("whatsapp", "WhatsApp", "25D366"),
        ("spotify", "Spotify", "1DB954"),
        ("figma", "Figma", "F24E1E"),
        ("steam", "Steam", "1B2838"),
        ("notion", "Notion", "000000"),
        ("obsidian", "Obsidian", "7C3AED"),
        ("blender", "Blender", "E87D0D"),
        ("unity", "Unity", "000000"),
        ("unrealengine", "Unreal Engine", "0E1128"),
        ("dotnet", ".NET", "512BD4"),
        ("git", "Git", "F05032"),
        ("docker", "Docker", "2496ED"),
        ("python", "Python", "3776AB"),
        ("javascript", "JavaScript", "F7DF1E"),
        ("typescript", "TypeScript", "3178C6"),
        ("react", "React", "61DAFB"),
        ("nodedotjs", "Node.js", "5FA04E"),
        ("gmail", "Gmail", "EA4335"),
        ("googledrive", "Google Drive", "4285F4"),
        ("dropbox", "Dropbox", "0061FF"),
        ("android", "Android", "34A853"),
        ("linux", "Linux", "FCC624"),
        ("apple", "Apple", "000000"),
        ("jetbrains", "JetBrains", "000000"),
        ("intellijidea", "IntelliJ IDEA", "000000"),
        ("pycharm", "PyCharm", "21D789"),
        ("webstorm", "WebStorm", "07C3F2"),
        ("gimp", "GIMP", "5C5543"),
        ("inkscape", "Inkscape", "000000"),
        ("krita", "Krita", "3BABFF"),
        ("davinciresolve", "DaVinci Resolve", "233A51"),
        ("trello", "Trello", "0052CC"),
        ("jira", "Jira", "0052CC"),
        ("slack", "Slack", "4A154B"),
        ("zoom", "Zoom", "0B5CFF"),
        ("miro", "Miro", "FFF000"),
        ("evernote", "Evernote", "00B050"),
        ("todoist", "Todoist", "E44332"),
        ("1password", "1Password", "3B66BC"),
        ("twitch", "Twitch", "9146FF"),
        ("netflix", "Netflix", "E50914"),
        ("soundcloud", "SoundCloud", "FF5500"),
        ("kodi", "Kodi", "17B2E7"),
        ("rust", "Rust", "000000"),
        ("kubernetes", "Kubernetes", "326CE5"),
        ("django", "Django", "092E20"),
        ("go", "Go", "00ADD8"),
        ("nginx", "Nginx", "009639"),
        ("redis", "Redis", "DC382D"),
        ("postgresql", "PostgreSQL", "4169E1"),
    ];

    public static CatalogIcon SimpleIcon(string slug, string title, string hex) => new()
    {
        Source = IconSources.SimpleIcons,
        Slug = slug,
        Title = title,
        Hex = hex,
    };

    /// <summary>Встроенные иконки + подмножество Simple Icons (в том числе отсутствующие в индексе бренды для проверки запасных иконок).</summary>
    public static IReadOnlyList<CatalogIcon> Create(bool includeSimpleIcons = true)
    {
        var icons = new List<CatalogIcon>(BundledIconsCatalog.Icons);
        if (includeSimpleIcons)
        {
            foreach (var (slug, title, hex) in SimpleIconsSubset)
            {
                icons.Add(SimpleIcon(slug, title, hex));
            }
        }

        return icons;
    }
}
