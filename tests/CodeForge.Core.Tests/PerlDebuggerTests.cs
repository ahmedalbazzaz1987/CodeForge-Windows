using CodeForge.Core;

namespace CodeForge.Core.Tests;

/// <summary>Kryndev's Perl debugger in a real session, as in the Mac version's PerlDebuggerTests. Needs perl (CI has Strawberry Perl).</summary>
public class PerlDebuggerTests
{
    [Fact]
    public void LoadsTheModuleFromKryndevsFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            var module = PerlDebugger.Install(folder);
            Assert.Equal(PerlDebugger.ModuleName, Path.GetFileName(module));
            Assert.DoesNotContain("\r", File.ReadAllText(module));
            var environment = PerlDebugger.Environment(@"C:\Users\o'neil\KryndevDB.pm");
            Assert.Equal(@"BEGIN { my $m = 'C:\\Users\\o\'neil\\KryndevDB.pm'; $m = Cygwin::win_to_posix_path($m) if defined &Cygwin::win_to_posix_path; require $m }",
                         environment["PERL5DB"]);
            var configuration = DebugTools.Perl("perl", module, Path.Combine(folder, "main.pl"), folder);
            Assert.True(configuration.UsesSocket && configuration.AdapterIsProgram && configuration.ShortPaths);
            Assert.Equal(folder, configuration.WorkingDirectory);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void StopsStepsShowsLocalsAndTakesInput()
    {
        if (NativeDebugging.Find("perl", name => ToolCheck.Find(name)) is not { } perl) return;
        var folder = Path.Combine(Path.GetTempPath(), "CFT_Perl_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(folder, "lib"));
        var shapes = Path.Combine(folder, "lib", "Shapes.pm");
        File.WriteAllText(shapes, """
            package Shapes;
            use strict; use warnings;
            sub circle_area {
                my ($r) = @_;
                my $area = 3 * $r * $r;
                return $area;
            }
            1;
            """.ReplaceLineEndings("\n"));
        var main = Path.Combine(folder, "main.pl");
        File.WriteAllText(main, """
            use strict; use warnings;
            use lib 'lib';
            use Shapes;
            for my $r (1, 2) {
                my $a = Shapes::circle_area($r);
                print "area $a\n";
            }
            my $name = <STDIN>;
            chomp $name;
            print "hi $name\n";
            """.ReplaceLineEndings("\n"));
        var gate = new object();
        var session = new DebugSession(DebugTools.Perl(perl, PerlDebugger.Install(Path.Combine(folder, ".debugger")), main, folder),
                                       action => { lock (gate) action(); });
        var output = new System.Text.StringBuilder();
        var stops = new SemaphoreSlim(0);
        var ended = new ManualResetEventSlim();
        session.Output += (text, _) => { lock (output) output.Append(text); };
        session.Stopped += () => stops.Release();
        session.StateChanged += () => { if (session.State == DebugState.Ended) ended.Set(); };
        session.Breakpoints = () => new Dictionary<string, IReadOnlyCollection<int>> { [shapes] = [5] };
        try
        {
            Assert.True(session.Start());
            Assert.True(stops.Wait(TimeSpan.FromSeconds(30)), "didn't stop at the breakpoint: " + output);
            var frame = session.Frames[0];
            Assert.Equal(("Shapes::circle_area", 5), (frame.Name, frame.Line));
            Assert.Equal(Real(shapes), Real(frame.File!), ignoreCase: OperatingSystem.IsWindows());
            Assert.Equal(Real(main), Real(session.Frames[1].File!), ignoreCase: OperatingSystem.IsWindows());
            Assert.Contains(("$r", "1"), Locals(session).Select(v => (v.Name, v.Value)));
            string? result = null;
            var evaluated = new ManualResetEventSlim();
            session.Evaluate("$r * 10", 0, value => { result = value; evaluated.Set(); });
            Assert.True(evaluated.Wait(TimeSpan.FromSeconds(10)));
            Assert.Equal("10", result);

            session.StepOver();
            Assert.True(stops.Wait(TimeSpan.FromSeconds(10)));
            Assert.Equal(6, session.Frames[0].Line);
            Assert.Contains(("$area", "3"), Locals(session).Select(v => (v.Name, v.Value)));

            session.Resume();
            Assert.True(stops.Wait(TimeSpan.FromSeconds(10)));
            Assert.Contains(("$r", "2"), Locals(session).Select(v => (v.Name, v.Value)));

            session.Resume();
            session.SendInput("Ahmed");
            Assert.True(ended.Wait(TimeSpan.FromSeconds(30)), "didn't end: " + output);
            Thread.Sleep(300);   // the last of the program's output
            lock (output)
            {
                Assert.Contains("area 3\n", output.ToString().ReplaceLineEndings("\n"));
                Assert.Contains("area 12\n", output.ToString().ReplaceLineEndings("\n"));
                Assert.Contains("hi Ahmed", output.ToString());
            }
        }
        finally
        {
            session.Stop();
            Thread.Sleep(500);
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    /// <summary>macOS's temporary folder is under /var, a link to /private/var, which perl reports.</summary>
    private static string Real(string path)
    {
        path = Path.GetFullPath(path);
        return OperatingSystem.IsMacOS() && path.StartsWith("/var/") ? "/private" + path : path;
    }

    private static List<DebugVariable> Locals(DebugSession session)
    {
        List<DebugVariable>? locals = null;
        var done = new ManualResetEventSlim();
        session.Locals(session.Frames[0].Id, list => { locals = list; done.Set(); });
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
        return locals!;
    }
}
