using CodeForge.Core;

namespace CodeForge.Core.Tests;

/// <summary>Perl, as in the Mac version's PerlTests.</summary>
public class PerlTests
{
    [Fact]
    public void FilesArePerl()
    {
        foreach (var name in new[] { "hello.pl", "Shapes.pm", "basic.t", "form.cgi", "cpanfile" })
            Assert.Equal("perl", Languages.ForFile(name).Id);
        Assert.Equal("perl \"{file}\"", Languages.ForFile("hello.pl").RunCommand);
        // $#list starts with $: the variable pattern takes it, before # could start a comment.
        // As AvalonEdit reads a rule: whitespace and # comments ignored in the pattern (an unescaped # broke all of Perl's colors).
        var variable = new System.Text.RegularExpressions.Regex(Languages.ForFile("hello.pl").VariablePattern!,
                                                               System.Text.RegularExpressions.RegexOptions.IgnorePatternWhitespace);
        Assert.Equal(["@list", "$#list", "%age", "$_"], variable.Matches("my @list; print $#list; my %age; $_").Select(m => m.Value));
    }

    [Fact]
    public void SubsAndPackagesInClassView()
    {
        var code = """
            use strict;
            use warnings;

            sub area {
                my ($r) = @_;
                return 3.14 * $r * $r;
            }

            package Shape;

            sub new {
                my ($class) = @_;
                return bless {}, $class;
            }

            sub describe { return "shape" }

            package Circle {
                sub radius { 1 }
            }
            1;
            """;
        var symbols = SymbolParser.Symbols(code, "perl");
        Assert.True(SymbolParser.Supports("perl"));
        Assert.Equal(SymbolKind.Function, symbols.First(s => s.Name == "area").Kind);
        Assert.Null(symbols.First(s => s.Name == "area").Container);
        Assert.Equal(SymbolKind.Class, symbols.First(s => s.Name == "Shape").Kind);
        Assert.Equal(SymbolKind.Constructor, symbols.First(s => s.Name == "new").Kind);
        Assert.Equal("Shape", symbols.First(s => s.Name == "describe").Container);
        Assert.Equal(SymbolKind.Class, symbols.First(s => s.Name == "Circle").Kind);
        Assert.Equal("Circle", symbols.First(s => s.Name == "radius").Container);
        Assert.DoesNotContain(symbols, s => s.Name is "strict" or "warnings");
    }

    [Fact]
    public void ErrorsAndFailedTests()
    {
        var output = """
            syntax error at hello.pl line 3, near "print"
            Execution of hello.pl aborted due to compilation errors.
            Died at C:\p\run.pl line 7.
            Use of uninitialized value $x in addition (+) at C:\p\run.pl line 4.
            not ok 2 - adds two numbers
            #   Failed test 'adds two numbers'
            #   at t/basic.t line 5.
            #          got: '5'
            #     expected: '4'
            #   Failed test at t/basic.t line 9.
            """;
        Assert.Equal(
        [
            new Diagnostic(Severity.Error, "syntax error, near \"print\"", "hello.pl", 3),
            new Diagnostic(Severity.Error, "Died", @"C:\p\run.pl", 7),
            new Diagnostic(Severity.Warning, "Use of uninitialized value $x in addition (+)", @"C:\p\run.pl", 4),
            new Diagnostic(Severity.Error, "Test failed: adds two numbers", "t/basic.t", 5),
            new Diagnostic(Severity.Error, "Test failed", "t/basic.t", 9),
        ], DiagnosticParser.Parse(output));
    }

    [Fact]
    public void RunAllTestsUsesProve()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(Path.Combine(folder, "t"));
        try
        {
            Assert.Null(BuildSystem.TestCommand(folder));   // an empty t folder isn't a test suite
            File.WriteAllText(Path.Combine(folder, "t", "basic.t"), "use Test::More;\nok(1);\ndone_testing;\n");
            Assert.Equal("prove -lv t", BuildSystem.TestCommand(folder));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void SnippetsToolboxLanguageServerAndDeclarations()
    {
        // Perl variables stay as they are: only $0 and ${1:…} are fields.
        var open = Snippets.ForLanguage("perl").First(s => s.Shortcut == "open");
        Assert.Contains("open(my $fh, '<', 'file.txt')", SnippetTemplate.PlainText(open.Body));
        Assert.Equal("sub name {\n    my ($arg) = @_;\n    \n}", SnippetTemplate.PlainText(Snippets.ForLanguage("perl").First(s => s.Shortcut == "sub").Body));
        Assert.Equal(["Perl Snippets"], ToolboxCatalog.Groups("perl").Select(g => g.Name));
        Assert.Equal("foreach my $item (@items) {\n    \n}", ToolboxCatalog.Groups("perl")[0].Items.First(i => i.Name == "foreach").Expanded("").Text);
        Assert.Equal(["perlnavigator-server"], LanguageServerSpecs.For("perl").First().NpmPackages!);
        // Go to Definition without the server finds a sub in another file (Perl Navigator doesn't).
        var module = "package Shapes;\n\nsub circle_area {\n    return 1;\n}\n1;\n";
        Assert.Equal(module.IndexOf("circle_area", StringComparison.Ordinal), BasicIntelliSense.Declaration(module, "circle_area", Languages.ForFile("Shapes.pm")));
    }
}
