using CodeForge.Core;

namespace CodeForge.Core.Tests;

public class DiagnosticParserTests
{
    [Fact]
    public void ReadsMSBuildErrorsWithWindowsPaths()
    {
        var output = """
            C:\Users\me\Shop\Program.vb(12,9): error BC30451: 'totl' is not declared. It may be inaccessible due to its protection level. [C:\Users\me\Shop\Shop.vbproj]
            C:\Users\me\Shop\Form1.cs(3,1): warning CS8019: Unnecessary using directive. [C:\Users\me\Shop\Shop.csproj]
            Build FAILED.
            """;
        var list = DiagnosticParser.Parse(output);
        Assert.Equal(2, list.Count);
        Assert.Equal(Severity.Error, list[0].Severity);
        Assert.Equal(@"C:\Users\me\Shop\Program.vb", list[0].File);
        Assert.Equal(12, list[0].Line);
        Assert.Equal(9, list[0].Column);
        Assert.Equal("BC30451", list[0].Code);
        Assert.StartsWith("'totl' is not declared", list[0].Message);
        Assert.Equal(Severity.Warning, list[1].Severity);
    }

    /// <summary>Output from the QA campaign's L1 runs: PHP, sqlite3 and F# errors used to leave the Error List empty or cut short.</summary>
    [Fact]
    public void ReadsPhpLuaSqliteAndFSharpErrors()
    {
        var php = DiagnosticParser.Parse("""
            PHP Parse error:  syntax error, unexpected token ";" in C:\qa\php\report.php on line 2

            Parse error: syntax error, unexpected token ";" in C:\qa\php\report.php on line 2
            PHP Warning:  Undefined variable $total in C:\qa\php\report.php on line 7
            """);
        Assert.Equal(2, php.Count);
        Assert.Equal((Severity.Error, "syntax error, unexpected token \";\"", @"C:\qa\php\report.php", 2), (php[0].Severity, php[0].Message, php[0].File, php[0].Line));
        Assert.Equal((Severity.Warning, 7), (php[1].Severity, php[1].Line));

        const string sqlite = "Parse error near line 3: near \"SELEC\": syntax error\n  SELEC 1;\n  ^--- error here\n";
        var sql = Assert.Single(DiagnosticParser.Parse(sqlite, @"C:\qa\report.sql"));
        Assert.Equal(("near \"SELEC\": syntax error", @"C:\qa\report.sql", 3), (sql.Message, sql.File, sql.Line));
        Assert.Empty(DiagnosticParser.Parse(sqlite));

        var fsharp = DiagnosticParser.Parse("C:\\qa\\report.fsx(1,14): error FS0001: This expression was expected to have type\n    'int'    \nbut here has type\n    'string'    \n\n[Finished]\n");
        Assert.Equal("This expression was expected to have type 'int' but here has type 'string'", Assert.Single(fsharp).Message);
        var lua = DiagnosticParser.Parse("lua: ...\\fixtures\\lua\\report.lua:2: unexpected symbol near <eof>\nlua: report.lua:5: attempt to call a nil value\n", @"C:\Users\me\fixtures\lua\report.lua");
        Assert.Equal((@"C:\Users\me\fixtures\lua\report.lua", 2, "unexpected symbol near <eof>"), (lua[0].File, lua[0].Line, lua[0].Message));
        Assert.Equal(("report.lua", 5), (lua[1].File, lua[1].Line));
        var ts = DiagnosticParser.Parse("index.ts(3,7): error TS2322: Type 'string' is not assignable to type 'number'.\nTotal: 5\n");
        Assert.Equal("Type 'string' is not assignable to type 'number'.", ts[0].Message);
    }

