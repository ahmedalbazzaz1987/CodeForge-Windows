namespace CodeForge.Core;

/// <summary>
/// One line on what each common keyword (and CSS property) means, for people learning to program: shown next to the
/// completion list and in Quick Info, where language servers usually say nothing about keywords.
/// </summary>
public static class KeywordGuide
{
    /// <summary>(languages it applies to, separated by spaces, or "" for any; the keyword; what it means).</summary>
    private static readonly (string Languages, string Word, string Meaning)[] Entries =
    [
        // Types
        ("", "void", "The method or function gives no value back; it just does something."),
        ("", "int", "A whole number, like 42 or -7 (no decimals)."),
        ("vb", "Integer", "A whole number, like 42 or -7 (no decimals)."),
        ("", "long", "A whole number that can be much larger than an int."),
        ("", "double", "A number with decimals, like 3.14."),
        ("", "float", "A number with decimals, less precise than a double."),
        ("python", "float", "A number with decimals, like 3.14. float(\"2.5\") turns text into one."),
        ("csharp vb", "decimal", "A number with decimals that's exact, for money."),
        ("", "char", "One character, like 'A' (in single quotes)."),
        ("", "string", "Text, written in double quotes: \"Hello\"."),
        ("", "String", "Text, written in double quotes: \"Hello\"."),
        ("python", "str", "Text, in quotes: \"Hello\" or 'Hello'. str(42) turns a value into text."),
        ("", "bool", "A value that is either true or false."),
        ("", "boolean", "A value that is either true or false."),
        ("", "Boolean", "A value that is either True or False."),
        ("cpp", "auto", "Lets the compiler work out the variable's type from its value."),
        ("csharp", "var", "Declares a variable whose type C# works out from its value: var count = 0; makes an int."),
        ("javascript", "var", "Declares a variable (the old way). Prefer let, or const if it never changes."),
        ("go", "var", "Declares a variable: var count int, or var name = \"Ann\"."),
        ("javascript", "let", "Declares a variable that can change later."),
        ("swift", "let", "Declares a constant: its value can't change. Use var if it needs to."),
        ("rust", "let", "Declares a variable. It can't change unless you write let mut."),
        ("swift", "var", "Declares a variable whose value can change."),
        ("javascript", "const", "Declares a variable that can't be given another value."),
        ("c cpp csharp go", "const", "Declares a constant: a value that never changes."),
        ("rust", "mut", "Makes a variable changeable: let mut count = 0;"),
        ("vb", "Dim", "Declares a variable: Dim count As Integer = 0"),
        ("vb", "As", "Gives the type: Dim name As String"),
        // Values
        ("", "true", "The boolean value \"yes\"."),
        ("", "false", "The boolean value \"no\"."),
        ("python vb", "True", "The boolean value \"yes\"."),
        ("python vb", "False", "The boolean value \"no\"."),
        ("", "null", "No value: the variable doesn't refer to any object."),
        ("python", "None", "No value (Python's null)."),
        ("swift go", "nil", "No value: an empty optional (Swift) or pointer, slice, map… (Go)."),
        ("vb", "Nothing", "No value (VB's null)."),
        ("c cpp", "NULL", "A pointer that points to nothing."),
        ("cpp", "nullptr", "A pointer that points to nothing."),
        ("javascript", "undefined", "A variable that was never given a value."),
        // Decisions and loops
        ("", "if", "Runs the code only when the condition is true."),
        ("", "else", "Runs when the if's condition was false."),
        ("python", "elif", "\"else if\": checked when the conditions before it were false."),
        ("vb", "ElseIf", "Checked when the conditions before it were false."),
        ("vb", "Then", "Ends the condition of an If line."),
        ("", "switch", "Picks one of several case blocks by a value."),
        ("", "case", "One choice in a switch (or Select Case)."),
        ("", "default", "In a switch: runs when no case matched."),
        ("python rust", "match", "Picks a branch by comparing a value against patterns."),
        ("vb", "Select", "Select Case picks one of several Case blocks by a value."),
        ("", "for", "Repeats code, usually a set number of times or once per item."),
        ("csharp", "foreach", "Runs the code once for each item in a collection: foreach (var item in items)."),
        ("vb", "Each", "For Each runs the code once for each item in a collection."),
        ("vb", "Next", "Ends a For loop."),
        ("", "while", "Repeats the code as long as the condition is true."),
        ("", "do", "Runs the code once, then repeats it while the condition is true."),
        ("", "break", "Leaves the loop (or switch) right away."),
        ("", "continue", "Skips to the next round of the loop."),
        ("", "return", "Leaves the function, giving back a value if there is one."),
        ("", "in", "Means \"inside\": for item in items, or if x in values."),
        ("python", "pass", "Does nothing; a placeholder where Python needs a statement."),
        // Functions and types
        ("python", "def", "Defines a function: def greet(name):"),
        ("javascript", "function", "Defines a function: function greet(name) { … }"),
        ("swift go", "func", "Defines a function."),
        ("rust", "fn", "Defines a function."),
        ("vb", "Sub", "A procedure: code that runs but gives no value back."),
        ("vb", "Function", "Code that runs and gives a value back with Return."),
        ("vb", "End", "Closes a block: End If, End Sub, End Class…"),
        ("python", "lambda", "A small function without a name: lambda x: x * 2"),
        ("", "class", "Defines a class: a blueprint for objects, with their data and methods."),
        ("", "struct", "Defines a structure: a value that groups a few fields together."),
        ("", "interface", "A list of members a class promises to have, without their code."),
        ("", "enum", "A type with a fixed set of named values, like Red, Green, Blue."),
        ("csharp", "record", "A class (or struct) mainly for holding data, compared by its values."),
        ("vb", "Module", "Groups Subs and Functions that don't need an object."),
        ("", "new", "Creates a new object: new Random()"),
        ("vb", "New", "Creates a new object: New Random()"),
        ("csharp java javascript cpp", "this", "The current object, inside its own class."),
        ("python swift rust", "self", "The current object, inside its own class."),
        ("vb", "Me", "The current object, inside its own class."),
        ("", "public", "Can be used from anywhere."),
        ("", "private", "Can be used only inside its own class."),
        ("", "protected", "Can be used inside its class and classes that inherit from it."),
        ("csharp", "internal", "Can be used anywhere in the same project."),
        ("", "static", "Belongs to the class itself, not to each object: call it as ClassName.Member."),
        ("vb", "Shared", "Belongs to the class itself, not to each object."),
        ("", "abstract", "Has no code here; classes that inherit must supply it."),
        ("", "virtual", "Can be replaced (overridden) in a class that inherits."),
        ("", "override", "Replaces a method inherited from the base class."),
        ("java", "extends", "This class inherits from another class."),
        ("java", "implements", "This class provides an interface's members."),
        ("vb", "Inherits", "This class inherits from another class."),
        ("java", "final", "Can't be changed (a variable) or inherited from (a class)."),
        ("csharp", "readonly", "Can be set only when the object is created."),
        ("", "async", "The function can wait for slow work (with await) without freezing the program."),
        ("", "await", "Waits for slow work, like a download, to finish."),
        ("python", "yield", "Gives back one value at a time from a generator."),
        // Errors
        ("", "try", "Runs code that might fail; catch (or except) handles the failure."),
        ("", "catch", "Handles an error thrown in the try block."),
        ("python", "except", "Handles an error raised in the try block."),
        ("", "finally", "Always runs after try, whether there was an error or not."),
        ("", "throw", "Reports an error, stopping the code until something catches it."),
        ("python", "raise", "Reports an error, stopping the code until something catches it."),
        // Files and namespaces
        ("", "import", "Uses code from another module or package."),
        ("python", "from", "from module import name: uses one name from a module."),
        ("csharp", "using", "Lets you use a namespace's types without its full name: using System;"),
        ("vb", "Imports", "Lets you use a namespace's types without its full name: Imports System.IO"),
        ("c cpp", "include", "#include adds another file, usually a header with declarations: #include <stdio.h>"),
        ("", "namespace", "Groups related types under one name."),
        ("go java", "package", "The package (group of files) this file belongs to."),
        // Logic
        ("python", "and", "True when both sides are true."),
        ("python", "or", "True when at least one side is true."),
        ("python", "not", "Turns true into false and false into true."),
        ("vb", "AndAlso", "True when both sides are true (stops early if the first is false)."),
        ("vb", "OrElse", "True when either side is true (stops early if the first is true)."),
        ("", "is", "Checks a value's type, or (Python) whether two names are the same object."),
        ("", "as", "Converts to a type, or (Python) gives something a name: import numpy as np."),
        // CSS
        ("css", "margin", "Space outside an element's border, between it and its neighbors."),
        ("css", "padding", "Space inside an element's border, between the border and its content."),
        ("css", "border", "The line around an element: width, style and color, like 1px solid black."),
        ("css", "color", "The text color."),
        ("css", "background", "What's behind the content: a color or an image."),
        ("css", "background-color", "The color behind the content."),
        ("css", "display", "How the element is laid out: block, inline, flex, grid or none (hidden)."),
        ("css", "width", "How wide the element is."),
        ("css", "height", "How tall the element is."),
        ("css", "font-size", "How big the text is, like 16px or 1.2em."),
        ("css", "position", "How the element is placed: static, relative, absolute, fixed or sticky."),
        ("css", "flex", "How a flex item grows or shrinks to fill the space."),
        ("css", "justify-content", "In flex or grid: how items are spread along the main direction."),
        ("css", "align-items", "In flex or grid: how items line up across the main direction."),
    ];

