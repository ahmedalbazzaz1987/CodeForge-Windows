# Opens CodeForge in several situations and saves a screenshot of each (used by CI; works on any Windows PC).
param([string]$App = "publish/CodeForge/CodeForge.exe", [string]$Out = "screenshots")
$ErrorActionPreference = "Stop"
$App = (Resolve-Path $App).Path
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$work = Join-Path $env:RUNNER_TEMP "cf-samples"
if (-not $env:RUNNER_TEMP) { $work = Join-Path $env:TEMP "cf-samples" }
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $work | Out-Null

# Sample projects: a VB.NET Windows Forms app, and a VB.NET console app with a mistake in it.
dotnet new winforms -lang VB -o "$work\WinFormsApp1" -n WinFormsApp1 | Out-Null
dotnet new console -lang VB -o "$work\BrokenVB" -n BrokenVB | Out-Null
Set-Content "$work\BrokenVB\Program.vb" "Imports System`r`n`r`nModule Program`r`n    Sub Main(args As String())`r`n        Dim total As Integer = 5`r`n        Console.WriteLine(totl)`r`n    End Sub`r`nEnd Module`r`n"
Set-Content "$work\hello.py" "name = 'CodeForge'`r`nprint(f'Hello from {name}!')`r`n"

$failed = @()
function Shot([string]$Name, [hashtable]$Env) {
    $settings = Join-Path $work "settings-$Name"
    New-Item -ItemType Directory -Force $settings | Out-Null
    $vars = @{ CF_SNAPSHOT = (Join-Path $Out "$Name.png"); CF_SETTINGS_DIR = $settings; CF_FRESH = "1"; CF_NO_BROWSER = "1" } + $Env
    foreach ($k in $vars.Keys) { Set-Item "env:$k" $vars[$k] }
    $p = Start-Process -FilePath $App -PassThru
    if (-not $p.WaitForExit(180000)) { $p.Kill(); $script:failed += "$Name (timed out)" }
    elseif ($p.ExitCode -ne 0) { $script:failed += "$Name (exit code $($p.ExitCode))" }
    foreach ($k in $vars.Keys) { Remove-Item "env:$k" }
    if (-not (Test-Path (Join-Path $Out "$Name.png"))) { $script:failed += "$Name (no image)" }
    Write-Host "$Name done"
}

Shot "1-start-page" @{}
Shot "2-winforms-vb" @{ CF_OPEN = "$work\WinFormsApp1;$work\WinFormsApp1\Form1.vb" }
Shot "3-build-errors" @{ CF_OPEN = "$work\BrokenVB;$work\BrokenVB\Program.vb"; CF_ACTIONS = "build"; CF_DELAY = "45" }
Shot "4-dark-python-run" @{ CF_OPEN = "$work\hello.py"; CF_ACTIONS = "dark,start"; CF_DELAY = "12" }
Shot "5-blue-terminal" @{ CF_OPEN = "$work\WinFormsApp1;$work\WinFormsApp1\Form1.Designer.vb"; CF_ACTIONS = "blue,terminal"; CF_DELAY = "10" }
Shot "6-new-project" @{ CF_ACTIONS = "newproject"; CF_DELAY = "5" }

