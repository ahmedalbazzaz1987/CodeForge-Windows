using System.Text.RegularExpressions;

namespace CodeForge.Core;

/// <summary>Visual Studio's solution configurations.</summary>
public enum BuildConfiguration { Debug, Release }

/// <summary>How to build, run and test a project folder.</summary>
/// <param name="Languages">Files in these languages belong to the project: Start runs the project for them, and the file itself otherwise.</param>
public sealed record BuildPlan(string Name, string Build, string? Clean, string Folder, string? Run, string[] Languages);

public static partial class BuildSystem
{
    private static readonly string[] DotNetProjectExtensions = [".csproj", ".vbproj", ".fsproj"];

    /// <summary>Recognizes the project in a folder from the files at its top level.</summary>
    public static BuildPlan? Detect(string folder, BuildConfiguration configuration = BuildConfiguration.Debug)
    {
        if (!Directory.Exists(folder)) return null;
        var names = Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>().Order(StringComparer.OrdinalIgnoreCase).ToList();
        var config = configuration == BuildConfiguration.Release ? " -c Release" : "";

        var project = names.FirstOrDefault(n => DotNetProjectExtensions.Any(e => n.EndsWith(e, StringComparison.OrdinalIgnoreCase)));
        var solution = names.FirstOrDefault(n => n.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase));
        if (project != null || solution != null)
        {
            // `dotnet run` needs a project; with only a solution here, run the first project in a subfolder.
            var runTarget = project == null && FirstProject(folder) is { } sub ? " --project " + CommandTemplate.Quote(sub) : "";
            var name = Path.GetFileNameWithoutExtension(project ?? solution)!;
            var text = project != null ? File.ReadAllText(Path.Combine(folder, project)) : "";
            var build = "dotnet build" + config;
            var run = "dotnet run" + config + runTarget;
            // A test project has no program to run: `dotnet run` would do nothing and say nothing.
            if (IsTestProject(text)) run = "dotnet test" + config;
            // .NET MAUI targets several platforms; on Windows, Start runs the Windows one (the others need Android or a Mac).
            if (text.Contains("<UseMaui>true</UseMaui>") && WindowsTarget().Match(text) is { Success: true } target)
            {
                build = $"dotnet build -f {target.Value}" + config;
                run = $"dotnet run -f {target.Value}" + config;
            }
            return new BuildPlan($".NET ({name})", build, "dotnet clean", folder, run,
                                 ["csharp", "vb", "fsharp", "razor", "xaml", "html", "css", "javascript", "json", "xml"]);
        }
        // Laravel (it has a package.json too, for its front-end assets): Start serves the site, as Visual Studio runs a web project.
        if (names.Contains("artisan") && names.Contains("composer.json"))
            return new BuildPlan("Laravel", "composer install", null, folder, "php artisan serve", ["php", "html", "css", "javascript"]);
        if (names.Contains("package.json"))
        {
            var manifest = File.ReadAllText(Path.Combine(folder, "package.json"));
            bool hasBuild = manifest.Contains("\"build\""), hasStart = manifest.Contains("\"start\"");
            if (hasBuild || hasStart)
                // Install first, like dotnet build restores: a project just cloned or unzipped has no node_modules yet.
                return new BuildPlan("npm", hasBuild ? "npm install && npm run build" : "npm install", null, folder, hasStart ? "npm start" : null,
                                     ["javascript", "typescript", "json", "html", "css"]);
        }
        if (names.Contains("Package.swift"))
            return new BuildPlan("Swift package", "swift build" + (configuration == BuildConfiguration.Release ? " -c release" : ""), "swift package clean",
                                 folder, "swift run" + (configuration == BuildConfiguration.Release ? " -c release" : ""), ["swift"]);
        if (names.Contains("Cargo.toml"))
            return new BuildPlan("Cargo", "cargo build" + (configuration == BuildConfiguration.Release ? " --release" : ""), "cargo clean", folder,
                                 "cargo run" + (configuration == BuildConfiguration.Release ? " --release" : ""), ["rust"]);
        if (names.Contains("go.mod"))
            return new BuildPlan("Go module", "go build ./...", "go clean", folder, "go run .", ["go"]);
        if (names.Contains("CMakeLists.txt"))
            return new BuildPlan("CMake", $"cmake -S . -B build && cmake --build build --config {configuration}", "rmdir /s /q build", folder, null, ["c", "cpp"]);
        if (names.Contains("Makefile") || names.Contains("makefile"))
        {
            // Start runs the program the Makefile builds, as Visual Studio starts the project: the open file alone
            // wouldn't link when the program has more than one source file.
            var makefile = File.ReadAllText(Path.Combine(folder, names.Contains("Makefile") ? "Makefile" : "makefile"));
            var run = MakeRunTarget().IsMatch(makefile) ? "make run"
                    : MakeProgram(makefile) is { } program ? "make && " + CommandTemplate.Quote(program.EndsWith(".exe") ? program : program + ".exe") : null;
            return new BuildPlan("Make", "make", "make clean", folder, run, ["c", "cpp", "makefile"]);
        }
        if (names.Contains("tsconfig.json"))
            // -p typescript: without it, npx fetches the unrelated "tsc" package when TypeScript isn't installed here.
            return new BuildPlan("TypeScript", "npx --yes -p typescript tsc", null, folder, null, ["typescript"]);
        return null;
    }

    /// <summary>
    /// The program a Makefile builds: its first rule's target, or the first prerequisite of <c>all</c>. Null when that
    /// is an object file, a library or a task like clean. (gcc on Windows adds .exe to a name without an extension.)
    /// </summary>
    public static string? MakeProgram(string makefile)
    {
        foreach (var line in makefile.Split('\n'))
        {
            if (line.Length == 0 || line[0] is ' ' or '\t' or '#' || line.IndexOf(':') is var colon && colon < 0) continue;
            string head = line[..colon], rest = line[(colon + 1)..];
            // `NAME := value` and `NAME = a:b` are variables, not rules.
            if (head.Contains('=') || rest.StartsWith('=')) continue;
            var name = head.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (name == null || name.StartsWith('.') || name.Contains('%')) continue;
            if (name == "all")
            {
                name = rest.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                if (name == null) return null;
            }
            var notAProgram = new[] { ".o", ".obj", ".a", ".lib", ".dll", ".so" }.Any(name.EndsWith) || name.Contains('$')
                              || name is "clean" or "install" or "test" or "run" or "check";
            return notAProgram ? null : name.Trim();
        }
        return null;
    }

    [GeneratedRegex(@"(?m)^run[ \t]*:")]
    private static partial Regex MakeRunTarget();

    public static bool IsTestProject(string project) =>
        new[] { "Microsoft.NET.Test.Sdk", "<IsTestProject>true", "MSTest.Sdk", "MSTest" }.Any(project.Contains);

    /// <summary>
    /// The name of the class library in this folder, if the project there is one. It can be built but not started:
    /// without an OutputType of Exe or WinExe, these SDKs build a library.
    /// </summary>
    public static string? LibraryProject(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        var file = Directory.GetFiles(folder).Order(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(f => DotNetProjectExtensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)));
        if (file == null) return null;
        var text = File.ReadAllText(file);
        var plainSdk = text.Contains("Sdk=\"Microsoft.NET.Sdk\"") || text.Contains("Sdk=\"Microsoft.NET.Sdk.Razor\"");
        var makesProgram = text.Contains("Exe</OutputType>") || text.Contains("<UseMaui>true") || IsTestProject(text);
        return plainSdk && !makesProgram ? Path.GetFileNameWithoutExtension(file) : null;
    }

    /// <summary>The command that runs a project's tests (Test ▸ Run All Tests), if the project type has one.</summary>
    public static string? TestCommand(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        var names = Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>().ToList();
        if (names.Any(n => n.EndsWith(".sln") || n.EndsWith(".slnx") || DotNetProjectExtensions.Any(n.EndsWith))) return "dotnet test";
        if (names.Contains("Package.swift")) return "swift test";
        if (names.Contains("Cargo.toml")) return "cargo test";
        if (names.Contains("go.mod")) return "go test ./...";
        if (names.Contains("package.json") && File.ReadAllText(Path.Combine(folder, "package.json")).Contains("\"test\"")) return "npm test";
        // Laravel runs PHPUnit through artisan; other PHP projects through Composer's phpunit.
        if (names.Contains("artisan") && names.Contains("composer.json")) return "php artisan test --without-tty";
        if (names.Contains("phpunit.xml") || names.Contains("phpunit.xml.dist")) return @"vendor\bin\phpunit";
        // Perl: test scripts (.t) in t\, run with prove; -l finds the project's own modules in lib\.
        if (Directory.Exists(Path.Combine(folder, "t")) && Directory.GetFiles(Path.Combine(folder, "t"), "*.t").Length > 0) return "prove -lv t";
        if (Directory.Exists(Path.Combine(folder, "tests")) || names.Any(n => n.StartsWith("test_") && n.EndsWith(".py")))
            // pytest when it's installed, otherwise unittest, which comes with Python. (cmd checks the import's exit
            // code with "if errorlevel"; "pytest || unittest" would run failing tests a second time.)
            return "python -c \"import pytest\" 2>nul & if errorlevel 1 (python -m unittest discover -v) else (python -m pytest)";
        return null;
    }

    /// <summary>The first .NET project file in a subfolder (relative path), for a solution folder.</summary>
    public static string? FirstProject(string folder)
    {
        foreach (var sub in Directory.GetDirectories(folder).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (Path.GetFileName(sub).StartsWith('.')) continue;
            var file = Directory.GetFiles(sub).Order(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(f => DotNetProjectExtensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)));
            if (file != null) return Path.GetRelativePath(folder, file);
        }
        return null;
    }

    /// <summary>ASP.NET apps print the address they listen on; Start opens it in the browser once.</summary>
    public static string? ListeningAddress(string output)
    {
        var match = ListeningRegex().Match(output);
        if (!match.Success) return null;
        var address = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        return address.Replace("[::]", "localhost").Replace("0.0.0.0", "localhost").Replace("+", "localhost").Replace("*", "localhost");
    }

    [GeneratedRegex(@"net\d+\.\d+-windows[\d.]+")]
    private static partial Regex WindowsTarget();

    /// <summary>ASP.NET's "Now listening on: http://…" and Laravel's "Server running on [http://…]".</summary>
    [GeneratedRegex(@"Now listening on: (https?://\S+)|Server running on \[(https?://[^\s\]]+)\]")]
    private static partial Regex ListeningRegex();
}
