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
