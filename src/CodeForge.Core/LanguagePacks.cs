using System.Text.Json;

namespace CodeForge.Core;

/// <summary>Which language the learner explanations are shown in.</summary>
public enum ExplanationLanguage
{
    English,
    /// <summary>The installed pack's language (Arabic), English where the pack has no text.</summary>
    Pack,
    /// <summary>The pack's text first, then the English under it.</summary>
    Both,
}

/// <summary>The kinds of text a language pack translates, each by stable id.</summary>
public enum PackSection { Keywords, Errors, Functions, Labels }

/// <summary>
/// An optional language pack: a folder under %APPDATA%\CodeForge\LanguagePacks holding pack.json, which translates the
/// learner explanations (keywords, error explanations, built-in functions, a few labels) by their stable ids. It is data
/// only, never code. Anything it lacks stays English, and a pack that is missing, damaged or made for a newer Kryndev is
/// ignored, so removing the folder simply brings English back.
/// </summary>
public sealed class LanguagePack
{
    public const string FileName = "pack.json";

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    /// <summary>The oldest Kryndev the pack works with.</summary>
    public string MinKryndev { get; init; } = "0.0.0";
    public required IReadOnlyDictionary<PackSection, IReadOnlyDictionary<string, string>> Sections { get; init; }

    /// <summary>The pack's text for an id, or null.</summary>
    public string? Text(PackSection section, string id) =>
        Sections.TryGetValue(section, out var texts) && texts.TryGetValue(id, out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    /// <summary>The text to show for an id in a language mode: the pack's, both, or the English.</summary>
    public string Localize(PackSection section, string id, string english, ExplanationLanguage language)
    {
        if (language == ExplanationLanguage.English || Text(section, id) is not { } translated) return english;
        return language == ExplanationLanguage.Both ? translated + "\n\n" + english : translated;
    }

    /// <summary>Reads pack.json's text. Throws FormatException when it isn't a valid pack.</summary>
    public static LanguagePack Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = document.RootElement;
            string Required(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
                ? text : throw new FormatException($"pack.json has no \"{name}\"");
            var sections = new Dictionary<PackSection, IReadOnlyDictionary<string, string>>();
            foreach (var section in Enum.GetValues<PackSection>())
            {
                var texts = new Dictionary<string, string>(StringComparer.Ordinal);
                if (root.TryGetProperty(section.ToString().ToLowerInvariant(), out var items))
                {
                    if (items.ValueKind != JsonValueKind.Object) throw new FormatException($"\"{section.ToString().ToLowerInvariant()}\" isn't an object");
                    foreach (var item in items.EnumerateObject())
                        if (item.Value.ValueKind == JsonValueKind.String) texts[item.Name] = item.Value.GetString()!;
                }
                sections[section] = texts;
            }
            return new LanguagePack
            {
                Id = Required("id"),
                Name = Required("name"),
                Version = Required("version"),
                MinKryndev = root.TryGetProperty("minKryndev", out var min) && min.ValueKind == JsonValueKind.String ? min.GetString()! : "0.0.0",
                Sections = sections,
            };
        }
        catch (JsonException e)
        {
            throw new FormatException("pack.json isn't valid JSON: " + e.Message, e);
        }
    }

    /// <summary>Loads the pack in a folder for this Kryndev version; null (with the reason) when it can't be used.</summary>
    public static LanguagePack? Load(string folder, string appVersion, out string? problem)
    {
        problem = null;
        var file = Path.Combine(folder, FileName);
        if (!File.Exists(file))
        {
            problem = $"{folder} has no {FileName}";
            return null;
        }
        try
        {
            var pack = Parse(File.ReadAllText(file));
            if (System.Version.TryParse(pack.MinKryndev, out var needed) && System.Version.TryParse(appVersion, out var running) && running < needed)
            {
                problem = $"The {pack.Name} pack needs Kryndev {pack.MinKryndev} or later";
                return null;
            }
            return pack;
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
            return null;
        }
    }

    /// <summary>The installed packs under a settings folder (%APPDATA%\CodeForge), each with its folder.</summary>
    public static IEnumerable<string> InstalledFolders(string settingsFolder)
    {
        var root = Path.Combine(settingsFolder, "LanguagePacks");
        return Directory.Exists(root) ? Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, FileName))).Order() : [];
    }

    /// <summary>Where a pack with this id is installed under a settings folder.</summary>
    public static string FolderFor(string settingsFolder, string id) => Path.Combine(settingsFolder, "LanguagePacks", id);
}

/// <summary>
/// The pack and language the app shows learner explanations in. Set once by the app at start and when the user changes
/// it; with no pack everything is English, exactly as without this feature.
/// </summary>
public static class Explanations
{
    public static LanguagePack? Pack { get; set; }
    public static ExplanationLanguage Language { get; set; } = ExplanationLanguage.English;

    public static string Localize(PackSection section, string id, string english) =>
        Pack?.Localize(section, id, english, Language) ?? english;

    /// <summary>Whether text has Arabic letters, so it is laid out right to left.</summary>
    public static bool HasArabic(string text) => text.Any(c => c is >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ﭐ' and <= '﷿' or >= 'ﹰ' and <= '﻿');
}

/// <summary>The few interface sentences that belong to the learner explanations, translated by the pack like the rest.</summary>
public static class LearnerLabels
{
    public const string SnippetHintId = "snippet-hint";
    public const string NoParameterInfoHereId = "no-parameter-info-here";
    public const string NoParameterInfoForId = "no-parameter-info-for";

    public static readonly (string Id, string English)[] All =
    [
        (SnippetHintId, "Snippet: press Tab to insert it, then Tab to move between the parts to fill in."),
        (NoParameterInfoHereId, "No parameter info here: put the caret inside a call's parentheses"),
        (NoParameterInfoForId, "No parameter info for “{0}”"),
    ];

    public static string Text(string id) => Explanations.Localize(PackSection.Labels, id, All.First(l => l.Id == id).English);
}