# The Windows Forms designer: build a sign-in form in VB.NET, add a Click handler, save, and check that it compiles.
dotnet new winforms -lang VB -o "$work\LoginVB" -n LoginVB | Out-Null
Shot "7-designer-vb" @{ CF_OPEN = "$work\LoginVB;$work\LoginVB\Form1.vb"; CF_ACTIONS = "design,select:form,set:Text=Sign in,set:ClientSize=420;260,add:Label:24:28,set:Text=User name:,add:TextBox:130:24,add:Label:24:72,set:Text=Password:,add:TextBox:130:68,set:PasswordChar=*,add:Button:130:120,set:Text=Sign in,handler,design,saveall" }
# The same in C#, with a container (a GroupBox with a RadioButton inside), a CheckBox and a DataGridView.
dotnet new winforms -o "$work\FormsCS" -n FormsCS | Out-Null
Shot "8-designer-cs" @{ CF_OPEN = "$work\FormsCS;$work\FormsCS\Form1.cs"; CF_ACTIONS = "dark,design,add:GroupBox:20:20,add:RadioButton:44:56,add:CheckBox:300:24,add:DataGridView:20:170,select:checkBox1,handler,design,saveall" }
foreach ($project in "LoginVB", "FormsCS") {
    Write-Host "== $project designer file"
    Get-Content (Get-ChildItem "$work\$project" -Filter "Form1.Designer.*").FullName
    Write-Host "== $project code file"
    Get-Content (Get-ChildItem "$work\$project" -Filter "Form1.*" | Where-Object { $_.Name -notlike "*.Designer.*" }).FullName
    dotnet build "$work\$project" -nologo -v q
    if ($project -eq "LoginVB" -and -not (Select-String -Path "$work\LoginVB\Form1.Designer.vb" -SimpleMatch 'TextBox2.PasswordChar = "*"c' -Quiet)) { $failed += "LoginVB (PasswordChar wasn't saved)" }
    if ($LASTEXITCODE -ne 0) { $failed += "$project (the designer's code doesn't compile)" }
}

# Find in Files, Replace in Files, the Task List, snippets, bookmarks and navigation.
$demo = "$work\ToolsDemo"
New-Item -ItemType Directory -Force $demo | Out-Null
Set-Content "$demo\first.py" "# TODO: read the total from a file`r`ntotal = 1`r`nprint(total)`r`n"
Set-Content "$demo\second.py" "# FIXME: rename this`r`noldname = 2`r`nprint(oldname)`r`nnote = 'TODO not a task'`r`n"
Set-Content "$demo\app.cs" "class App`r`n{`r`n}`r`n"
Shot "10-gray-task-list" @{ CF_OPEN = "$demo;$demo\first.py"; CF_ACTIONS = "gray,tasks"; CF_DELAY = "8" }
Shot "11-midnight-find" @{ CF_OPEN = "$demo;$demo\first.py"; CF_ACTIONS = "midnight,find:total"; CF_DELAY = "8" }

# Replace in a closed file and in an open one (saved afterwards).
Shot "12-replace" @{ CF_OPEN = "$demo;$demo\first.py"; CF_ACTIONS = "replace:oldname=>newname,replace:total=>sum,saveall" }
if (-not (Select-String -Path "$demo\second.py" -SimpleMatch "newname = 2" -Quiet)) { $failed += "Replace in Files (closed file)" }
if (-not (Select-String -Path "$demo\first.py" -SimpleMatch "sum = 1" -Quiet)) { $failed += "Replace in Files (open file)" }

# A snippet from Tab; a bookmark that follows its line when two lines go in above it.
Shot "13-snippet-bookmark" @{ CF_OPEN = "$demo;$demo\app.cs"; CF_ACTIONS = "goto:3,togglebookmark,goto:1,type:\n\n,goto:1,type:prop\t,saveall" }
if (-not (Select-String -Path "$demo\app.cs" -SimpleMatch "public int MyProperty { get; set; }" -Quiet)) { $failed += "Snippet expansion" }
$saved = Get-Content "$work\settings-13-snippet-bookmark\settings.json" -Raw | ConvertFrom-Json
$lines = @($saved.Bookmarks."$demo\app.cs")
if ($lines -notcontains 5) { $failed += "Bookmark didn't follow its line (lines: $($lines -join ','))" }

# Navigate Backward and Forward between two files.
$report = "$work\navigation.txt"
Shot "14-navigation" @{ CF_OPEN = "$demo;$demo\first.py;$demo\second.py"; CF_ACTIONS = "report,back,report,forward,report"; CF_REPORT = $report }
$visited = (Get-Content $report | ForEach-Object { ($_ -split ":")[0] }) -join ","
if ($visited -ne "second.py,first.py,second.py") { $failed += "Navigation went: $visited" }

