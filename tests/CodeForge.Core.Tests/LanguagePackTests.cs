using CodeForge.Core;
using Xunit;

namespace CodeForge.Core.Tests;

public class LanguagePackTests
{
    private const string Sample = """
        {
          "id": "ar", "name": "العربية", "version": "1.0.0", "minKryndev": "0.12.0",
          "keywords": { "*:void": "الدالة لا تُرجع أي قيمة." },
          "errors": { "csharp.CS1002": "أضف فاصلة منقوطة ; في آخر السطر." },
          "functions": { "python:print": "يكتب القيم في نافذة الإخراج." },
          "labels": { "snippet-hint": "قالب جاهز: اضغط Tab." }
        }
        """;

    [Fact]
    public void ReadsAPack()
    {
        var pack = LanguagePack.Parse(Sample);
        Assert.Equal("ar", pack.Id);
        Assert.Equal("1.0.0", pack.Version);
        Assert.Equal("الدالة لا تُرجع أي قيمة.", pack.Text(PackSection.Keywords, "*:void"));
        Assert.Null(pack.Text(PackSection.Keywords, "*:int"));
    }

    [Fact]
    public void FallsBackToEnglishAndShowsBoth()
    {
        var pack = LanguagePack.Parse(Sample);
        Assert.Equal("الدالة لا تُرجع أي قيمة.", pack.Localize(PackSection.Keywords, "*:void", "No value back.", ExplanationLanguage.Pack));
        Assert.Equal("No value back.", pack.Localize(PackSection.Keywords, "*:void", "No value back.", ExplanationLanguage.English));
        Assert.Equal("الدالة لا تُرجع أي قيمة.\n\nNo value back.", pack.Localize(PackSection.Keywords, "*:void", "No value back.", ExplanationLanguage.Both));
        // A missing id shows the English, in every mode.
        Assert.Equal("A whole number.", pack.Localize(PackSection.Keywords, "*:int", "A whole number.", ExplanationLanguage.Both));
    }

    [Fact]
    public void RejectsDamagedPacks()
    {
        Assert.Throws<FormatException>(() => LanguagePack.Parse("{ not json"));
        Assert.Throws<FormatException>(() => LanguagePack.Parse("""{ "name": "x", "version": "1" }"""));
        Assert.Throws<FormatException>(() => LanguagePack.Parse("""{ "id": "ar", "name": "x", "version": "1", "keywords": [] }"""));
    }

    [Fact]
    public void LoadsFromAFolderOnlyWhenUsable()
    {
        var settings = Path.Combine(Path.GetTempPath(), "CFT_pack_" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = LanguagePack.FolderFor(settings, "ar");
            Assert.Null(LanguagePack.Load(folder, "0.12.0", out var missing));
            Assert.NotNull(missing);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, LanguagePack.FileName), Sample);
            Assert.NotNull(LanguagePack.Load(folder, "0.12.0", out _));
            Assert.Null(LanguagePack.Load(folder, "0.11.0", out var tooOld));
            Assert.Contains("0.12.0", tooOld);
            Assert.Equal([folder], LanguagePack.InstalledFolders(settings));
            File.WriteAllText(Path.Combine(folder, LanguagePack.FileName), "{ damaged");
            Assert.Null(LanguagePack.Load(folder, "0.12.0", out var damaged));
            Assert.NotNull(damaged);
        }
        finally
        {
            if (Directory.Exists(settings)) Directory.Delete(settings, recursive: true);
        }
    }

    [Fact]
    public void EveryTextHasAUniqueId()
    {
        foreach (var ids in new[]
                 {
                     KeywordGuide.All.Select(e => e.Id), ErrorExplanations.All.Select(e => e.Id),
                     BuiltInFunctions.AllExplanations.Select(e => e.Id), LearnerLabels.All.Select(e => e.Id),
                 })
        {
            var list = ids.ToList();
            Assert.Equal(list.Count, list.Distinct().Count());
        }
        Assert.Contains(KeywordGuide.All, e => e.Id == "*:void");
        Assert.Contains(KeywordGuide.All, e => e.Id == "csharp:var");
        Assert.Contains(ErrorExplanations.All, e => e.Id == "csharp.CS1002");
        Assert.Contains(BuiltInFunctions.AllExplanations, e => e.Id == "python:print");
    }

    [Fact]
    public void FindsArabicText()
    {
        Assert.True(Explanations.HasArabic("void: الدالة لا تُرجع قيمة"));
        Assert.False(Explanations.HasArabic("void: no value back"));
    }
}