    /// <summary>QA campaign on Windows (0.14.17): bash's errors (Git for Windows' bash) left the Error List empty.</summary>
    [Fact]
    public void ReadsBashErrors()
    {
        var list = DiagnosticParser.Parse("""
            > bash "C:\qa\report.sh"
            C:\qa\report.sh: line 1: syntax error near unexpected token `fi'
            C:\qa\report.sh: line 1: `fi'
            C:\qa\report.sh: line 8: 45.5: arithmetic syntax error: invalid arithmetic operator (error token is ".5")
            """);
        Assert.Equal([@"C:\qa\report.sh:1 syntax error near unexpected token `fi'",
                      @"C:\qa\report.sh:8 45.5: arithmetic syntax error: invalid arithmetic operator (error token is "".5"")"],
                     list.Select(d => $"{d.File}:{d.Line} {d.Message}").ToArray());
    }

    /// <summary>QA campaign on Windows: PowerShell errors left the Error List empty (output copied from the run).</summary>
    [Fact]
    public void ReadsPowerShellErrors()
    {
        var parse = DiagnosticParser.Parse("""
            > powershell -NoProfile -ExecutionPolicy Bypass -File "C:\qa\report.ps1"
            At C:\qa\report.ps1:1 char:6
            + if ( {
            +      ~
            Missing closing '}' in statement block or type definition.
            At C:\qa\report.ps1:2 char:2
            + 
            Missing closing ')' after expression in 'if' statement.
                + CategoryInfo          : ParserError: (:) [], ParentContainsErrorRecordException
                + FullyQualifiedErrorId : MissingEndCurlyBrace

            [Finished with exit code 1 in 0.43s]
            """);
        Assert.Equal([@"C:\qa\report.ps1:1:6 Missing closing '}' in statement block or type definition.",
                      @"C:\qa\report.ps1:2:2 Missing closing ')' after expression in 'if' statement."],
                     parse.Select(d => $"{d.File}:{d.Line}:{d.Column} {d.Message}").ToArray());

        var runtime = DiagnosticParser.Parse("""
            Get-Item : Cannot find path 'C:\nope' because it does not exist.
            At C:\qa\report.ps1:3 char:1
            + Get-Item C:\nope
            + ~~~~~~~~~~~~~~~~
                + CategoryInfo          : ObjectNotFound: (C:\nope:String) [Get-Item], ItemNotFoundException
            """);
        Assert.Equal((@"Get-Item : Cannot find path 'C:\nope' because it does not exist.", 3), (runtime.Single().Message, runtime.Single().Line));

        var seven = DiagnosticParser.Parse("""
            ParserError: /qa/report.ps1:1
            Line |
               1 |  if ( {
                 |        ~
                 | Missing closing '}' in statement block or type definition.

            Get-Item: /qa/report.ps1:3
            Line |
               3 |  Get-Item /nope
                 |  ~~~~~~~~~~~~~~
                 | Cannot find path '/nope' because it does not exist.
            """);
        Assert.Equal(["/qa/report.ps1:1 Missing closing '}' in statement block or type definition.",
                      "/qa/report.ps1:3 Cannot find path '/nope' because it does not exist."],
                     seven.Select(d => $"{d.File}:{d.Line} {d.Message}").ToArray());
    }

    /// <summary>QA campaign on Windows: a Python syntax error was listed twice, from the run and from Jedi in other words.</summary>
    [Fact]
    public void ListsAProblemOnceWhenTheBuildAndTheServerBothReportIt()
    {
        var folder = Path.Combine(Path.GetTempPath(), "qa");
        var file = Path.Combine(folder, "report.py");
        var run = new[] { new Diagnostic(Severity.Error, "SyntaxError: invalid syntax", "report.py", 1) };
        var live = new[]
        {
            new Diagnostic(Severity.Error, $"SyntaxError: invalid syntax (file:///{file.Replace('\\', '/')}, line 1)", file, 1),
            new Diagnostic(Severity.Error, "Expected ';' after expression (fix available)", file, 5),
            new Diagnostic(Severity.Warning, "Unused variable 'x'", file, 9),
        };
        var runC = new[] { new Diagnostic(Severity.Error, "expected ';' after expression [-Wsomething]", file, 4) };
        var only = DiagnosticMerge.LiveOnly(run.Concat(runC), live, folder);
        Assert.Equal(["Unused variable 'x'"], only.Select(d => d.Message).ToArray());
        Assert.Equal(3, DiagnosticMerge.LiveOnly([], live, folder).Count);
    }

