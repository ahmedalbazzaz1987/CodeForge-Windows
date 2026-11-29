using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CodeForge.Core;
using Microsoft.Win32;

namespace CodeForge;

/// <summary>
/// Loads the installed language pack (if any) into the learner explanations. With no pack folder this sets nothing, and
/// Kryndev behaves exactly as it does without the feature.
/// </summary>
public static class LanguagePackHost
{
    /// <summary>Raised when a pack is installed or removed or the explanation language changes, to refresh what's shown.</summary>
    public static event Action? Changed;

    /// <summary>The packs Kryndev knows how to offer for download: id, English name, release asset name.</summary>
    public static readonly (string Id, string Name, string Asset)[] Known = [("ar", "Arabic (العربية)", "Arabic")];

    public static void Apply()
    {
        Explanations.Pack = null;
        Explanations.Language = ExplanationLanguage.English;
        foreach (var folder in LanguagePack.InstalledFolders(Settings.Folder))
        {
            if (LanguagePack.Load(folder, Updater.CurrentVersion.ToString(), out var problem) is { } pack)
            {
                Explanations.Pack = pack;
                Explanations.Language = Settings.Current.ExplanationLanguage switch
                {
                    "english" => ExplanationLanguage.English,
                    "both" => ExplanationLanguage.Both,
                    _ => ExplanationLanguage.Pack,
                };
                Changed?.Invoke();
                return;
            }
            Log(problem);
        }
        Changed?.Invoke();
    }

    /// <summary>A pack's name for English text, like "Arabic (العربية)", ending with a left-to-right mark so the text after it stays in order.</summary>
    public static string DisplayName(string id, string fallback) =>
        (Known.FirstOrDefault(k => k.Id == id).Name ?? fallback) + "\u200E";

    public static LanguagePack? Installed(string id) =>
        LanguagePack.Load(LanguagePack.FolderFor(Settings.Folder, id), Updater.CurrentVersion.ToString(), out _);