public class ArabicPackTests
{
    /// <summary>The Arabic pack in languagepacks/ar, found by walking up from the test's folder.</summary>
    private static string PackFile()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "languagepacks", "ar", LanguagePack.FileName);
            if (File.Exists(file)) return file;
        }
        throw new FileNotFoundException("languagepacks/ar/pack.json");
    }

    [Fact]
    public void TranslatesEveryText()
    {
        var pack = LanguagePack.Parse(File.ReadAllText(PackFile()));
        Assert.Equal("ar", pack.Id);
        foreach (var (section, texts) in new (PackSection, IEnumerable<(string Id, string English)>)[]
                 {
                     (PackSection.Keywords, KeywordGuide.All), (PackSection.Errors, ErrorExplanations.All),
                     (PackSection.Functions, BuiltInFunctions.AllExplanations), (PackSection.Labels, LearnerLabels.All),
                 })
            foreach (var (id, _) in texts)
                Assert.True(pack.Text(section, id) is { } text && Explanations.HasArabic(text), $"{section} {id} has no Arabic");
    }

    [Fact]
    public void ShowsArabicOnlyWhileInstalled()
    {
        try
        {
            Explanations.Pack = LanguagePack.Parse(File.ReadAllText(PackFile()));
            Explanations.Language = ExplanationLanguage.Pack;
            Assert.Contains("فاصلة منقوطة", ErrorExplanations.Explain("; expected", "CS1002", "csharp"));
            Assert.True(Explanations.HasArabic(KeywordGuide.Explain("void", "csharp")!));
        }
        finally
        {
            Explanations.Pack = null;
            Explanations.Language = ExplanationLanguage.English;
        }
        Assert.False(Explanations.HasArabic(KeywordGuide.Explain("void", "csharp")!));
    }
}

