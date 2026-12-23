using System.Text.RegularExpressions;

namespace CodeForge.Core;

public enum Severity { Error, Warning }

/// <summary>An error or warning found in a tool's output, for the Error List.</summary>
/// <param name="File">The path as the tool printed it (absolute, or relative to the folder it ran in).</param>
/// <param name="EndLine">Where the problem ends, when a language server said (build output doesn't).</param>
public sealed record Diagnostic(Severity Severity, string Message, string File, int Line, int? Column = null, string? Code = null,
    int? EndLine = null, int? EndColumn = null)
{
    public string FullPath(string folder) =>
        Path.GetFullPath(Path.IsPathRooted(File) ? File : Path.Combine(folder, File));
}

/// <summary>
/// Reads compiler and runtime error formats from plain output: MSBuild and TypeScript (<c>file(line,col): error CODE: message</c>),
/// clang/gcc/go/javac (<c>file:line:col: error: message</c>), Rust, Python tracebacks, Node.js stack traces, and .NET
/// unhandled exceptions and failed tests (the first stack frame with a file and line), PHP (<c>Parse error: … in file.php on
/// line 2</c>), Lua (<c>lua: file.lua:2: message</c>, where a long path is cut to <c>.../end/of/path.lua</c>), sqlite3 (<c>Parse error near line 1: …</c>, which names no file: it is the file that was run) and F# messages
/// that go on over the next lines, and PowerShell (Windows PowerShell's <c>At file.ps1:3 char:5</c>, PowerShell 7's
/// <c>ParserError: file.ps1:3</c> followed by <c>| message</c>), and bash (<c>script.sh: line 3: message</c>).
/// Windows paths with drive letters (<c>C:\…</c>) are understood.
/// </summary>
public static partial class DiagnosticParser
{
    [GeneratedRegex(@"^\s*([^\s(][^(\n]*\.\w+)\((\d+),(\d+)(?:,\d+,\d+)?\):\s*(error|warning)\s*([A-Z]+\d+)?:?\s*(.+?)(?:\s+\[[^\]\n]+\])?$")]
    private static partial Regex MSBuild();

    [GeneratedRegex(@"^((?:[A-Za-z]:)?(?=[^:\n]*[./\\])[^\s:\[][^:\n]*?):(\d+):(?:(\d+):)?\s*(?:(fatal error|error|warning|note)\s*(?:\[[^\]]*\])?:)?\s*(.+)$")]
    private static partial Regex Compiler();

    [GeneratedRegex(@"^(error|warning)(?:\[\w+\])?: (.+)$")]
    private static partial Regex RustHeader();

    [GeneratedRegex(@"^\s*--> ((?:[A-Za-z]:)?[^:\n]+):(\d+):(\d+)")]
    private static partial Regex RustLocation();

    [GeneratedRegex(@"^\s*File ""([^""]+)"", line (\d+)")]
    private static partial Regex PythonFrame();

    [GeneratedRegex(@"^((?:[A-Za-z]:)?[\\/][^:\n]*\.[cm]?[jt]sx?):(\d+)$")]
    private static partial Regex NodeLocation();

    [GeneratedRegex(@"^((?:[A-Za-z_][\w.]*)?(?:Error|Exception|Warning|Interrupt|Exit)(?::.*)?)$")]
    private static partial Regex ExceptionLine();

    [GeneratedRegex(@"^Unhandled exception\. (.+)$")]
    private static partial Regex DotNetUnhandled();

    [GeneratedRegex(@"^\s*Failed (\S+) \[")]
    private static partial Regex DotNetFailedTest();

    [GeneratedRegex(@"^\s+at .+ in (.+):line (\d+)\s*$")]
    private static partial Regex DotNetFrame();

    /// <summary>Perl: "syntax error at hello.pl line 3, near …", "Died at C:\p\run.pl line 7." (and prove's "at t/a.t line 5.").</summary>
    [GeneratedRegex(@"^#?\s*(.*?)\s*\bat (\S+\.(?:pl|pm|t|cgi)) line (\d+)(.*)$")]
    private static partial Regex Perl();

    [GeneratedRegex(@"^#\s+Failed test\s*(.*?)\s*$")]
    private static partial Regex PerlFailedTest();