    /// <summary>What a keyword means in a language, or null when it isn't in the guide.</summary>
    public static string? Explain(string word, string languageId)
    {
        var family = languageId switch
        {
            "typescript" or "javascriptreact" or "typescriptreact" => "javascript",
            "scss" or "less" => "css",
            "objc" => "c",
            _ => languageId,
        };
        var comparison = family == "vb" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        bool Applies(string languages) => languages.Split(' ').Contains(family) || (family == "cpp" && languages.Split(' ').Contains("c"));
        var match = Entries.FirstOrDefault(e => e.Languages.Length > 0 && Applies(e.Languages) && string.Equals(e.Word, word, comparison));
        // CSS properties mean nothing as words of other languages.
        if (match.Word == null && family != "css") match = Entries.FirstOrDefault(e => e.Languages.Length == 0 && string.Equals(e.Word, word, comparison));
        return match.Word != null ? Explanations.Localize(PackSection.Keywords, IdOf(match.Languages, match.Word), match.Meaning) : null;
    }

    /// <summary>An entry's stable id: its languages and word, like "*:void", "csharp:var" or "c,cpp,csharp,go:const".</summary>
    private static string IdOf(string languages, string word) => (languages.Length == 0 ? "*" : languages.Replace(' ', ',')) + ":" + word;

    /// <summary>Every entry with its stable id, in English (what a language pack translates).</summary>
    public static IEnumerable<(string Id, string English)> All => Entries.Select(e => (IdOf(e.Languages, e.Word), e.Meaning));
}