    [Fact]
    public void ReadsGccPythonAndNodeErrors()
    {
        var gcc = DiagnosticParser.Parse(@"C:\src\main.c:4:5: error: expected ';' before 'return'");
        Assert.Equal((@"C:\src\main.c", 4, 5), (gcc[0].File, gcc[0].Line, gcc[0].Column!.Value));

        var python = DiagnosticParser.Parse("Traceback (most recent call last):\n  File \"C:\\app\\main.py\", line 7, in <module>\n    x = 1 / 0\nZeroDivisionError: division by zero\n");
        Assert.Equal(("ZeroDivisionError: division by zero", 7), (python[0].Message, python[0].Line));

        var node = DiagnosticParser.Parse("C:\\app\\index.js:3\nthrow new Error('boom');\n^\n\nError: boom\n");
        Assert.Equal((@"C:\app\index.js", 3), (node[0].File, node[0].Line));

        Assert.Empty(DiagnosticParser.Parse("Time Elapsed 00:00:01.20\nBuild succeeded."));
    }

    [Fact]
    public void ResolvesRelativePaths()
    {
        var diagnostic = new Diagnostic(Severity.Error, "x", Path.Combine("src", "a.cs"), 1);
        Assert.Equal(Path.GetFullPath(Path.Combine("/work", "src", "a.cs")), diagnostic.FullPath("/work"));
    }
}

