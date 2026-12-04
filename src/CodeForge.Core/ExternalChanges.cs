namespace CodeForge.Core;

/// <summary>
/// What to do when an open file changed on disk outside the editor (a git checkout, a formatter, another app), as Visual
/// Studio does: reload a tab with no unsaved edits, and ask before replacing one that has some.
/// </summary>
public enum ExternalChange
{
    /// <summary>The file on disk already matches what the tab last read or saved.</summary>
    None,
    /// <summary>The tab's edits now match the disk: it isn't unsaved any more.</summary>
    Adopt,
    /// <summary>Replace the tab's text with the disk's.</summary>
    Reload,
    /// <summary>Both changed: ask whether to reload (losing the tab's edits) or keep them.</summary>
    Ask,
}

public static class ExternalChanges
{
    public static ExternalChange Action(string diskText, string savedText, string editorText) =>
        diskText == savedText ? ExternalChange.None
        : diskText == editorText ? ExternalChange.Adopt
        : editorText == savedText ? ExternalChange.Reload
        : ExternalChange.Ask;
}