    /// <summary>A pack that can't be used is skipped quietly; the reason goes to the log for bug reports.</summary>
    private static void Log(string? problem)
    {
        try { File.AppendAllText(Path.Combine(Settings.Folder, "errors.log"), $"{DateTime.Now:u}\nLanguage pack skipped: {problem}\n\n"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>
/// Explanation text for a tooltip or panel: paragraphs with Arabic letters read right to left in Segoe UI, with the code
/// inside them (var count = 0;, %d…) kept left to right in the code font; English paragraphs are shown as before.
/// </summary>
public static class LearnerText
{
    private static readonly Regex CodeRun = new(@"[\x21-\x7E](?:[\x20-\x7E]*[\x21-\x7E])?", RegexOptions.Compiled);
    private static readonly FontFamily CodeFont = new("Cascadia Mono, Consolas");
    private static readonly FontFamily ArabicFont = new("Segoe UI");

    public static bool IsRightToLeft(string text) => Explanations.HasArabic(text);

    public static FrameworkElement Block(string text, double maxWidth, double fontSize = 12, FontFamily? englishFont = null)
    {
        if (!IsRightToLeft(text))
        {
            var plain = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = maxWidth, FontSize = fontSize };
            if (englishFont != null) plain.FontFamily = englishFont;
            return plain;
        }
        var panel = new StackPanel { MaxWidth = maxWidth };
        var paragraphs = text.Split('\n');
        for (var i = 0; i < paragraphs.Length; i++)
        {
            var paragraph = paragraphs[i];
            if (paragraph.Length == 0) { if (i > 0) panel.Children.Add(new Border { Height = fontSize / 2 }); continue; }
            var block = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = fontSize };
            if (IsRightToLeft(paragraph))
            {
                block.FlowDirection = FlowDirection.RightToLeft;
                block.TextAlignment = TextAlignment.Left;   // the start of the line, which is the right side here
                block.FontFamily = ArabicFont;
                Fill(block, paragraph);
            }
            else
            {
                block.Text = paragraph;
                if (englishFont != null) block.FontFamily = englishFont;
            }
            panel.Children.Add(block);
        }
        return panel;
    }

    /// <summary>
    /// Fills a right-to-left paragraph, with each run of code as its own left-to-right run in the code font. The code is
    /// embedded left to right (LRE…PDF) so a sign or bracket next to it stays where it belongs: "-7 (بلا" not "( 7-بلا".
    /// </summary>
    public static void Fill(TextBlock block, string paragraph)
    {
        var last = 0;
        foreach (Match code in CodeRun.Matches(paragraph))
        {
            // Lone punctuation between Arabic words (a colon, a full stop) stays ordinary text.
            if (!code.Value.Any(char.IsAsciiLetterOrDigit)) continue;
            if (code.Index > last) block.Inlines.Add(new Run(paragraph[last..code.Index]));
            block.Inlines.Add(new Run("\u202A" + code.Value + "\u202C") { FontFamily = CodeFont });
            last = code.Index + code.Length;
        }
        if (last < paragraph.Length) block.Inlines.Add(new Run(paragraph[last..]));
    }

    /// <summary>Shows text in an existing TextBlock (the Error List's explanation bar), in the direction it reads.</summary>
    public static void Show(TextBlock block, string text)
    {
        block.Inlines.Clear();
        block.Text = "";
        var rightToLeft = IsRightToLeft(text);
        block.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        if (rightToLeft)
        {
            // "Arabic, then English": each paragraph on its own line.
            block.FontFamily = ArabicFont;
            var paragraphs = text.Split("\n\n");
            for (var i = 0; i < paragraphs.Length; i++)
            {
                if (i > 0) block.Inlines.Add(new LineBreak());
                if (IsRightToLeft(paragraphs[i])) Fill(block, paragraphs[i].Replace('\n', ' '));
                else block.Inlines.Add(new Run("\u202A" + paragraphs[i].Replace('\n', ' ') + "\u202C"));
            }
        }
        else
        {
            block.ClearValue(TextBlock.FontFamilyProperty);
            block.Text = text;
        }
    }
}

/// <summary>Tools ▸ Language Packs: install, update or remove the optional packs that translate the learner explanations.</summary>
public static class LanguagePacksWindow
{
    public static void Show(MainWindow owner)
    {
        var window = DialogKit.Make(owner, "Language Packs", 600, 300);
        window.SizeToContent = SizeToContent.Height;
        var panel = new StackPanel { Margin = new Thickness(18) };
        var intro = new TextBlock
        {
            Text = "A language pack translates the explanations for learners: what keywords and built-in functions mean, and how " +
                   "to fix errors. Menus and the rest of Kryndev stay in English. Removing a pack brings back English right away.",
            TextWrapping = TextWrapping.Wrap,
        };
        panel.Children.Add(intro);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        status.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");

        foreach (var (id, _, asset) in LanguagePackHost.Known)
        {
            var name = LanguagePackHost.DisplayName(id, id);
            var row = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(buttons, Dock.Right);
            var install = new Button { MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
            var fromFile = new Button { Content = "From File…", MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
            var remove = new Button { Content = "Remove", MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
            buttons.Children.Add(install);
            buttons.Children.Add(fromFile);
            buttons.Children.Add(remove);
            row.Children.Add(buttons);
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            row.Children.Add(label);
            panel.Children.Add(row);

            void Refresh()
            {
                var installed = LanguagePackHost.Installed(id);
                label.Text = installed != null ? $"{name}  ·  {installed.Version} installed" : name;
                install.Content = installed != null ? "Update" : "Install";
                remove.IsEnabled = installed != null;
            }
            void Installed(LanguagePack pack, string how)
            {
                // A first install shows the pack's language; the user can switch in Options.
                if (Settings.Current.ExplanationLanguage == "english" && how == "installed") Settings.Current.ExplanationLanguage = "pack";
                Settings.Current.Save();
                LanguagePackHost.Apply();
                status.Text = $"The {name} pack {pack.Version} is {how}. Change how explanations show in Tools ▸ Options.";
                Refresh();
            }

            install.Click += async (_, _) =>
            {
                install.IsEnabled = fromFile.IsEnabled = false;
                status.Text = "Looking for the pack in the latest Kryndev release…";
                try
                {
                    var json = await Updater.Http.GetStringAsync($"https://api.github.com/repos/{Updater.Repository}/releases/latest");
                    var offer = PackDownload.InRelease(json).FirstOrDefault(p => p.Name.Equals(asset, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException("The latest release has no pack to download. Try again later, or install it from a file.");
                    var current = LanguagePackHost.Installed(id);
                    if (current != null && AppVersion.Parse(current.Version) is { } have && !(offer.Version > have))
                    {
                        status.Text = $"The {name} pack {current.Version} is the latest.";
                        return;
                    }
                    var work = Path.Combine(Path.GetTempPath(), "Kryndev-pack-" + id);
                    Directory.CreateDirectory(work);
                    var zip = await Updater.DownloadVerified(offer.ZipUrl, offer.ChecksumUrl, Path.Combine(work, $"Kryndev-{offer.Name}Pack-{offer.Version}.zip"));
                    var pack = LanguagePack.Install(zip, Settings.Folder, Updater.CurrentVersion.ToString());
                    File.Delete(zip);
                    Installed(pack, current != null ? "updated" : "installed");
                }
                catch (Exception error) when (error is IOException or InvalidDataException or System.Net.Http.HttpRequestException or TaskCanceledException or UnauthorizedAccessException)
                {
                    status.Text = "The pack couldn't be installed: " + error.Message;
                }
                finally
                {
                    install.IsEnabled = fromFile.IsEnabled = true;
                }
            };
            fromFile.Click += (_, _) =>
            {
                var dialog = new OpenFileDialog { Title = "Install a Language Pack", Filter = "Language packs (*.zip;pack.json)|*.zip;pack.json|All files (*.*)|*.*" };
                if (dialog.ShowDialog(window) != true) return;
                try { Installed(LanguagePack.Install(dialog.FileName, Settings.Folder, Updater.CurrentVersion.ToString()), "installed"); }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    status.Text = "The pack couldn't be installed: " + error.Message;
                }
            };
            remove.Click += async (_, _) =>
            {
                if (MessageBox.Show(window, $"Remove the {name} pack? The explanations go back to English.", "Language Packs",
                                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                try
                {
                    // Installed with its own setup: its uninstaller also takes it off Windows' Installed apps.
                    var uninstaller = Path.Combine(Settings.Folder, "LanguagePacks", ".uninstall-" + id, "unins000.exe");
                    if (File.Exists(uninstaller) && System.Diagnostics.Process.Start(uninstaller, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART") is { } process)
                        await process.WaitForExitAsync();
                    LanguagePack.Remove(Settings.Folder, id);
                    LanguagePackHost.Apply();
                    status.Text = $"The {name} pack was removed.";
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
                {
                    status.Text = "The pack couldn't be removed: " + error.Message;
                }
                Refresh();
            };
            Refresh();
        }
        panel.Children.Add(status);
        var close = new Button { Content = "Close", IsCancel = true, IsDefault = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        close.Click += (_, _) => window.Close();
        panel.Children.Add(close);
        window.Content = panel;
        window.ShowDialog();
    }
}
