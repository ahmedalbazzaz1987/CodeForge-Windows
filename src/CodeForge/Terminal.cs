using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Controls;
using System.Windows.Input;
using CodeForge.Core;

namespace CodeForge;

/// <summary>
/// The Terminal tab: a PowerShell session in the project folder for one-line commands (git, dotnet, npm, dir…).
/// It has no console window behind it, so full-screen programs don't work here. After each command a marker line
/// reports the current folder, which becomes the prompt. PowerShell is started from cmd.exe after <c>chcp 65001</c>, so its
/// input and output are UTF-8 from the start (setting the encoding later doesn't reach PowerShell's own reader and writer),
/// and folders with Arabic or other non-ASCII names work.
/// </summary>
public sealed class Terminal
{
    private const string Marker = "\u001ECWD:";
    private const string PidMarker = "\u001EPID:";
    /// <summary>PowerShell's own process (the started process is the cmd.exe in front of it).</summary>
    private int shellPid;
    private readonly TextBox output;
    private readonly TextBox input;
    private readonly TextBlock prompt;
    private readonly List<string> history = [];
    private int historyIndex;
    private Process? shell;
    private string folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private string pending = "";

    /// <summary>After each command: it may have made, moved or deleted files, or been git itself (switch, pull).</summary>
    public Action CommandFinished { get; set; } = () => { };

    public Terminal(TextBox output, TextBox input, TextBlock prompt)
    {
        this.output = output;
        this.input = input;
        this.prompt = prompt;
        input.PreviewKeyDown += OnKey;
    }