# Running programs: Stop, a line that redraws itself, a missing tool, a class library, a test project, switching projects.
function Report([string]$Name, [hashtable]$Env) {
    $file = "$work\report-$Name.txt"
    Remove-Item $file -ErrorAction SilentlyContinue
    Shot $Name ($Env + @{ CF_REPORT = $file })
    if (Test-Path $file) { return Get-Content $file -Raw } else { return "" }
}
$runs = "$work\Runs"
New-Item -ItemType Directory -Force $runs | Out-Null
Set-Content "$runs\forever.py" "import time`r`nprint('running', flush=True)`r`nwhile True:`r`n    time.sleep(1)`r`n"
Set-Content "$runs\progress.py" "import sys, time`r`nfor i in range(0, 101, 25):`r`n    sys.stdout.write(f'\rProgress {i}%')`r`n    sys.stdout.flush()`r`n    time.sleep(0.2)`r`nprint()`r`nprint('done')`r`n"
Set-Content "$runs\hello.lua" "print('hi')`r`n"

$text = Report "15-stop" @{ CF_OPEN = "$runs\forever.py"; CF_ACTIONS = "start,stop,dump"; CF_DELAY = "8" }
if ($text -notmatch "STATUS: Stopped") { $failed += "Stop (status wasn't Stopped)" }
$text = Report "16-progress" @{ CF_OPEN = "$runs\progress.py"; CF_ACTIONS = "start,dump"; CF_ACTION_GAP = "7"; CF_DELAY = "10" }
if ($text -notmatch "Progress 100%" -or $text -match "Progress 25%") { $failed += "Progress line (not redrawn)" }
$text = Report "17-missing-tool" @{ CF_OPEN = "$runs\hello.lua"; CF_ACTIONS = "start,dump"; CF_DELAY = "6" }
if ((Get-Command lua -ErrorAction SilentlyContinue) -eq $null -and $text -notmatch "isn't installed") { $failed += "Missing tool message" }

dotnet new classlib -o "$work\Lib1" -n Lib1 | Out-Null
$text = Report "18-library" @{ CF_OPEN = "$work\Lib1;$work\Lib1\Class1.cs"; CF_ACTIONS = "start,dump"; CF_DELAY = "6" }
if ($text -notmatch "class library") { $failed += "Class library message" }
dotnet new xunit -o "$work\Tests1" -n Tests1 | Out-Null
$text = Report "19-test-project" @{ CF_OPEN = "$work\Tests1;$work\Tests1\UnitTest1.cs"; CF_ACTIONS = "start,dump"; CF_ACTION_GAP = "75"; CF_DELAY = "78" }
if ($text -notmatch "dotnet test" -or $text -notmatch "Passed!") { $failed += "Test project (tests didn't run)" }
$text = Report "20-switch-project" @{ CF_OPEN = "$demo;$demo\first.py"; CF_ACTIONS = "open:$work\Lib1,dump"; CF_DELAY = "6" }
if ($text -match "TABS: .*first.py") { $failed += "Switching projects left the old tabs open" }
$text = Report "20b-loose-file" @{ CF_OPEN = "$runs\hello.lua"; CF_ACTIONS = "open:$work\Lib1,dump"; CF_DELAY = "6" }
if ($text -match "TABS: .*hello.lua") { $failed += "Opening a project left a loose file's tab open" }