public class LanguagePackInstallTests
{
    [Fact]
    public void InstallsChecksAndRemoves()
    {
        var root = Path.Combine(Path.GetTempPath(), "CFT_packinstall_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var json = """{ "id": "ar", "name": "العربية", "version": "1.0.0", "minKryndev": "0.12.0", "keywords": { "*:void": "لا قيمة" } }""";
            var zip = Path.Combine(root, "Kryndev-ArabicPack-1.0.0.zip");
            using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("ar/pack.json").Open()))
                writer.Write(json);
            var settings = Path.Combine(root, "settings");
            Assert.Throws<InvalidDataException>(() => LanguagePack.Install(zip, settings, "0.11.0"));
            Assert.False(Directory.Exists(LanguagePack.FolderFor(settings, "ar")));
            var pack = LanguagePack.Install(zip, settings, "0.12.0");
            Assert.Equal("ar", pack.Id);
            Assert.NotNull(LanguagePack.Load(LanguagePack.FolderFor(settings, "ar"), "0.12.0", out _));
            var damaged = Path.Combine(root, "pack.json");
            File.WriteAllText(damaged, "{ nope");
            Assert.Throws<InvalidDataException>(() => LanguagePack.Install(damaged, settings, "0.12.0"));
            // The damaged file didn't replace the working pack.
            Assert.NotNull(LanguagePack.Load(LanguagePack.FolderFor(settings, "ar"), "0.12.0", out _));
            LanguagePack.Remove(settings, "ar");
            Assert.Empty(LanguagePack.InstalledFolders(settings));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void FindsPacksInARelease()
    {
        var json = """
            { "tag_name": "v0.12.0", "assets": [
              { "name": "Kryndev-0.12.0-windows.zip", "browser_download_url": "https://x/w.zip" },
              { "name": "Kryndev-ArabicPack-1.0.0.zip", "browser_download_url": "https://x/a.zip" },
              { "name": "Kryndev-ArabicPack-1.0.0.zip.sha256", "browser_download_url": "https://x/a.sha" },
              { "name": "Kryndev-FrenchPack-1.0.0.zip", "browser_download_url": "https://x/f.zip" } ] }
            """;
        var packs = PackDownload.InRelease(json);
        Assert.Single(packs);
        Assert.Equal("Arabic", packs[0].Name);
        Assert.Equal("1.0.0", packs[0].Version.ToString());
        Assert.Equal("https://x/a.sha", packs[0].ChecksumUrl);
        // The app's own updater still finds only its zip.
        Assert.Equal("https://x/w.zip", ReleaseInfo.Parse(json.Replace("\"v0.12.0\"", "\"v0.12.0\"").Replace("]", ", { \"name\": \"Kryndev-0.12.0-windows.zip.sha256\", \"browser_download_url\": \"https://x/w.sha\" } ]"))!.ZipUrl);
    }
}

public class SignatureDocumentationTests
{
    [Fact]
    public void TidiesBlankDocumentation()
    {
        Assert.Equal("", ParameterInfo.Tidy("\n\n  \n\t\n"));
        Assert.Equal("Writes text.\n\nReturns a count.", ParameterInfo.Tidy("\r\n Writes text.\r\n\r\n\r\n  \r\nReturns a count.\n\n"));
    }
}

public class ItemTemplateChoiceTests
{
    [Fact]
    public void TheTypedExtensionPicksTheTemplate()
    {
        var vbClass = ItemTemplates.All.First(t => t.Group == "VB.NET" && t.Name == "Class");
        var chosen = ItemTemplates.Matching(vbClass, "Shop.cs");
        Assert.Equal("C#", chosen.Group);
        Assert.Equal("Class", chosen.Name);
        Assert.Equal(vbClass, ItemTemplates.Matching(vbClass, "Shop.vb"));
        Assert.Equal("Markdown File", ItemTemplates.Matching(vbClass, "notes.md").Name);
        Assert.Equal(vbClass, ItemTemplates.Matching(vbClass, "data.xyz"));
    }

    [Fact]
    public void OpensOnTheProjectsKindOfFile()
    {
        Assert.Equal("ASP.NET", ItemTemplates.PreferredGroup(".cshtml", ["Shop.csproj"]));
        Assert.Equal("C#", ItemTemplates.PreferredGroup(null, ["Program.cs", "Shop.csproj"]));
        Assert.Equal("VB.NET", ItemTemplates.PreferredGroup("", ["App.vbproj"]));
        Assert.Null(ItemTemplates.PreferredGroup(".txt", ["notes.txt"]));
    }

    [Fact]
    public void RazorPagesComeWithTheirPageModelInTheFoldersNamespace()
    {
        Assert.Equal("Shop.Pages.AdminArea", ItemTemplates.Namespace("Shop", "Pages\\Admin Area"));
        Assert.Equal("Shop", ItemTemplates.Namespace("Shop", "."));
        var page = ItemTemplates.All.First(t => t.Name == "Razor Page");
        var files = ItemTemplates.Files(page, "Product.cshtml", "Shop.Pages");
        Assert.Equal(["Product.cshtml", "Product.cshtml.cs"], files.Select(f => f.FileName).ToList());
        Assert.StartsWith("@page\r\n@model ProductModel", files[0].Contents);
        Assert.Contains("namespace Shop.Pages;", files[1].Contents);
        Assert.Contains("public class ProductModel : PageModel", files[1].Contents);
        Assert.Single(ItemTemplates.Files(ItemTemplates.All.First(t => t.Name == "Razor View (partial)"), "_Card.cshtml", "Shop.Pages"));
    }
}

public class JavaScriptBuildTests
{
    [Fact]
    public void NodeBuildsInstallFirstAndUseTheRealTypeScript()
    {
        var folder = Path.Combine(Path.GetTempPath(), "CFT_npm_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "tsconfig.json"), "{}");
            // npx tsc without -p typescript downloads the unrelated "tsc" package when TypeScript isn't installed.
            Assert.Equal("npx --yes -p typescript tsc", BuildSystem.Detect(folder)!.Build);
            File.WriteAllText(Path.Combine(folder, "package.json"), """{ "scripts": { "build": "tsc", "start": "node dist/index.js" } }""");
            Assert.Equal("npm install && npm run build", BuildSystem.Detect(folder)!.Build);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

public class ExternalChangeTests
{
    /// <summary>A file changed outside the editor reloads in a tab with no edits; with edits, the user is asked.</summary>
    [Fact]
    public void ReloadsCleanTabsAndAsksAboutEditedOnes()
    {
        Assert.Equal(ExternalChange.None, ExternalChanges.Action("a", "a", "a b"));
        Assert.Equal(ExternalChange.Reload, ExternalChanges.Action("new", "old", "old"));
        Assert.Equal(ExternalChange.Adopt, ExternalChanges.Action("mine", "old", "mine"));
        Assert.Equal(ExternalChange.Ask, ExternalChanges.Action("theirs", "old", "mine"));
    }
}

public class LaravelTests
{
    /// <summary>Start in a Laravel project serves the site and opens it, instead of running a routes file with php.</summary>
    [Fact]
    public void LaravelServesTheSite()
    {
        var folder = Path.Combine(Path.GetTempPath(), "CFT_laravel_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var name in new[] { "artisan", "composer.json", "package.json" }) File.WriteAllText(Path.Combine(folder, name), """{ "scripts": { "build": "vite build" } }""");
            var plan = BuildSystem.Detect(folder)!;
            Assert.Equal("php artisan serve", plan.Run);
            Assert.Equal("composer install", plan.Build);
            Assert.Equal("http://127.0.0.1:8000", BuildSystem.ListeningAddress("   INFO  Server running on [http://127.0.0.1:8000]."));
            Assert.Equal("http://localhost:5000", BuildSystem.ListeningAddress("Now listening on: http://localhost:5000"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

public class MySqlEncodingTests
{
    /// <summary>Arabic and emoji came back from MySQL as "????" when the client followed the console code page.</summary>
    [Fact]
    public void MySqlAlwaysTalksUtf8()
    {
        var command = DatabaseClient.Command(new DataConnection("1", "Local", DataConnectionKind.MySql, "localhost", Database: "shop"), "SELECT 1")!.Value;
        Assert.Contains("--default-character-set=utf8mb4", command.Arguments);
    }
}

public class ToolboxCoverageTests
{
    /// <summary>Every language you write programs in has a Toolbox; a PHP variable is not a snippet field.</summary>
    [Fact]
    public void ProgrammingLanguagesHaveToolboxItems()
    {
        foreach (var language in new[] { "php", "sql", "fsharp", "objc", "kotlin", "ruby", "perl", "shell", "lua" })
            Assert.NotEmpty(ToolboxCatalog.Groups(language));
        Assert.Equal(["PHP Snippets", "Laravel"], ToolboxCatalog.Groups("php").Select(g => g.Name));
        var foreachItem = ToolboxCatalog.Groups("php")[0].Items.First(i => i.Name == "foreach");
        Assert.Contains("as $item", foreachItem.Expanded("").Text);
    }
}