    [GeneratedRegex(@"^(?:PHP )?(Parse error|Fatal error|Warning|Notice|Deprecated):\s+(.+?) in (\S.*?\.php) on line (\d+)\s*$")]
    private static partial Regex Php();

    [GeneratedRegex(@"^At (.+?\.ps[md]?1):(\d+) char:(\d+)\s*$")]
    private static partial Regex PowerShellAt();

    [GeneratedRegex(@"^([A-Za-z][\w-]*): (.+?\.ps[md]?1):(\d+)\s*$")]
    private static partial Regex PowerShell7();

    [GeneratedRegex(@"^\s*(?:Line |\d+ )?\|(.*)$")]
    private static partial Regex PowerShell7Line();

    [GeneratedRegex(@"^(.+?\.(?:sh|bash|zsh|command)): line (\d+): (.+)$")]
    private static partial Regex Bash();

    [GeneratedRegex(@"^lua[\d.]*: (.+?\.lua):(\d+): (.+)$")]
    private static partial Regex Lua();

    [GeneratedRegex(@"^(?:Parse|Runtime) error near line (\d+): (.+)$")]
    private static partial Regex Sqlite();

    /// <param name="file">The file that was run, for tools that report a line but no file (sqlite3 reads it from standard input).</param>
    public static List<Diagnostic> Parse(string output, string? file = null)
    {
        var results = new List<Diagnostic>();
        var seen = new HashSet<Diagnostic>();
        void Add(Diagnostic diagnostic)
        {
            if (seen.Add(diagnostic)) results.Add(diagnostic);
        }

        (Severity Severity, string Message)? pendingRust = null;
        (string File, int Line)? pendingFrame = null;   // last Python/Node location, waiting for its exception line
        string? pendingDotNet = null;                    // a .NET exception or failed test, waiting for its first frame with a file
        var testMessageNext = false;
        string? perlTest = null;                         // prove's "Failed test 'name'", waiting for its "at file line N."
        int? fsharpMessage = null;                       // an F# error whose message goes on until a blank line
        (string File, int Line, int Column, string Before)? powerShell = null;   // Windows PowerShell: "At file:3 char:5"
        (string File, int Line, List<string> Message)? powerShell7 = null;      // PowerShell 7: "ParserError: file:3"
        var previous = "";                               // the last line with text, for Windows PowerShell's runtime errors

        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            Match match;
            if (powerShell is { } psAt)
            {
                var trimmed = line.Trim();
                // The code and its ~~~ marker come first; a parse error's message follows them, a runtime error's came before "At".
                if (trimmed.StartsWith('+') && !trimmed.StartsWith("+ CategoryInfo") && !trimmed.StartsWith("+ FullyQualifiedErrorId")) continue;
                var message = trimmed.Length > 0 && !trimmed.StartsWith('+') ? trimmed : psAt.Before;
                if (message.Length > 0) Add(new Diagnostic(Severity.Error, message, psAt.File, psAt.Line, psAt.Column));
                powerShell = null;
                if (trimmed.Length > 0 && !trimmed.StartsWith('+')) { previous = ""; continue; }
            }
            if (powerShell7 is { } ps7)
            {
                if ((match = PowerShell7Line().Match(line)).Success)
                {
                    // "   3 |  code" and "     |  ~~~~" lines show the code; "     | message" lines say what's wrong.
                    var text = match.Groups[1].Value.Trim();
                    var gutter = line[..line.IndexOf('|')].Trim();
                    if (gutter.Length == 0 && text.Length > 0 && text.Trim('~', ' ').Length > 0) ps7.Message.Add(text);
                    continue;
                }
                if (ps7.Message.Count > 0) Add(new Diagnostic(Severity.Error, string.Join(" ", ps7.Message), ps7.File, ps7.Line));
                powerShell7 = null;
            }
            if ((match = PowerShellAt().Match(line)).Success)
            {
                powerShell = (match.Groups[1].Value, int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value), previous);
                continue;
            }
            if ((match = PowerShell7().Match(line)).Success)
            {
                powerShell7 = (match.Groups[2].Value, int.Parse(match.Groups[3].Value), new List<string>());
                continue;
            }
            if (line.Trim().Length > 0) previous = line.Trim();
            if (fsharpMessage is { } index)
            {
                var more = line.Trim();
                if (more.Length == 0 || results[index].Message.Length > 300) fsharpMessage = null;
                else
                {
                    seen.Remove(results[index]);
                    results[index] = results[index] with { Message = results[index].Message + " " + more };
                    seen.Add(results[index]);
                    continue;
                }
            }
            if ((match = Bash().Match(line)).Success)
            {
                // bash repeats the line it couldn't read as "script.sh: line 1: `fi'": that's the code, not another problem.
                var said = match.Groups[3].Value;
                if (!(said.StartsWith('`') && said.EndsWith('\'')))
                    Add(new Diagnostic(Severity.Error, said, match.Groups[1].Value, int.Parse(match.Groups[2].Value)));
                continue;
            }
            if ((match = Php().Match(line)).Success)
            {
                Add(new Diagnostic(match.Groups[1].Value.EndsWith("error") ? Severity.Error : Severity.Warning, match.Groups[2].Value,
                                   match.Groups[3].Value, int.Parse(match.Groups[4].Value)));
                continue;
            }
            if ((match = Lua().Match(line)).Success)
            {
                // Lua shortens a long path to "...\rest"; the file that ran is the one that ends that way.
                var luaFile = match.Groups[1].Value;
                if (luaFile.StartsWith("...") && file != null && file.Replace('\\', '/').EndsWith(luaFile[3..].Replace('\\', '/'))) luaFile = file;
                Add(new Diagnostic(Severity.Error, match.Groups[3].Value, luaFile, int.Parse(match.Groups[2].Value)));
                continue;
            }
            if (file != null && (match = Sqlite().Match(line)).Success)
            {
                Add(new Diagnostic(Severity.Error, match.Groups[2].Value, file, int.Parse(match.Groups[1].Value)));
                continue;
            }
            if ((match = DotNetUnhandled().Match(line)).Success) { pendingDotNet = match.Groups[1].Value; continue; }
            if ((match = DotNetFailedTest().Match(line)).Success) { pendingDotNet = "Test failed: " + match.Groups[1].Value; continue; }
            if (pendingDotNet != null && line.Trim() == "Error Message:") { testMessageNext = true; continue; }
            if (testMessageNext && pendingDotNet != null && line.Trim().Length > 0)
            {
                pendingDotNet += " — " + line.Trim();
                testMessageNext = false;
                continue;
            }
            if (pendingDotNet != null && (match = DotNetFrame().Match(line)).Success)
            {
                Add(new Diagnostic(Severity.Error, pendingDotNet, match.Groups[1].Value, int.Parse(match.Groups[2].Value)));
                pendingDotNet = null;
                continue;
            }
            if ((match = PerlFailedTest().Match(line)).Success)
            {
                var name = match.Groups[1].Value.Trim('\'', '"');
                if (name.StartsWith("at ") && Perl().Match(line) is { Success: true } at)   // an unnamed test: one line
                {
                    Add(new Diagnostic(Severity.Error, "Test failed", at.Groups[2].Value, int.Parse(at.Groups[3].Value)));
                    continue;
                }
                perlTest = name.Length == 0 ? "Test failed" : "Test failed: " + name;
                continue;
            }
            if ((match = Perl().Match(line)).Success)
            {
                // "syntax error at hello.pl line 3, near "x"" → "syntax error, near "x""; a bare "at t/a.t line 5." ends a failed test.
                var said = match.Groups[1].Value;
                var rest = match.Groups[4].Value.Trim(' ', '.');
                var message = perlTest ?? said + (rest.Length == 0 ? "" : rest.StartsWith(',') ? rest : " " + rest);
                perlTest = null;
                if (message.Length > 0)
                {
                    var warning = new[] { "Use of uninitialized", "Useless use", "Name \"", "Scalar value", "Possible " }.Any(said.StartsWith);
                    Add(new Diagnostic(warning ? Severity.Warning : Severity.Error, message, match.Groups[2].Value, int.Parse(match.Groups[3].Value)));
                }
                continue;
            }
            if ((match = RustHeader().Match(line)).Success)
            {
                pendingRust = (match.Groups[1].Value == "warning" ? Severity.Warning : Severity.Error, match.Groups[2].Value);
                continue;
            }
            if (pendingRust is { } rust && (match = RustLocation().Match(line)).Success)
            {
                Add(new Diagnostic(rust.Severity, rust.Message, match.Groups[1].Value, int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value)));
                pendingRust = null;
                continue;
            }
            if ((match = PythonFrame().Match(line)).Success || (match = NodeLocation().Match(line)).Success)
            {
                pendingFrame = (match.Groups[1].Value, int.Parse(match.Groups[2].Value));
                continue;
            }
            if (pendingFrame is { } frame && (match = ExceptionLine().Match(line)).Success)
            {
                Add(new Diagnostic(Severity.Error, match.Groups[1].Value, frame.File, frame.Line));
                pendingFrame = null;
                continue;
            }
            if ((match = MSBuild().Match(line)).Success)
            {
                var count = results.Count;
                Add(new Diagnostic(match.Groups[4].Value == "warning" ? Severity.Warning : Severity.Error, match.Groups[6].Value,
                                   match.Groups[1].Value, int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value),
                                   match.Groups[5].Success ? match.Groups[5].Value : null));
                // The F# compiler breaks a message over lines ("expected to have type / 'int' / but here has type …").
                if (results.Count > count && new[] { ".fs", ".fsx", ".fsi" }.Any(match.Groups[1].Value.EndsWith)) fsharpMessage = count;
                continue;
            }
            if ((match = Compiler().Match(line)).Success)
            {
                var kind = match.Groups[4].Value;
                if (kind == "note") continue;
                Add(new Diagnostic(kind == "warning" ? Severity.Warning : Severity.Error, match.Groups[5].Value, match.Groups[1].Value,
                                   int.Parse(match.Groups[2].Value), match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : null));
            }
        }
        if (powerShell is { Before.Length: > 0 } last) Add(new Diagnostic(Severity.Error, last.Before, last.File, last.Line, last.Column));
        if (powerShell7 is { Message.Count: > 0 } last7) Add(new Diagnostic(Severity.Error, string.Join(" ", last7.Message), last7.File, last7.Line));
        return results;
    }
}