# IntelliSense without a server (VB.NET): keywords, snippets and the file's words.
Shot "21-vb-completion" @{ CF_OPEN = "$work\BrokenVB;$work\BrokenVB\Program.vb"; CF_ACTIONS = "caret:Console.WriteLine(to,complete"; CF_DELAY = "3" }
# IntelliSense from a language server: Jedi, installed with pip the way Edit > IntelliSense > Install does it.
$sense = "$work\Sense"
New-Item -ItemType Directory -Force $sense | Out-Null
Set-Content "$sense\main.py" "import os`r`n`r`nclass Greeter:`r`n    def greet(self, name):`r`n        return 'Hello ' + name`r`n`r`ng = Greeter()`r`ng.gr`r`nprint(missing +)`r`n"
python -m pip install --disable-pip-version-check --quiet --target "$env:LOCALAPPDATA\CodeForge\LanguageServers\jedi" jedi-language-server
$text = Report "22-python-intellisense" @{ CF_OPEN = "$sense;$sense\main.py"; CF_ACTIONS = "caret:g.gr,complete,dump"; CF_ACTION_GAP = "5"; CF_DELAY = "4" }
if ($text -notmatch "SERVER: Jedi") { $failed += "Jedi didn't start for Python" }
if ($text -notmatch "main.py:9:") { $failed += "No live error from Jedi" }
$text = Report "23-python-definition" @{ CF_OPEN = "$sense;$sense\main.py"; CF_ACTIONS = "caret:= Greet,definition,report,caret:class Gree,references,dump"; CF_ACTION_GAP = "4" }
if ($text -notmatch "main.py:3") { $failed += "Go To Definition (Jedi) didn't reach line 3" }
if ($text -notmatch "(?s)FINDRESULTS:.*main.py:3.*main.py:7") { $failed += "Find All References (Jedi)" }

# Parameter Info (the caret in the second argument; actions are separated by commas, so the text has none): from Jedi (signatureHelp), and without a server from the .NET catalog (VB.NET); errors explained in plain words.
Set-Content "$sense\calls.py" "def area(width, height):`r`n    return width * height`r`n`r`narea(3, tall`r`n"
$text = Report "23b-python-parameter-info" @{ CF_OPEN = "$sense;$sense\calls.py"; CF_ACTIONS = "caret:tall,paraminfo,dump"; CF_ACTION_GAP = "5"; CF_DELAY = "3" }
if ($text -notmatch "PARAMINFO: .*\[height\]") { $failed += "Parameter Info (Jedi)"; Write-Host ($text -split "`n" | Select-String "PARAMINFO") }
$params = "$work\Params"
New-Item -ItemType Directory -Force $params | Out-Null
Set-Content "$params\Program.vb" "Module Program`r`n    Sub Main()`r`n        Dim r As New Random()`r`n        Dim n = r.Next(1, upper`r`n    End Sub`r`nEnd Module`r`n"
$text = Report "23c-vb-parameter-info" @{ CF_OPEN = "$params;$params\Program.vb"; CF_ACTIONS = "caret:upper,paraminfo,dump"; CF_DELAY = "3" }
if ($text -notmatch "PARAMINFO: Next\(minValue As Integer, \[maxValue As Integer\]\)") { $failed += "Parameter Info (VB, no server)"; Write-Host ($text -split "`n" | Select-String "PARAMINFO") }
$text = Report "23d-error-explained" @{ CF_OPEN = "$sense;$sense\main.py"; CF_ACTIONS = "errors,dump"; CF_ACTION_GAP = "6"; CF_DELAY = "3" }
if ($text -notmatch "main.py:9:.*\| ") { $failed += "No plain-language explanation for the Python error"; Write-Host ($text -split "`n" | Select-String "main.py:9") }
if ($text -match "[\u0600-\u06FF]") { $failed += "Arabic showed without the language pack" }
# The Arabic language pack: installed (a folder in the settings), the same error is explained in Arabic, right to left.
$packed = Join-Path $work "settings-23e-error-explained-arabic\LanguagePacks\ar"
New-Item -ItemType Directory -Force $packed | Out-Null
Copy-Item (Join-Path $PSScriptRoot "..\languagepacks\ar\pack.json") $packed
$text = Report "23e-error-explained-arabic" @{ CF_OPEN = "$sense;$sense\main.py"; CF_ACTIONS = "errors,dump"; CF_ACTION_GAP = "6"; CF_DELAY = "3" }
if ($text -notmatch "main.py:9:.*\| .*[\u0600-\u06FF]") { $failed += "The Arabic pack didn't explain the Python error in Arabic"; Write-Host ($text -split "`n" | Select-String "main.py:9") }

