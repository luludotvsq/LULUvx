#define ProductName "LULUvx"
#define ProductPublisher "LULUvx"
#define ProductFileAssociation "LULUvxFile"
#define ProductAssociationExtension ".luluvx"
#define ProductAssociationDescription "LULUvx Project File"
#define ProductAppId "{{EAC7B72B-3A60-4D58-9EAB-4F51353B0C2F}"

#ifndef PRODUCT_VERSION
  #define PRODUCT_VERSION "0.0.0"
#endif

#ifndef PRODUCT_VERSION_INFO
  #define PRODUCT_VERSION_INFO "0.0.0.0"
#endif

#ifndef PRODUCT_EXECUTABLE
  #define PRODUCT_EXECUTABLE "LULUvx.exe"
#endif

#ifndef PRODUCT_OUTPUT_DIR
  #define PRODUCT_OUTPUT_DIR "."
#endif

#ifndef PRODUCT_OUTPUT_BASENAME
  #define PRODUCT_OUTPUT_BASENAME "LULUvx-Setup-win-x64"
#endif

#ifndef PAYLOAD_ROOT
  #error PAYLOAD_ROOT must be defined.
#endif

#ifndef VC_REDIST_PATH
  #error VC_REDIST_PATH must be defined.
#endif

#ifndef WORKSPACE_ROOT
  #error WORKSPACE_ROOT must be defined.
#endif

#define PayloadRoot AddBackslash(PAYLOAD_ROOT)
#define WorkspaceRoot AddBackslash(WORKSPACE_ROOT)

[Setup]
AppId={#ProductAppId}
AppName={#ProductName}
AppVersion={#PRODUCT_VERSION}
AppVerName={#ProductName} {#PRODUCT_VERSION}
AppPublisher={#ProductPublisher}
DefaultDirName={autopf}\{#ProductName}
DefaultGroupName={#ProductName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=commandline
DisableProgramGroupPage=yes
ChangesAssociations=yes
CloseApplications=yes
RestartApplications=no
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile={#WorkspaceRoot}OpenUtau-source\OpenUtau\Assets\luluvx.ico
UninstallDisplayIcon={app}\{#PRODUCT_EXECUTABLE}
OutputDir={#PRODUCT_OUTPUT_DIR}
OutputBaseFilename={#PRODUCT_OUTPUT_BASENAME}
VersionInfoVersion={#PRODUCT_VERSION_INFO}
VersionInfoCompany={#ProductPublisher}
VersionInfoProductName={#ProductName}
VersionInfoProductVersion={#PRODUCT_VERSION_INFO}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[InstallDelete]
Type: files; Name: "{app}\installed.txt"
Type: files; Name: "{app}\uninst.exe"
Type: files; Name: "{app}\vc_redist.x64.exe"
Type: files; Name: "{autodesktop}\LULUvx.lnk"

[Files]
Source: "{#PayloadRoot}*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#VC_REDIST_PATH}"; DestDir: "{tmp}"; DestName: "vc_redist.x64.exe"; Flags: deleteafterinstall

[Icons]
Name: "{autoprograms}\{#ProductName}"; Filename: "{app}\{#PRODUCT_EXECUTABLE}"

[Registry]
Root: HKA; Subkey: "Software\Classes\{#ProductAssociationExtension}"; ValueType: string; ValueName: ""; ValueData: "{#ProductFileAssociation}"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\{#ProductFileAssociation}"; ValueType: string; ValueName: ""; ValueData: "{#ProductAssociationDescription}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#ProductFileAssociation}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#PRODUCT_EXECUTABLE},0"
Root: HKA; Subkey: "Software\Classes\{#ProductFileAssociation}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#PRODUCT_EXECUTABLE}"" ""%1"""

[Run]
Filename: "{tmp}\vc_redist.x64.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Installing Microsoft Visual C++ Runtime..."; Flags: waituntilterminated hidewizard; Check: IsAdminInstallMode
Filename: "{app}\{#PRODUCT_EXECUTABLE}"; Description: "{cm:LaunchProgram,{#ProductName}}"; Flags: nowait postinstall skipifsilent

[Code]
const
  LegacyNsisUninstallSubkey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\LULUvx';

procedure CleanupLegacyNsisRegistration;
begin
  RegDeleteKeyIncludingSubkeys(HKLM64, LegacyNsisUninstallSubkey);
  RegDeleteKeyIncludingSubkeys(HKLM32, LegacyNsisUninstallSubkey);
  RegDeleteKeyIncludingSubkeys(HKCU, LegacyNsisUninstallSubkey);
end;

procedure CleanupLULUvxAssociationRoot(RootKey: Integer);
var
  RegisteredClass: string;
begin
  if RegQueryStringValue(RootKey, 'Software\Classes\.luluvx', '', RegisteredClass) and
     (CompareText(RegisteredClass, 'LULUvxFile') = 0) then begin
    RegDeleteKeyIncludingSubkeys(RootKey, 'Software\Classes\.luluvx');
  end;
  RegDeleteKeyIncludingSubkeys(RootKey, 'Software\Classes\LULUvxFile');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then begin
    CleanupLegacyNsisRegistration;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then begin
    CleanupLULUvxAssociationRoot(HKCU);
    CleanupLULUvxAssociationRoot(HKLM64);
    CleanupLULUvxAssociationRoot(HKLM32);
  end;
end;
