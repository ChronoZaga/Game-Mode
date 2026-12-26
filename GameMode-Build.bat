@echo off
setlocal

set "VERSION=2.2.0.0"

set "ICON_DLL=%SystemRoot%\System32\DDORes.dll"
set "ICON_ID=2207"

cd /d "%~dp0"

set "REF=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%REF%\csc.exe"
if not exist "%CSC%" (
    echo Built-in C# compiler not found: %CSC%
    goto :fail
)
if not exist "%REF%\mscorlib.dll" (
    echo .NET Framework 4 assemblies not found: %REF%
    goto :fail
)

for %%f in (GameMode.cs gamemode.wav) do (
    if not exist "%%f" (
        echo Missing file: %%f
        goto :fail
    )
)

set "ICON_TMP=%TEMP%\GameMode_Icon_%RANDOM%.ico"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=[IO.File]::ReadAllText('%~f0') -split '(?m)^:ICON_SCRIPT\r?\n',2; iex $s[1]"
if errorlevel 1 (
    echo Could not extract the icon from Windows.
    del "%ICON_TMP%" >nul 2>&1
    goto :fail
)

set "VERFILE=%TEMP%\GameMode_Version_%RANDOM%.cs"
> "%VERFILE%" echo [assembly: System.Reflection.AssemblyVersion("%VERSION%")]
>> "%VERFILE%" echo [assembly: System.Reflection.AssemblyFileVersion("%VERSION%")]

echo Building GameMode.exe v%VERSION% (x64)...
"%CSC%" /nologo /noconfig /nostdlib+ /target:winexe /platform:x64 /optimize+ /warn:4 /define:TRACE /debug- ^
 "/win32icon:%ICON_TMP%" ^
 /resource:gamemode.wav,Game_Mode.gamemode.wav ^
 "/r:%REF%\mscorlib.dll" "/r:%REF%\System.dll" "/r:%REF%\System.Core.dll" "/r:%REF%\System.Drawing.dll" ^
 "/r:%REF%\System.Windows.Forms.dll" "/r:%REF%\System.Management.dll" "/r:%REF%\Microsoft.CSharp.dll" ^
 /out:GameMode.exe GameMode.cs "%VERFILE%"
set "ERR=%ERRORLEVEL%"
del "%VERFILE%" >nul 2>&1
del "%ICON_TMP%" >nul 2>&1
if not "%ERR%"=="0" goto :fail

powershell -NoProfile -Command "$b=[IO.File]::ReadAllBytes('GameMode.exe');$o=[BitConverter]::ToInt32($b,0x3C);if([BitConverter]::ToUInt16($b,$o+4) -ne 0x8664){exit 1}"
if errorlevel 1 (
    echo Build is NOT x64.
    goto :fail
)

set "INI_FILE=%~dp0GameMode.ini"
set "CS_FILE=%~dp0GameMode.cs"
if exist "%INI_FILE%" (
    echo GameMode.ini already exists - left unchanged.
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=[IO.File]::ReadAllText('%~f0') -split '(?m)^:INI_SCRIPT\r?\n',2; $s=$s[1] -split '(?m)^:ICON_SCRIPT',2; iex $s[0]"
    if errorlevel 1 (
        echo Could not create GameMode.ini.
        goto :fail
    )
    echo Created GameMode.ini
)

echo Done: GameMode.exe v%VERSION% (x64)
pause
exit /b 0

:fail
echo Build failed.
pause
exit /b 1

:INI_SCRIPT
$ErrorActionPreference = 'Stop'
$cs = [IO.File]::ReadAllText($env:CS_FILE)
$m = [regex]::Match($cs, 'string iniContent = @"((?:[^"]|"")*)";')
if (-not $m.Success) { throw 'Default INI text not found in GameMode.cs' }
[IO.File]::WriteAllText($env:INI_FILE, $m.Groups[1].Value.Replace('""', '"'))
:ICON_SCRIPT
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
public static class IconGrab
{
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string f, IntPtr h, uint flags);
    [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr h);
    [DllImport("kernel32")] static extern IntPtr FindResource(IntPtr h, IntPtr name, IntPtr type);
    [DllImport("kernel32")] static extern IntPtr LoadResource(IntPtr h, IntPtr r);
    [DllImport("kernel32")] static extern IntPtr LockResource(IntPtr r);
    [DllImport("kernel32")] static extern uint SizeofResource(IntPtr h, IntPtr r);

    static byte[] Res(IntPtr h, int id, int type)
    {
        IntPtr r = FindResource(h, (IntPtr)id, (IntPtr)type);
        if (r == IntPtr.Zero) throw new Exception("Resource " + id + " not found");
        int n = (int)SizeofResource(h, r);
        byte[] b = new byte[n];
        Marshal.Copy(LockResource(LoadResource(h, r)), b, 0, n);
        return b;
    }

    public static void Save(string dll, int id, string outPath)
    {
        IntPtr h = LoadLibraryEx(dll, IntPtr.Zero, 0x22);
        if (h == IntPtr.Zero) throw new Exception("Cannot load " + dll);
        try
        {
            byte[] grp = Res(h, id, 14);
            int count = BitConverter.ToUInt16(grp, 4);
            byte[][] imgs = new byte[count][];
            for (int i = 0; i < count; i++)
                imgs[i] = Res(h, BitConverter.ToUInt16(grp, 6 + i * 14 + 12), 3);
            using (var w = new BinaryWriter(File.Create(outPath)))
            {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)count);
                int offset = 6 + 16 * count;
                for (int i = 0; i < count; i++)
                {
                    w.Write(grp, 6 + i * 14, 8);
                    w.Write((uint)imgs[i].Length);
                    w.Write((uint)offset);
                    offset += imgs[i].Length;
                }
                foreach (byte[] img in imgs) w.Write(img);
            }
        }
        finally { FreeLibrary(h); }
    }
}
'@
[IconGrab]::Save($env:ICON_DLL, [int]$env:ICON_ID, $env:ICON_TMP)