# Refactoring: Extract Method (VB.NET, no server), Rename without a server (C#) and with one (Jedi).
$refactor = "$work\Refactor"
New-Item -ItemType Directory -Force $refactor | Out-Null
Set-Content "$refactor\Program.vb" "Module Program`r`n    Sub Main()`r`n        Dim price As Double = 9.5`r`n        Dim count = 3`r`n        Dim total As Double = price * count`r`n        total = total * 1.2`r`n        Console.WriteLine(total)`r`n    End Sub`r`nEnd Module`r`n"
$text = Report "24-extract-method" @{ CF_OPEN = "$refactor;$refactor\Program.vb"; CF_ACTIONS = "lines:5-6,extract,text"; CF_DELAY = "2" }
if ($text -notmatch "Private Function NewMethod\(price As Double, count As Integer\) As Double") { $failed += "Extract Method (VB)"; Write-Host $text }
Set-Content "$refactor\Calc.cs" "static int Square(int x) => x * x;`r`nConsole.WriteLine(Square(3) + Square(4)); // Square stays in comments`r`n"
$env:CF_ANSWER = "Cube"
$text = Report "25-rename" @{ CF_OPEN = "$refactor;$refactor\Calc.cs"; CF_ACTIONS = "caret:static int Squ,rename,text" }
Remove-Item Env:CF_ANSWER
if ($text -notmatch "Cube\(3\) \+ Cube\(4\)" -or $text -notmatch "// Square stays") { $failed += "Rename without a server" }
$env:CF_ANSWER = "Welcomer"
# Jedi won't rename in a file with syntax errors, so this one has none.
Set-Content "$sense\greeter.py" "class Greeter:`r`n    def greet(self, name):`r`n        return 'Hello ' + name`r`n`r`ng = Greeter()`r`n"
$text = Report "26-rename-jedi" @{ CF_OPEN = "$sense;$sense\greeter.py"; CF_ACTIONS = "caret:class Gree,rename,text"; CF_ACTION_GAP = "5" }
Remove-Item Env:CF_ANSWER
if ($text -notmatch "class Welcomer" -or $text -notmatch "g = Welcomer\(\)") { $failed += "Rename with Jedi"; Write-Host $text }
# Git Changes: commit everything in a new repository.
$repo = "$work\GitDemo"
New-Item -ItemType Directory -Force $repo | Out-Null
git -C $repo init -b main | Out-Null
git -C $repo config user.email "ci@example.com"
git -C $repo config user.name "CI"
Set-Content "$repo\hello.py" "print('hello')"
$text = Report "27-git-changes" @{ CF_OPEN = "$repo"; CF_ACTIONS = "git,message:First commit,commit,dump"; CF_ACTION_GAP = "3" }
if ($text -notmatch "Committed: First commit") { $failed += "Git commit from Git Changes" }
if ((git -C $repo log --oneline) -notmatch "First commit") { $failed += "Git commit didn't happen" }

# Class View reads the project's types and members; Server Explorer runs SQL on a new SQLite file.
$text = Report "28-class-view" @{ CF_OPEN = "$refactor;$refactor\Program.vb"; CF_ACTIONS = "classview,dump"; CF_ACTION_GAP = "4" }
if ($text -notmatch "SYMBOLS: .*Program.*Main" -or $text -notmatch "SYMBOLS: .*Square") { $failed += "Class View"; Write-Host $text }
$db = "$work\Shop.db"
$text = Report "29-server-explorer" @{ CF_OPEN = "$refactor"; CF_ACTIONS = "sqlite:$db,query:CREATE TABLE products (name TEXT),query:INSERT INTO products (name) VALUES ('Coffee'),query:SELECT * FROM products,dump"; CF_ACTION_GAP = "3" }
if ($text -notmatch "QUERY: Query .*1 row") { $failed += "Server Explorer query"; Write-Host $text }