public class LanguageAndBuildTests
{
    [Fact]
    public void FindsLanguagesByFile()
    {
        Assert.Equal("vb", Languages.ForFile(@"C:\x\Form1.vb").Id);
        Assert.Equal("xaml", Languages.ForFile("MainWindow.xaml").Id);
        Assert.Equal("xml", Languages.ForFile("App.vbproj").Id);
        Assert.Equal("dockerfile", Languages.ForFile("Dockerfile").Id);
        Assert.Equal("makefile", Languages.ForFile("Makefile").Id);
        Assert.Equal("objc", Languages.ForFile("AppDelegate.m").Id);
        Assert.Equal("text", Languages.ForFile("README").Id);
        Assert.Equal(Languages.All.Count, Languages.All.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void ExpandsRunCommands()
    {
        var file = Path.Combine("C:", "code", "hello.c");
        var command = CommandTemplate.Expand(Languages.ById("c").RunCommand!, file, "OUT");
        Assert.Contains(file, command);
        Assert.Contains(Path.Combine("OUT", "hello") + ".exe", command);
    }

    /// <summary>What the Mac version could run and Windows couldn't (QA campaign parity check): Kotlin, SQL, a type check
    /// before TypeScript runs, Swift packages and Makefiles.</summary>
    [Fact]
    public void RunsWhatTheMacVersionRuns()
    {
        var source = Path.Combine("C:", "qa", "report.kt");   // Path.Combine: the engine's tests also run on macOS
        var jar = Path.Combine("OUT", "report") + ".jar";
        Assert.Equal($@"kotlinc ""{source}"" -include-runtime -d ""{jar}"" && java -jar ""{jar}""",
                     CommandTemplate.Expand(Languages.ById("kotlin").RunCommand!, source, "OUT"));
        Assert.Equal(@"sqlite3 -box < ""C:\qa\report.sql""", CommandTemplate.Expand(Languages.ById("sql").RunCommand!, @"C:\qa\report.sql", "OUT"));
        var typescript = CommandTemplate.Expand(Languages.ById("typescript").RunCommand!, @"C:\qa\index.ts", "OUT");
        Assert.StartsWith("npx --yes -p typescript tsc --noEmit", typescript);
        Assert.EndsWith(@"& npx --yes tsx ""C:\qa\index.ts""", typescript);   // `&`: the program runs even with a type error
        Assert.NotNull(Languages.ById("lua").InstallHint);

        var folder = Directory.CreateTempSubdirectory("cf-parity").FullName;
        try
        {
            var swift = ProjectTemplates.All.Single(t => t.Id == "swift-package");
            var created = ProjectTemplates.Create(swift, "Asset Tool", folder);
            Assert.True(File.Exists(Path.Combine(created, "Sources", "AssetTool", "main.swift")));
            Assert.Equal("Sources/AssetTool/main.swift", ProjectTemplates.MainFile(swift, "Asset Tool"));
            Assert.Contains("name: \"AssetTool\"", File.ReadAllText(Path.Combine(created, "Package.swift")));
            var plan = BuildSystem.Detect(created)!;
            Assert.Equal(("Swift package", "swift build", "swift run"), (plan.Name, plan.Build, plan.Run));
            Assert.Equal("swift test", BuildSystem.TestCommand(created));

            var make = Directory.CreateDirectory(Path.Combine(folder, "make")).FullName;
            File.WriteAllText(Path.Combine(make, "Makefile"), "CC = gcc\nall: inventory\n\ninventory: main.o\n\t$(CC) -o inventory main.o\n");
            Assert.Equal(@"make && ""inventory.exe""", BuildSystem.Detect(make)!.Run);
            File.AppendAllText(Path.Combine(make, "Makefile"), "run: inventory\n\t.\\inventory\n");
            Assert.Equal("make run", BuildSystem.Detect(make)!.Run);
            Assert.Null(BuildSystem.MakeProgram("main.o: main.c\n\tgcc -c main.c\n"));
            Assert.Equal("tool", BuildSystem.MakeProgram("FLAGS := -O2 -g\n.PHONY: all\ntool: tool.c\n"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void DetectsDotNetProjectsAndConfigurations()
    {
        var folder = Directory.CreateTempSubdirectory("cf-build").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "Shop.vbproj"), "<Project />");
            var plan = BuildSystem.Detect(folder)!;
            Assert.Equal(".NET (Shop)", plan.Name);
            Assert.Equal("dotnet run", plan.Run);
            Assert.Contains("vb", plan.Languages);
            Assert.Equal("dotnet build -c Release", BuildSystem.Detect(folder, BuildConfiguration.Release)!.Build);
            Assert.Equal("dotnet test", BuildSystem.TestCommand(folder));
            var python = Directory.CreateTempSubdirectory().FullName;
            try
            {
                File.WriteAllText(Path.Combine(python, "test_math.py"), "");
                var command = BuildSystem.TestCommand(python)!;
                Assert.Contains("python -m pytest", command);
                Assert.Contains("python -m unittest", command);
                Assert.DoesNotContain("||", command);       // failing tests would run a second time under unittest
            }
            finally { Directory.Delete(python, true); }
            var php = Directory.CreateTempSubdirectory().FullName;
            try
            {
                File.WriteAllText(Path.Combine(php, "composer.json"), "{}");
                File.WriteAllText(Path.Combine(php, "phpunit.xml"), "");
                Assert.Equal(@"vendor\bin\phpunit", BuildSystem.TestCommand(php));
                File.WriteAllText(Path.Combine(php, "artisan"), "");
                Assert.Equal("php artisan test --without-tty", BuildSystem.TestCommand(php));
            }
            finally { Directory.Delete(php, true); }

            // A solution with its project in a subfolder: run that project.
            File.Delete(Path.Combine(folder, "Shop.vbproj"));
            File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution />");
            Directory.CreateDirectory(Path.Combine(folder, "App"));
            File.WriteAllText(Path.Combine(folder, "App", "App.csproj"), "<Project />");
            Assert.Equal("dotnet run --project \"" + Path.Combine("App", "App.csproj") + "\"", BuildSystem.Detect(folder)!.Run);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void FindsTheListeningAddress()
    {
        Assert.Equal("http://localhost:5080", BuildSystem.ListeningAddress("info: Now listening on: http://[::]:5080"));
        Assert.Null(BuildSystem.ListeningAddress("Application started."));
    }
}

public class TemplateTests
{
    [Fact]
    public void MakesIdentifiersAndCommands()
    {
        Assert.Equal("MyApp2", ProjectTemplates.Identifier("My App 2"));
        Assert.Equal("_3D", ProjectTemplates.Identifier("3D"));
        var winforms = ProjectTemplates.All.First(t => t.Id == "winforms-vb");
        Assert.Equal("dotnet new winforms -lang VB -o \"My App\" -n MyApp", ProjectTemplates.CreationCommand(winforms, "My App"));
        Assert.Equal(ProjectTemplates.All.Count, ProjectTemplates.All.Select(t => t.Id).Distinct().Count());
    }

    /// <summary>QA campaign (Windows 0.14.17): New Project ▸ .NET MAUI App ended with "Failed (exit code 103)" and no reason.</summary>
    [Fact]
    public void ExplainsAMissingMauiWorkload()
    {
        var maui = ProjectTemplates.All.Single(t => t.Id == "maui");
        const string output = "No templates or subcommands found matching: 'maui'.\nDid you mean one of the following templates?\n";
        Assert.Contains("dotnet workload install maui", ProjectTemplates.CreationFailureHint(maui, output));
        Assert.Null(ProjectTemplates.CreationFailureHint(maui, "The template \"MAUI\" was created successfully."));
        Assert.Contains("dotnet new install", ProjectTemplates.CreationFailureHint(ProjectTemplates.All.Single(t => t.Id == "grpc"), output));
    }

    /// <summary>QA campaign (Windows 0.14.17): Avalonia's templates made a .NET 11 project the .NET 10 SDK couldn't build (NETSDK1045).</summary>
    [Fact]
    public void SetsANewProjectToTheInstalledSdk()
    {
        var folder = Directory.CreateTempSubdirectory("cf-sdk").FullName;
        try
        {
            var app = Path.Combine(folder, "App.csproj");
            File.WriteAllText(app, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>");
            Directory.CreateDirectory(Path.Combine(folder, "Desktop"));
            var desktop = Path.Combine(folder, "Desktop", "Desktop.csproj");
            File.WriteAllText(desktop, "<TargetFrameworks>net11.0-windows;net10.0-windows;net8.0</TargetFrameworks>");
            var current = Path.Combine(folder, "Lib.vbproj");
            File.WriteAllText(current, "<TargetFramework>net10.0</TargetFramework>");
            Assert.Equal(2, ProjectTemplates.MatchInstalledSdk(folder, ProjectTemplates.SdkMajor("10.0.405")).Count);
            Assert.Contains("<TargetFramework>net10.0</TargetFramework>", File.ReadAllText(app));
            Assert.Equal("<TargetFrameworks>net10.0-windows;net8.0</TargetFrameworks>", File.ReadAllText(desktop));
            Assert.Equal("<TargetFramework>net10.0</TargetFramework>", File.ReadAllText(current));
            Assert.Empty(ProjectTemplates.MatchInstalledSdk(folder, 0));   // dotnet --version didn't answer: leave it
            Assert.Equal(10, ProjectTemplates.SdkMajor("\r\nWelcome to .NET 10.0!\r\n---------------------\r\nSDK Version: 10.0.405\r\n\r\n10.0.405\r\n"));
            Assert.Equal(0, ProjectTemplates.SdkMajor(""));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void CreatesFileTemplates()
    {
        var location = Directory.CreateTempSubdirectory("cf-new").FullName;
        try
        {
            var folder = ProjectTemplates.Create(ProjectTemplates.All.First(t => t.Id == "node"), "Hello App", location);
            Assert.Contains("\"name\": \"HelloApp\"", File.ReadAllText(Path.Combine(folder, "package.json")));
            Assert.Throws<IOException>(() => ProjectTemplates.Create(ProjectTemplates.All.First(t => t.Id == "node"), "Hello App", location));
            // The Mac version's other languages: every file template writes its main file.
            foreach (var template in ProjectTemplates.General)
                Assert.True(File.Exists(Path.Combine(ProjectTemplates.Create(template, "T " + template.Id, location),
                                                     ProjectTemplates.MainFile(template, "T " + template.Id))), template.Id);
            Assert.Contains("name = \"t_rust\"", File.ReadAllText(Path.Combine(location, "T rust", "Cargo.toml")));
            Assert.Equal("my_app_2", ProjectTemplates.CrateName("My App 2"));
            var form = ItemTemplates.All.First(t => t.Name == "Windows Form" && t.Group == "VB.NET");
            var files = ItemTemplates.Files(form, ItemTemplates.FileName("Settings", form), "MyApp");
            Assert.Equal("Settings.vb|Settings.Designer.vb", string.Join("|", files.Select(f => f.FileName)));
            Assert.Contains("Partial Class Settings", files[1].Contents);
            Assert.Contains("\r\n", files[0].Contents);
            Assert.Equal("Page.html", ItemTemplates.FileName("Page.html", ItemTemplates.All.First(t => t.Extension == "cs")));
            Assert.Equal("app_3d", ProjectTemplates.CrateName("3D"));
        }
        finally { Directory.Delete(location, true); }
    }
}

public class UpdateTests
{
    [Fact]
    public void ComparesVersionsByNumber()
    {
        Assert.True(AppVersion.Parse("0.10.0")! > AppVersion.Parse("0.9.3")!);
        Assert.True(AppVersion.Parse("v1.2")! < AppVersion.Parse("1.2.1")!);
        Assert.Equal(AppVersion.Parse("1.0")!, AppVersion.Parse("1.0.0-beta")!);
        Assert.Null(AppVersion.Parse("next"));
    }

    [Fact]
    public void UnwrapsReleaseNotes()
    {
        var notes = "Fixes.\n\n- **Opening a project** closes\n  every tab.\n- Another\nline.\n\n```\nkeep\nthis\n```";
        Assert.Equal("Fixes.\n\n- **Opening a project** closes every tab.\n- Another line.\n\n```\nkeep\nthis\n```", ReleaseNotes.Unwrapped(notes));
    }

    [Fact]
    public void ReadsGitHubReleases()
    {
        var json = """
            {"tag_name":"v0.2.0","body":"Notes","html_url":"https://github.com/o/r/releases/tag/v0.2.0","assets":[
              {"name":"CodeForge-0.2.0-windows.zip","browser_download_url":"https://x/zip"},
              {"name":"CodeForge-0.2.0-windows.zip.sha256","browser_download_url":"https://x/sha"},
              {"name":"CodeForge-0.2.0-setup.exe","browser_download_url":"https://x/setup"},
              {"name":"CodeForge-0.2.0-setup.exe.sha256","browser_download_url":"https://x/setup-sha"}]}
            """;
        var release = ReleaseInfo.Parse(json)!;
        Assert.Equal("0.2.0", release.Version.ToString());
        Assert.Equal("https://x/zip", release.ZipUrl);
        Assert.Equal(("https://x/setup", "https://x/setup-sha"), (release.SetupUrl, release.SetupChecksumUrl));
        Assert.Null(ReleaseInfo.Parse("""{"tag_name":"v1","assets":[]}"""));
        Assert.Equal(new string('a', 64), ReleaseInfo.ChecksumValue(new string('A', 64) + "  CodeForge.zip\n"));
        Assert.Null(ReleaseInfo.ChecksumValue("oops"));
    }

    [Fact]
    public void MatchesFuzzily()
    {
        Assert.NotNull(FuzzyMatch.Score("frm1", "Form1.vb"));
        Assert.Null(FuzzyMatch.Score("xyz", "Form1.vb"));
        Assert.True(FuzzyMatch.Score("pv", "Program.vb") > FuzzyMatch.Score("pv", "MapView.cs"));
    }
}
