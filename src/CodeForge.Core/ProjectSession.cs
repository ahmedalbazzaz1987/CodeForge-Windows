namespace CodeForge.Core;

/// <summary>The tabs a project had open when it was last left, and which one was selected.</summary>
public sealed class ProjectTabs
{
    public List<string> Files { get; set; } = [];
    public string? Selected { get; set; }
    public DateTime Time { get; set; }
}

/// <summary>
/// What a project shows when it's opened: the tabs it had last time, or the first time, its main file, as Visual Studio
/// opens a solution's Program.cs. The same as the Mac version's ProjectSession.
/// </summary>
public static class ProjectSession
{
    /// <summary>How many projects' tabs are kept: the ones used most recently.</summary>
    public const int Kept = 40;

    /// <summary>The usual entry points, in order; the first that exists is the main file.</summary>
    private static readonly string[] EntryPoints =
    [
        "Program.cs", "Program.vb", "Program.fs", "main.py", "app.py", "manage.py", "main.go", @"src\main.rs", "main.rs",
        "main.swift", @"src\index.ts", @"src\index.js", "index.ts", "index.js", "main.js", "app.js", "server.js", "index.html",
        "index.php", "main.c", "main.cpp", "Main.java", @"src\Main.java", "main.kt", "main.lua", "main.rb", "main.pl",
    ];

    /// <summary>
    /// The file to open when a project is opened for the first time: an entry point, else the first program file at the
    /// top of the folder (a script you can run, not a test), else the README. Null for an empty folder.
    /// </summary>
    public static string? MainFile(string folder)
    {
        foreach (var name in EntryPoints)
        {
            var path = Path.Combine(folder, name.Replace('\\', Path.DirectorySeparatorChar));
            if (File.Exists(path)) return path;
        }
        try
        {
            // A Swift package: Sources\<target>\main.swift.
            var sources = Path.Combine(folder, "Sources");
            if (Directory.Exists(sources))
                foreach (var target in Directory.GetDirectories(sources).Order(StringComparer.OrdinalIgnoreCase))
                    if (Path.Combine(target, "main.swift") is var main && File.Exists(main)) return main;
            var names = Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>()
                .Where(name => !name.StartsWith('.')).Order(StringComparer.OrdinalIgnoreCase).ToList();
            var program = names.FirstOrDefault(name =>
            {
                var lowered = name.ToLowerInvariant();
                if (lowered.StartsWith("test") || lowered.Contains("_test.") || lowered.Contains(".test.") || lowered.EndsWith(".t")) return false;
                var language = Languages.ForFile(name);
                return language.RunCommand != null && language.Id != "markdown";   // Markdown "runs" by opening in another app
            });
            if (program != null) return Path.Combine(folder, program);
            if (names.FirstOrDefault(name => name.StartsWith("readme", StringComparison.OrdinalIgnoreCase)) is { } readme) return Path.Combine(folder, readme);
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>The key a project's tabs are kept under: its full path, without a trailing separator.</summary>
    public static string Key(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    /// <summary>Keeps <paramref name="files"/> as the project's tabs, dropping the least recently used projects past <see cref="Kept"/>.</summary>
    public static void Remember(Dictionary<string, ProjectTabs> store, string folder, IEnumerable<string> files, string? selected, DateTime now)
    {
        store[Key(folder)] = new ProjectTabs { Files = files.ToList(), Selected = selected, Time = now };
        foreach (var old in store.OrderByDescending(entry => entry.Value.Time).Skip(Kept).Select(entry => entry.Key).ToList()) store.Remove(old);
    }

    /// <summary>What to open for a project: its remembered tabs that still exist, else its main file.</summary>
    public static (List<string> Files, string? Selected) FilesToOpen(IReadOnlyDictionary<string, ProjectTabs> store, string folder)
    {
        if (store.TryGetValue(Key(folder), out var tabs))
        {
            var files = tabs.Files.Where(file => File.Exists(file.StartsWith("design:") ? file[7..] : file)).ToList();
            return (files, tabs.Selected != null && files.Contains(tabs.Selected) ? tabs.Selected : files.LastOrDefault());
        }
        return MainFile(folder) is { } main ? ([main], main) : ([], null);
    }
}
