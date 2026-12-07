using CodeForge.Core;

namespace CodeForge.Core.Tests;

/// <summary>What a project opens with, as in the Mac version's ProjectSessionTests.</summary>
public class ProjectSessionTests
{
    private static string Folder(params string[] files)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        foreach (var file in files)
        {
            var path = Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
        return root;
    }

    private static string? Main(params string[] files)
    {
        var root = Folder(files);
        try { return ProjectSession.MainFile(root)?[(root.Length + 1)..].Replace(Path.DirectorySeparatorChar, '/'); }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void MainFileForAProjectOpenedTheFirstTime()
    {
        Assert.Equal("Program.cs", Main("App.csproj", "Program.cs", "Helpers.cs"));
        Assert.Equal("app.py", Main("README.md", "requirements.txt", "app.py", "utils.py"));
        Assert.Equal("src/main.rs", Main("Cargo.toml", "src/main.rs", "src/lib.rs"));
        Assert.Equal("Sources/Tool/main.swift", Main("Package.swift", "Sources/Tool/main.swift"));
        Assert.Equal("index.html", Main("style.css", "index.html"));
        // No usual entry point: the first script at the top, not a test, and not Markdown.
        Assert.Equal("shapes.py", Main("CHANGES.md", "test_shapes.py", "shapes.py", "README.md"));
        Assert.Equal("broken.pl", Main("broken.pl", "hello.pl", "lib/Shapes.pm", "t/basic.t"));
        // Nothing to run: the README; nothing at all: nothing.
        Assert.Equal("README.md", Main("CHANGES.md", "README.md", "notes.txt"));
        Assert.Null(Main());
    }

    [Fact]
    public void RemembersEachProjectsTabs()
    {
        var root = Folder("main.pl", "lib/Shapes.pm", "notes.txt");
        try
        {
            var store = new Dictionary<string, ProjectTabs>(StringComparer.OrdinalIgnoreCase);
            // The first time: the main file.
            Opens([Path.Combine(root, "main.pl")], Path.Combine(root, "main.pl"), ProjectSession.FilesToOpen(store, root));

            var shapes = Path.Combine(root, "lib", "Shapes.pm");
            var notes = Path.Combine(root, "notes.txt");
            ProjectSession.Remember(store, root + Path.DirectorySeparatorChar, [shapes, notes], shapes, DateTime.UtcNow);
            Opens([shapes, notes], shapes, ProjectSession.FilesToOpen(store, root));

            // A file deleted since isn't reopened; the selected one gone, the last tab is selected.
            File.Delete(shapes);
            Opens([notes], notes, ProjectSession.FilesToOpen(store, root));

            // All tabs closed: the project opens with none, not its main file.
            ProjectSession.Remember(store, root, [], null, DateTime.UtcNow);
            Opens([], null, ProjectSession.FilesToOpen(store, root));

            // Only the most recently used projects are kept.
            var start = DateTime.UtcNow.AddMinutes(1);   // after the root project was used
            for (var i = 0; i < ProjectSession.Kept + 5; i++) ProjectSession.Remember(store, Path.Combine(root, "p" + i), [], null, start.AddMinutes(i));
            Assert.Equal(ProjectSession.Kept, store.Count);
            Assert.False(store.ContainsKey(ProjectSession.Key(root)));
            Assert.True(store.ContainsKey(ProjectSession.Key(Path.Combine(root, "p" + (ProjectSession.Kept + 4)))));
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Opens(string[] files, string? selected, (List<string> Files, string? Selected) opened)
    {
        Assert.Equal(files, opened.Files);
        Assert.Equal(selected, opened.Selected);
    }
}
