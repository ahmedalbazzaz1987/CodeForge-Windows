; The Kryndev Arabic language pack installer (Inno Setup 6), separate from Kryndev's own setup.
; Build: iscc /DPackVersion=1.0.0 installer\ArabicPack.iss
; It copies one data file, pack.json, into %APPDATA%\CodeForge\LanguagePacks\ar for the current user (no administrator
; rights). It shows in Windows' Installed apps as its own entry, and uninstalling it brings back English; Kryndev itself
; is never touched. Its uninstaller sits beside the pack, not in it, so removing the pack from Kryndev leaves nothing behind
; that matters.

#ifndef PackVersion
  #define PackVersion "1.0.0"
#endif

[Setup]
; Never change AppId: Windows uses it to recognize the pack for updates and uninstalling.
AppId={{09C7AC71-B9E9-4118-8C80-FDB2F99DC592}
AppName=Kryndev Arabic Language Pack
AppVersion={#PackVersion}
AppVerName=Kryndev Arabic Language Pack {#PackVersion}
AppPublisher=Ahmed Al-Bazzaz
AppPublisherURL=https://github.com/ahmedalbazzaz1987/CodeForge-Windows
VersionInfoVersion={#PackVersion}
VersionInfoDescription=Kryndev Arabic Language Pack Setup
DefaultDirName={userappdata}\CodeForge\LanguagePacks\ar
DisableDirPage=yes
DisableProgramGroupPage=yes
CreateAppDir=yes
PrivilegesRequired=lowest
UninstallFilesDir={userappdata}\CodeForge\LanguagePacks\.uninstall-ar
UninstallDisplayName=Kryndev Arabic Language Pack
OutputDir=..\dist
; Not "-setup.exe": Kryndev's updater looks for that ending to update itself.
OutputBaseFilename=Kryndev-ArabicPack-{#PackVersion}
SetupIconFile=..\src\CodeForge\CodeForge.ico
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
#if FileExists(AddBackslash(CompilerPath) + "Languages\Arabic.isl")
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"
#endif

[Messages]
en.WelcomeLabel2=This installs the Arabic explanations for learners in Kryndev: what keywords and built-in functions mean, and how to fix errors.%n%nKryndev itself isn't changed. Uninstall the pack at any time to go back to English.

[Files]
Source: "..\languagepacks\ar\pack.json"; DestDir: "{app}"; Flags: ignoreversion

[UninstallDelete]
Type: dirifempty; Name: "{app}"