# VB.NET IntelliSense without a server: members of .NET types; CodeLens; Add New Item.
Set-Content "$refactor\Members.vb" "Module Members`r`n    Sub Main()`r`n        Dim names As New List(Of String)`r`n        Console.WriteLine(names.Count)`r`n    End Sub`r`nEnd Module`r`n"
$text = Report "30-vb-members" @{ CF_OPEN = "$refactor;$refactor\Members.vb"; CF_ACTIONS = "caret:Console.,complete,dump"; CF_ACTION_GAP = "4" }
if ($text -notmatch "COMPLETION: .*WriteLine" -or $text -match "COMPLETION: .*Length") { $failed += "VB.NET member list"; Write-Host $text }
if ($text -notmatch "CODELENS: .*reference") { $failed += "CodeLens"; Write-Host $text }
$env:CF_ANSWER = "Customer"
$text = Report "31-add-new-item" @{ CF_OPEN = "$refactor;$refactor\Members.vb"; CF_ACTIONS = "additem,dump" }
Remove-Item Env:CF_ANSWER
if (-not (Test-Path "$refactor\Customer.vb")) { $failed += "Add New Item"; Write-Host $text }

# The HTML designer (Split view) and the Properties window for the element at the caret; a theme from the Mac version.
$web = "$work\Web"
New-Item -ItemType Directory -Force $web | Out-Null
Set-Content "$web\index.html" "<!DOCTYPE html>`r`n<html>`r`n<head><title>Shop</title><link rel=`"stylesheet`" href=`"site.css`"></head>`r`n<body>`r`n  <h1>Coffee Shop</h1>`r`n  <form>`r`n    <input type=`"text`" name=`"user`" placeholder=`"Your name`" required>`r`n    <button type=`"submit`">Order</button>`r`n  </form>`r`n</body>`r`n</html>`r`n"
Set-Content "$web\site.css" "body { font-family: Segoe UI; background: #FFF8E7; } h1 { color: #8B4513; }`r`n"
$text = Report "34-html-designer" @{ CF_OPEN = "$web;$web\index.html"; CF_ACTIONS = "htmlsplit,caret:<input,dump"; CF_ACTION_GAP = "3"; CF_DELAY = "4" }
if ($text -notmatch "PROPERTIES: <input>") { $failed += "HTML Properties"; Write-Host $text }
Shot "35-monokai" @{ CF_OPEN = "$web;$web\index.html"; CF_ACTIONS = "monokai,htmlsplit"; CF_DELAY = "5" }

# Native debugging: Go under Delve and C under GDB stop at a breakpoint and show the locals.
$native = "$work\Native"
New-Item -ItemType Directory -Force $native | Out-Null
Set-Content "$native\main.go" "package main`r`n`r`nimport `"fmt`"`r`n`r`nfunc main() {`r`n`ttotal := 0`r`n`tfor i := 1; i <= 3; i++ {`r`n`t`ttotal += i`r`n`t}`r`n`tfmt.Println(`"total`", total)`r`n}`r`n"
Set-Content "$native\main.c" "#include <stdio.h>`r`n`r`nint main(void) {`r`n    int total = 0;`r`n    for (int i = 1; i <= 3; i++) {`r`n        total += i;`r`n    }`r`n    printf(`"total %d\n`", total);`r`n    return 0;`r`n}`r`n"
$text = Report "32-debug-go" @{ CF_OPEN = "$native\main.go"; CF_ACTIONS = "goto:8,breakpoint,debug,dump,continue,dump"; CF_ACTION_GAP = "15"; CF_DELAY = "5" }
if ($text -notmatch "DEBUG: Paused go at main.main:8" -or $text -notmatch "LOCALS: .*total=") { $failed += "Go debugging with Delve"; Write-Host $text }
$text = Report "33-debug-c" @{ CF_OPEN = "$native\main.c"; CF_ACTIONS = "goto:6,breakpoint,debug,dump,continue,dump"; CF_ACTION_GAP = "15"; CF_DELAY = "5" }
if ($text -notmatch "DEBUG: Paused gdb at main:6" -or $text -notmatch "LOCALS: .*total=") { $failed += "C debugging with GDB"; Write-Host $text }

if (Test-Path "$env:APPDATA\CodeForge\errors.log") { Get-Content "$env:APPDATA\CodeForge\errors.log" }
Get-ChildItem $work -Filter errors.log -Recurse | ForEach-Object { Write-Host "== $($_.FullName)"; Get-Content $_.FullName }
if ($failed.Count -gt 0) { throw "Screenshots failed: $($failed -join ', ')" }