/// <summary>The same problem can come from the build and from the language server, in slightly different words.</summary>
public static partial class DiagnosticMerge
{
    /// <summary>
    /// The language server's problems that the build didn't also report, as in the Mac version. The two can disagree by
    /// a line (for a missing ';' the compiler names the line that lacks it, and clangd the line after) and in wording
    /// ("SyntaxError: invalid syntax" against Jedi's "SyntaxError: invalid syntax (file:///…/a.py, line 1)").
    /// </summary>
    public static List<Diagnostic> LiveOnly(IEnumerable<Diagnostic> run, IEnumerable<Diagnostic> live, string folder)
    {
        var fromRun = run.ToList();
        var result = new List<Diagnostic>();
        foreach (var diagnostic in live)
            if (!fromRun.Any(r => Same(r, diagnostic, 1, folder)) && !result.Any(r => Same(r, diagnostic, 0, folder))) result.Add(diagnostic);
        return result;
    }

    private static bool Same(Diagnostic a, Diagnostic b, int lines, string folder)
    {
        if (Math.Abs(a.Line - b.Line) > lines || !string.Equals(Path(a, folder), Path(b, folder), StringComparison.OrdinalIgnoreCase)) return false;
        string first = Normalized(a.Message), second = Normalized(b.Message);
        return first == second || first.Contains(second) || second.Contains(first);
    }

    private static string Path(Diagnostic diagnostic, string folder)
    {
        try { return diagnostic.FullPath(folder); } catch (Exception) { return diagnostic.File; }
    }

    /// <summary>"Expected ';' after expression (fix available)" and "expected ';' after expression [-Wfoo]" say the same thing.</summary>
    internal static string Normalized(string message) =>
        TrailingBrackets().Replace(FixAvailable().Replace(message.ToLowerInvariant(), ""), "").Trim();

    [GeneratedRegex(@"\s*\((?:fix available|fixes available)\)")]
    private static partial Regex FixAvailable();

    [GeneratedRegex(@"\s*\[[^\]]*\]\s*$")]
    private static partial Regex TrailingBrackets();
}