    /// <summary>pwsh (PowerShell 7) when it's installed, otherwise Windows PowerShell.</summary>
    private static string ShellPath()
    {
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            try { if (File.Exists(Path.Combine(folder, "pwsh.exe"))) return Path.Combine(folder, "pwsh.exe"); } catch (ArgumentException) { }
        }
        return "powershell.exe";
    }

    public void Start(string startFolder)
    {
        input.Focus();
        if (shell is { HasExited: false }) return;
        folder = startFolder;
        var info = new ProcessStartInfo("cmd.exe", $"/d /s /c \"chcp 65001 >nul & \"{ShellPath()}\" -NoLogo -NoProfile -NoExit -Command -\"")
        {
            WorkingDirectory = Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false),
        };
        info.Environment["NO_COLOR"] = "1";
        try
        {
            shell = Process.Start(info);
        }
        catch (Exception error)
        {
            Append($"Couldn't start PowerShell: {error.Message}\n");
            return;
        }
        if (shell == null) return;
        shell.StandardInput.AutoFlush = true;
        Pump(shell.StandardOutput);
        Pump(shell.StandardError);
        // UTF-8 for programs PowerShell runs, no progress bars (they need a real console), and PowerShell's process id for Ctrl+C.
        Send($"[Console]::OutputEncoding = [Text.Encoding]::UTF8; $OutputEncoding = [Text.Encoding]::UTF8; $ProgressPreference = 'SilentlyContinue'; Write-Output \"`n{PidMarker}$PID\"", echo: false);
    }

    private void Pump(StreamReader reader) => Task.Run(async () =>
    {
        var buffer = new char[4096];
        int count;
        while ((count = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            var text = new string(buffer, 0, count).Replace("\r\n", "\n");
            await output.Dispatcher.InvokeAsync(() => Receive(text));
        }
    });

    public void SetFolder(string? path)
    {
        if (path == null || !Directory.Exists(path)) return;
        folder = path;
        // The path travels as Base64, so its letters can't be lost on the way in whatever the code page.
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(path));
        if (shell is { HasExited: false }) Send($"Set-Location -LiteralPath ([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{encoded}')))", echo: false);
    }

    private void Send(string command, bool echo)
    {
        if (echo) Append($"{prompt.Text} {command}\n");
        try
        {
            shell?.StandardInput.WriteLine(command);
            shell?.StandardInput.WriteLine($"Write-Output \"`n{Marker}$((Get-Location).Path)\"");
        }
        catch (IOException) { }
    }

    private void Receive(string text)
    {
        pending += text;
        int index;
        while ((index = pending.IndexOf(PidMarker, StringComparison.Ordinal)) >= 0)
        {
            var end = pending.IndexOf('\n', index);
            if (end < 0) break;
            if (int.TryParse(pending[(index + PidMarker.Length)..end].Trim(), out var pid)) shellPid = pid;
            var before = pending[..index];
            if (before.EndsWith('\n')) before = before[..^1];
            pending = before + pending[(end + 1)..];
        }
        while ((index = pending.IndexOf(Marker, StringComparison.Ordinal)) >= 0)
        {
            var end = pending.IndexOf('\n', index);
            if (end < 0) break;
            var before = pending[..index];
            if (before.EndsWith('\n')) before = before[..^1];
            Append(before);
            var cwd = pending[(index + Marker.Length)..end].Trim();
            folder = cwd;
            prompt.Text = "PS " + (cwd.Length > 40 ? "…" + cwd[^38..] : cwd) + ">";
            pending = pending[(end + 1)..];
            CommandFinished();
        }
        if (!pending.Contains('\u001E'))
        {
            Append(pending);
            pending = "";
        }
    }

    private void Append(string text)
    {
        // The panel can't draw colors: drop the codes tools send anyway (Laravel's test output…), as the Output pane does.
        text = ConsoleText.StripAnsi(text);
        if (text.Length == 0) return;
        output.AppendText(text);
        if (output.Text.Length > 1_000_000) output.Text = output.Text[^800_000..];
        output.ScrollToEnd();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                var command = input.Text;
                input.Clear();
                if (shell is not { HasExited: false }) Start(folder);
                if (command.Trim() is "cls" or "clear") { output.Clear(); e.Handled = true; return; }
                if (command.Length > 0 && (history.Count == 0 || history[^1] != command)) history.Add(command);
                historyIndex = history.Count;
                Send(command, echo: true);
                e.Handled = true;
                break;
            case Key.Up when history.Count > 0:
                historyIndex = Math.Max(historyIndex - 1, 0);
                input.Text = history[historyIndex];
                input.CaretIndex = input.Text.Length;
                e.Handled = true;
                break;
            case Key.Down when history.Count > 0:
                historyIndex = Math.Min(historyIndex + 1, history.Count);
                input.Text = historyIndex < history.Count ? history[historyIndex] : "";
                input.CaretIndex = input.Text.Length;
                e.Handled = true;
                break;
            case Key.C when Keyboard.Modifiers == ModifierKeys.Control && input.SelectionLength == 0:
                Interrupt();
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// Ctrl+C: stops what PowerShell is running by ending its child processes (and theirs), not the shell itself.
    /// (It used taskkill's PARENTPID filter, which taskkill doesn't have: "The search filter cannot be recognized".)
    /// </summary>
    private void Interrupt()
    {
        if (shell is not { HasExited: false }) return;
        var parent = shellPid != 0 ? shellPid : shell.Id;
        foreach (var child in ProcessTree.Children(RunningProcesses(), parent))
        {
            try { using var process = Process.GetProcessById(child); process.Kill(entireProcessTree: true); }
            catch (Exception) { }   // it ended on its own meanwhile
        }
        Append("^C\n");
    }

    /// <summary>Every running process with its parent's id, from a Windows process snapshot.</summary>
    private static List<(int Pid, int Parent)> RunningProcesses()
    {
        var result = new List<(int, int)>();
        var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return result;
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (var more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
                result.Add(((int)entry.ProcessId, (int)entry.ParentProcessId));
        }
        finally { CloseHandle(snapshot); }
        return result;
    }

    private const uint SnapProcess = 0x2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    public void Stop()
    {
        try { shell?.Kill(entireProcessTree: true); } catch (Exception) { }
    }
}
