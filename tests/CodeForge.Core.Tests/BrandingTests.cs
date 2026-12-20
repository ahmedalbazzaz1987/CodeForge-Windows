using System.Security.Cryptography;

namespace CodeForge.Core.Tests;

/// <summary>The app's brand artwork is the Kryndev Brand Kit v1.0's own files, unchanged (src/CodeForge/Branding/README.md).</summary>
public class BrandingTests
{
    private static string App()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            for (var folder = new DirectoryInfo(start); folder != null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "src", "CodeForge", "CodeForge.csproj")))
                    return Path.Combine(folder.FullName, "src", "CodeForge");
        throw new DirectoryNotFoundException("src/CodeForge");
    }

    [Fact]
    public void BrandingIsTheKitsFiles()
    {
        var expected = new Dictionary<string, string>
        {
            ["Kryndev.ico"] = "9f42892cad54a6ab28a95015d87110a2e6a843c88816ddeb75e7bff5544435e1",
            ["Branding/kryndev-horizontal-dark.png"] = "0fe9132ac9028b82c7950004c9055c857119ecf1c28a4ba668ae7030a37c094c",
            ["Branding/kryndev-horizontal-light.png"] = "0208f9a8857ded7a449f2c08f827c0440f51378941ea06f7fba5d2b990cea0d5",
        };
        foreach (var (name, hash) in expected)
            Assert.Equal(hash, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(App(), name)))));
    }

    [Fact]
    public void ExecutableWindowAndInstallersUseTheKitsIcon()
    {
        var project = File.ReadAllText(Path.Combine(App(), "CodeForge.csproj"));
        Assert.Contains("<ApplicationIcon>Kryndev.ico</ApplicationIcon>", project);
        Assert.Contains("<AssemblyName>CodeForge</AssemblyName>", project);   // installed copies update by this name
        Assert.Contains("Icon=\"Kryndev.ico\"", File.ReadAllText(Path.Combine(App(), "MainWindow.xaml")));
        foreach (var installer in new[] { "CodeForge.iss", "ArabicPack.iss" })
            Assert.Contains(@"SetupIconFile=..\src\CodeForge\Kryndev.ico",
                            File.ReadAllText(Path.Combine(App(), "..", "..", "installer", installer)));
    }
}
