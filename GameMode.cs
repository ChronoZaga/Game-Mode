// Game Mode - single-file build
// Build with GameMode-Build.bat (x64). The version number is set in the .bat file.
// Uses the C# compiler built into Windows, which only supports C# 5 - keep newer syntax out
// (no $"..." strings, ?. operators, inline "out string x", or "is int x" patterns).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;


[assembly: AssemblyTitle("Game Mode")]
[assembly: AssemblyDescription("")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyProduct("Game Mode")]
[assembly: AssemblyCopyright("")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]
[assembly: ComVisible(false)]
[assembly: Guid("f94acb43-f253-425a-8565-5c2ee5926250")]
#if !NET // Modern .NET adds its own TargetFramework attribute
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8.1", FrameworkDisplayName = ".NET Framework 4.8.1")]
#endif

namespace Game_Mode
{
    static class Program
    {
        // Mark the process DPI-aware (system DPI) so Windows doesn't bitmap-stretch the windows
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form1());
        }
    }

    public class Form1 : Form
    {
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, uint dwExtraInfo);

        // DWM titlebar and border colors
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        // Gives the scroll bar of a list a dark look
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        // Hide titlebar icon only
        private const int WS_EX_DLGMODALFRAME = 0x00000001;

        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl, PreserveSig = true)]
        private static extern IntPtr nvapi_QueryInterface(uint offset);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll")]
        private static extern bool FreeLibrary(IntPtr hModule);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_InitializeDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_EnumNvidiaDisplayHandleDelegate(uint thisEnum, out IntPtr displayHandle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_SetDVCLevelDelegate(IntPtr displayHandle, uint outputId, uint level);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_GetDVCInfoDelegate(IntPtr displayHandle, uint outputId, ref NV_DISPLAY_DVC_INFO dvcInfo);

        [StructLayout(LayoutKind.Sequential)]
        private struct NV_DISPLAY_DVC_INFO
        {
            public uint version;
            public uint currentLevel;
            public uint minLevel;
            public uint maxLevel;
        }

        private const uint NV_DISPLAY_DVC_INFO_VER = (uint)(16 | (1 << 16)); // sizeof(NV_DISPLAY_DVC_INFO) | version
        private const uint NVAPI_MAX_PHYSICAL_GPUS = 64;
        private const uint NVAPI_MAX_DISPLAY_HEADS = 2;

        private static IntPtr nvapiHandle = IntPtr.Zero;
        private static IntPtr NvAPI_Initialize = IntPtr.Zero;
        private static IntPtr NvAPI_EnumNvidiaDisplayHandle = IntPtr.Zero;
        private static IntPtr NvAPI_SetDVCLevel = IntPtr.Zero;
        private static IntPtr NvAPI_GetDVCInfo = IntPtr.Zero;
        private static bool nvapiInitialized = false;

        // Virtual key codes
        private const byte VK_VOLUME_UP = 0xAF;
        private const byte VK_VOLUME_DOWN = 0xAE;
        private const byte VK_LWIN = 0x5B; // Left Windows key
        private const byte VK_MENU = 0x12; // Alt key
        private const byte VK_B = 0x42;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        private const int ERROR_CANCELLED = 1223; // User declined the UAC prompt

        // Dark mode colors
        private static readonly System.Drawing.Color DarkBack = System.Drawing.Color.FromArgb(32, 32, 32);
        private static readonly System.Drawing.Color DarkControl = System.Drawing.Color.FromArgb(45, 45, 45);
        private static readonly System.Drawing.Color DarkHover = System.Drawing.Color.FromArgb(62, 62, 62);
        private static readonly System.Drawing.Color DarkPressed = System.Drawing.Color.FromArgb(75, 75, 75);
        private static readonly System.Drawing.Color DarkBorder = System.Drawing.Color.FromArgb(90, 90, 90);
        private static readonly System.Drawing.Color DarkText = System.Drawing.Color.FromArgb(230, 230, 230);

        // Light mode colors for the rounded buttons
        private static readonly System.Drawing.Color LightControl = System.Drawing.Color.FromArgb(247, 247, 247);
        private static readonly System.Drawing.Color LightHover = System.Drawing.Color.FromArgb(236, 236, 236);
        private static readonly System.Drawing.Color LightPressed = System.Drawing.Color.FromArgb(224, 224, 224);
        private static readonly System.Drawing.Color LightBorder = System.Drawing.Color.FromArgb(204, 204, 204);

        private readonly string iniPath;

        // The mode button last clicked, shown in the accent color; null until one is clicked
        private Button activeButton;

        // Light bulb for the HDR button, lit when HDR is on
        private System.Drawing.Bitmap hdrOnImage;
        private System.Drawing.Bitmap hdrOffImage;

        // Waits for Windows to finish switching HDR, then stops
        private System.Windows.Forms.Timer hdrTimer;
        private int hdrChecksLeft;
        private bool? hdrStateBeforeToggle;

        // The open game selector window, or null when there isn't one
        private Form gameSelector;

        // Screen DPI scale (1.0 = 100%), used for sizes that are set in pixels
        private static readonly float dpiScale = GetDpiScale();

        private static float GetDpiScale()
        {
            using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
            {
                return g.DpiX / 96f;
            }
        }

        private static int Dpi(int pixels)
        {
            return (int)Math.Round(pixels * dpiScale);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_DLGMODALFRAME;
                return cp;
            }
        }

        public Form1()
        {
            InitializeComponent();

            ApplyTheme();
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;

            this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Path.Combine(Environment.SystemDirectory, "joy.cpl"));

            iniPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameMode.ini");

            CreateIniFileIfNotExists();

            InitializeNVAPI();

            UpdateHdrIcon();

            // Only runs for a few seconds after this app toggles HDR
            hdrTimer = new System.Windows.Forms.Timer(components);
            hdrTimer.Interval = 500;
            hdrTimer.Tick += HdrTimer_Tick;

            this.FormClosed += Form1_FormClosed;
        }

        // Settings > Personalization > Colors > app mode; a missing value means light
        private static bool IsDarkMode()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                return value is int && (int)value == 0;
            }
        }

        // Match every open window to the current Windows light/dark setting
        private void ApplyTheme()
        {
            bool dark = IsDarkMode();
            ApplyWindowColors(this, dark);
            ApplyButtonColors(dark);

            if (gameSelector != null)
                ApplySelectorTheme(gameSelector, dark);
        }

        // Paint the window, title bar, title text and border in one color, even when Windows
        // is set to show the accent color on title bars
        private static void ApplyWindowColors(Form form, bool dark)
        {
            form.BackColor = dark ? DarkBack : System.Drawing.Color.White;

            // See-through is harder to notice on white, so light mode needs more of it
            form.Opacity = dark ? 0.99 : 0.93;

            // Dark or light close button
            int useDark = dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));

            int color = System.Drawing.ColorTranslator.ToWin32(form.BackColor);
            DwmSetWindowAttribute(form.Handle, DWMWA_BORDER_COLOR, ref color, sizeof(int));
            DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref color, sizeof(int));
            DwmSetWindowAttribute(form.Handle, DWMWA_TEXT_COLOR, ref color, sizeof(int));
        }

        private void ApplyButtonColors(bool dark)
        {
            foreach (RoundButton button in new[] { btnGameMode, btnDesktopMode, btnToggleHDR })
            {
                button.CornerRadius = Dpi(8); // Same as Windows 11 window corners
                StyleButton(button, dark);
                if (button == activeButton)
                {
                    System.Drawing.Color accent = System.Drawing.Color.FromArgb(255, GetWindowsAccentColor());
                    button.BackColor = accent;
                    button.BorderColor = accent;
                    button.HoverColor = Blend(accent, System.Drawing.Color.White, 0.15f);
                    button.PressedColor = Blend(accent, System.Drawing.Color.Black, 0.15f);
                }
                button.Invalidate();
            }
        }

        // Mix some of a second color into the first
        private static System.Drawing.Color Blend(System.Drawing.Color color, System.Drawing.Color other, float amount)
        {
            return System.Drawing.Color.FromArgb(
                (int)(color.R + (other.R - color.R) * amount),
                (int)(color.G + (other.G - color.G) * amount),
                (int)(color.B + (other.B - color.B) * amount));
        }

        private static void StyleButton(RoundButton button, bool dark)
        {
            button.BackColor = dark ? DarkControl : LightControl;
            button.BorderColor = dark ? DarkBorder : LightBorder;
            button.HoverColor = dark ? DarkHover : LightHover;
            button.PressedColor = dark ? DarkPressed : LightPressed;
            button.ForeColor = dark ? DarkText : System.Drawing.Color.Black;
            button.Invalidate();
        }

        private static void ApplySelectorTheme(Form form, bool dark)
        {
            ApplyWindowColors(form, dark);

            foreach (Control control in form.Controls)
            {
                RoundButton button = control as RoundButton;
                if (button != null)
                    StyleButton(button, dark);

                RoundPanel panel = control as RoundPanel;
                if (panel != null)
                {
                    panel.BackColor = form.BackColor;
                    panel.BorderColor = dark ? DarkBorder : LightBorder;
                    panel.Invalidate();

                    foreach (GameList list in panel.Controls)
                    {
                        list.BackColor = form.BackColor;
                        list.ForeColor = dark ? DarkText : System.Drawing.Color.Black;
                        list.SelectedColor = System.Drawing.Color.FromArgb(255, GetWindowsAccentColor());
                        list.Invalidate();
                        SetWindowTheme(list.Handle, dark ? "DarkMode_Explorer" : null, null);
                    }
                }
            }
        }

        private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // Re-apply if light/dark mode or the accent color changes while running
            if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color)
            {
                ApplyTheme();
            }
        }

        private void InitializeNVAPI()
        {
            try
            {
                // Load nvapi64.dll from System32 for x64
                string nvapi64Path = Path.Combine(Environment.SystemDirectory, "nvapi64.dll");
                nvapiHandle = LoadLibrary(nvapi64Path);
                if (nvapiHandle == IntPtr.Zero)
                    return; // No NVIDIA driver installed

                NvAPI_Initialize = nvapi_QueryInterface(0x0150E828);
                NvAPI_EnumNvidiaDisplayHandle = nvapi_QueryInterface(0x9ABDD40D);
                NvAPI_SetDVCLevel = nvapi_QueryInterface(0x172409B4);
                NvAPI_GetDVCInfo = nvapi_QueryInterface(0x4085DE45);

                if (NvAPI_Initialize == IntPtr.Zero || NvAPI_EnumNvidiaDisplayHandle == IntPtr.Zero ||
                    NvAPI_SetDVCLevel == IntPtr.Zero || NvAPI_GetDVCInfo == IntPtr.Zero)
                    return;

                var initializeDelegate = Marshal.GetDelegateForFunctionPointer<NvAPI_InitializeDelegate>(NvAPI_Initialize);
                int status = initializeDelegate();
                if (status == 0) // NVAPI_OK
                {
                    nvapiInitialized = true;
                }
            }
            catch
            {
                // NVAPI unavailable (non-NVIDIA GPU or 32-bit process); digital vibrance will be skipped
                nvapiInitialized = false;
            }
        }

        private void Form1_FormClosed(object sender, FormClosedEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;

            if (nvapiHandle != IntPtr.Zero)
            {
                FreeLibrary(nvapiHandle);
                nvapiHandle = IntPtr.Zero;
            }
        }

        private void SetDigitalVibrance(string argument)
        {
            if (!nvapiInitialized)
            {
                return;
            }

            uint dvcValue;
            if (!uint.TryParse(argument, out dvcValue))
            {
                return;
            }

            if (dvcValue > 63) dvcValue = 63;

            var enumDisplayDelegate = Marshal.GetDelegateForFunctionPointer<NvAPI_EnumNvidiaDisplayHandleDelegate>(NvAPI_EnumNvidiaDisplayHandle);
            var setDVCDelegate = Marshal.GetDelegateForFunctionPointer<NvAPI_SetDVCLevelDelegate>(NvAPI_SetDVCLevel);
            var getDVCDelegate = Marshal.GetDelegateForFunctionPointer<NvAPI_GetDVCInfoDelegate>(NvAPI_GetDVCInfo);

            IntPtr[] displayHandles = new IntPtr[NVAPI_MAX_PHYSICAL_GPUS * NVAPI_MAX_DISPLAY_HEADS];
            uint displayCount = 0;
            for (uint i = 0; ; i++)
            {
                IntPtr displayHandle;
                int status = enumDisplayDelegate(i, out displayHandle);
                if (status != 0) // NVAPI_OK = 0
                    break;
                displayHandles[displayCount++] = displayHandle;
            }

            if (displayCount == 0)
            {
                return;
            }

            NV_DISPLAY_DVC_INFO dvcInfo = new NV_DISPLAY_DVC_INFO { version = NV_DISPLAY_DVC_INFO_VER };
            for (uint i = 0; i < displayCount; i++)
            {
                setDVCDelegate(displayHandles[i], 0, dvcValue);

                getDVCDelegate(displayHandles[i], 0, ref dvcInfo);
            }
        }

        private void CreateIniFileIfNotExists()
        {
            if (File.Exists(iniPath))
                return;

            try
            {
                string iniContent = @";Created by ChronoZaga
;https://github.com/ChronoZaga/Game-Mode

[GameMode]
SetButtonColors=1
LaunchGameSelector=1
SetWinGameMode=1
SetPowerPlan=1
SetDigitalVibrance=1
AdjustVolume=1
ToggleHDR=1
PlaySound=3.5

[DesktopMode]
SetButtonColors=1
SetPowerPlan=1
SetDigitalVibrance=1
AdjustVolume=1
ToggleHDR=1

[GameModeLaunchAlso]
C:\Program Files\Cheat Happens Aurora\Aurora.exe
C:\Program Files\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe
;C:\Windows\System32\taskmgr.exe
;C:\Program Files\Mozilla Firefox\firefox.exe
;C:\Program Files\Tools\Black Window.exe
;C:\Program Files\Intel\PresentMon\PresentMonApplication\PresentMon.exe
;C:\Program Files\TOOLS\NCP.bat
C:\Program Files\Corsair\Corsair iCUE5 Software\iCUE.exe

[DesktopModeLaunchAlso]
C:\Program Files\Tools\EZWinGet.exe
C:\Program Files\KeePass Password Safe 2\KeePass.exe
C:\Program Files\Microsoft OneDrive\OneDrive.vbs
;C:\Program Files\TOOLS\NCP.bat

[GameModeKillAlso]
olk
ms-teams
CiscoCollabHost
EZWinGet
OneDrive
KeePass

[DesktopModeKillAlso]
C:\Program Files\Cheat Happens Aurora\Aurora.exe
C:\Program Files\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe
taskmgr
Black Window
PresentMon
iCUE

[VibranceSettings]
GameVibe=12
DeskVibe=0

[GameSelectorFolders]
Call of Duty
Games
Steam

[GameSelectorExclusions]
3DMark
Steam
Steam Support Center
";

                File.WriteAllText(iniPath, iniContent);

                if (!File.Exists(iniPath))
                {
                    MessageBox.Show("Failed to create INI file at " + iniPath + ". The application will now close. Try running as Admin once.","Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Environment.Exit(0);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to create INI file at " + iniPath + ": " + ex.Message + " The application will now close. Try running as Admin once.","Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.Exit(0);
            }
        }

        private Dictionary<string, Dictionary<string, string>> ReadIniFile()
        {
            var settings = new Dictionary<string, Dictionary<string, string>>();
            var launchAlsoSettings = new Dictionary<string, List<string>>();
            var gameSelectorFolders = new List<string>();
            var gameSelectorExclusions = new List<string>();
            string currentSection = null;

            if (!File.Exists(iniPath))
            {
                MessageBox.Show("INI file not found: " + iniPath + ". The application will now close.","Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.Exit(0);
            }

            foreach (string line in File.ReadAllLines(iniPath))
            {
                string trimmedLine = line.Trim();
                if (string.IsNullOrEmpty(trimmedLine) || trimmedLine.StartsWith(";"))
                    continue;

                if (trimmedLine.StartsWith("[") && trimmedLine.EndsWith("]"))
                {
                    currentSection = trimmedLine.Substring(1, trimmedLine.Length - 2);
                    if (currentSection == "GameModeLaunchAlso" || currentSection == "DesktopModeLaunchAlso" || currentSection == "GameModeKillAlso" || currentSection == "DesktopModeKillAlso")
                    {
                        launchAlsoSettings[currentSection] = new List<string>();
                    }
                    else if (currentSection == "GameSelectorFolders" || currentSection == "GameSelectorExclusions")
                    {
                        if (currentSection == "GameSelectorFolders")
                            gameSelectorFolders = new List<string>();
                        else
                            gameSelectorExclusions = new List<string>();
                    }
                    else
                    {
                        settings[currentSection] = new Dictionary<string, string>();
                    }
                }
                else if (currentSection != null)
                {
                    if (currentSection == "GameModeLaunchAlso" || currentSection == "DesktopModeLaunchAlso" || currentSection == "GameModeKillAlso" || currentSection == "DesktopModeKillAlso")
                    {
                        if (!string.IsNullOrWhiteSpace(trimmedLine))
                        {
                            launchAlsoSettings[currentSection].Add(trimmedLine);
                        }
                    }
                    else if (currentSection == "GameSelectorFolders" || currentSection == "GameSelectorExclusions")
                    {
                        if (!string.IsNullOrWhiteSpace(trimmedLine))
                        {
                            if (currentSection == "GameSelectorFolders")
                                gameSelectorFolders.Add(trimmedLine);
                            else
                                gameSelectorExclusions.Add(trimmedLine);
                        }
                    }
                    else if (trimmedLine.Contains("="))
                    {
                        string[] parts = trimmedLine.Split(new[] { '=' }, 2);
                        string key = parts[0].Trim();
                        string value = parts[1].Trim();
                        settings[currentSection][key] = value;
                    }
                }
            }

            settings["GameModeLaunchAlso"] = launchAlsoSettings.ContainsKey("GameModeLaunchAlso")
                ? ToListDictionary(launchAlsoSettings["GameModeLaunchAlso"])
                : new Dictionary<string, string>();
            settings["DesktopModeLaunchAlso"] = launchAlsoSettings.ContainsKey("DesktopModeLaunchAlso")
                ? ToListDictionary(launchAlsoSettings["DesktopModeLaunchAlso"])
                : new Dictionary<string, string>();
            settings["GameModeKillAlso"] = launchAlsoSettings.ContainsKey("GameModeKillAlso")
                ? ToListDictionary(launchAlsoSettings["GameModeKillAlso"])
                : new Dictionary<string, string>();
            settings["DesktopModeKillAlso"] = launchAlsoSettings.ContainsKey("DesktopModeKillAlso")
                ? ToListDictionary(launchAlsoSettings["DesktopModeKillAlso"])
                : new Dictionary<string, string>();
            settings["GameSelectorFolders"] = ToListDictionary(gameSelectorFolders);
            settings["GameSelectorExclusions"] = ToListDictionary(gameSelectorExclusions);

            return settings;
        }

        // Convert an INI list section to a dictionary, ignoring duplicate entries
        private Dictionary<string, string> ToListDictionary(IEnumerable<string> entries)
        {
            return entries
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(entry => entry, _ => "1", StringComparer.OrdinalIgnoreCase);
        }

        // Parse an INI on/off value; accepts 1/0 as well as true/false
        private bool TryParseSetting(string value, out bool result)
        {
            string trimmed = value == null ? null : value.Trim();
            if (trimmed == "1")
            {
                result = true;
                return true;
            }
            if (trimmed == "0")
            {
                result = false;
                return true;
            }
            return bool.TryParse(trimmed, out result);
        }

        // Read an on/off step from an INI section; missing or unreadable values default to on
        private bool IsEnabled(Dictionary<string, string> section, string key)
        {
            string value;
            bool enabled;
            if (!section.TryGetValue(key, out value) || !TryParseSetting(value, out enabled))
                enabled = true;
            return enabled;
        }

        private static System.Drawing.Color GetWindowsAccentColor()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
            {
                if (key != null)
                {
                    object accentColor = key.GetValue("ColorizationColor");
                    if (accentColor != null)
                    {
                        uint color = (uint)(int)accentColor;
                        int a = (int)((color >> 24) & 0xFF);
                        int r = (int)((color >> 16) & 0xFF);
                        int g = (int)((color >> 8) & 0xFF);
                        int b = (int)(color & 0xFF);
                        return System.Drawing.Color.FromArgb(a, r, g, b);
                    }
                }
            }
            // Fallback to a default color
            return System.Drawing.SystemColors.Control;
        }

        // Turn on Settings > Gaming > Game Mode if it's off. Windows treats a missing value as on,
        // so the registry is only written when the option has been turned off
        private void EnableWindowsGameMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar", true))
                {
                    if (key == null)
                        return;

                    object value = key.GetValue("AutoGameModeEnabled");
                    if (value != null && !(value is int && (int)value == 1))
                        key.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord);
                }
            }
            catch
            {
                // Couldn't read or change the setting; carry on with the rest of the mode switch
            }
        }

        // Display configuration API, used to read the current HDR state
        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] byte[] paths, ref uint modeCount, [Out] byte[] modes, IntPtr topologyId);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] packet);

        private const uint QDC_ONLY_ACTIVE_PATHS = 2;
        private const int DISPLAYCONFIG_PATH_INFO_SIZE = 72;
        private const int DISPLAYCONFIG_MODE_INFO_SIZE = 64;

        // Returns true if HDR is on for any display, false if it is off, or null if it can't be determined
        private static bool? GetHdrState()
        {
            uint pathCount, modeCount;
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pathCount, out modeCount) != 0)
                return null;

            byte[] paths = new byte[pathCount * DISPLAYCONFIG_PATH_INFO_SIZE];
            byte[] modes = new byte[modeCount * DISPLAYCONFIG_MODE_INFO_SIZE];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
                return null;

            bool anySupported = false;
            for (int i = 0; i < pathCount; i++)
            {
                // The target's adapter ID (8 bytes) and ID (4 bytes) start 20 bytes into each path
                int target = i * DISPLAYCONFIG_PATH_INFO_SIZE + 20;

                // Windows 11 24H2+: type 15 reports HDR separately from wide color (bit 4 = supported, bit 5 = on)
                uint flags;
                bool supported, enabled;
                if (TryGetColorInfo(paths, target, 15, 36, out flags))
                {
                    supported = (flags & 0x10) != 0;
                    enabled = (flags & 0x20) != 0;
                }
                // Older Windows: type 9 (bit 0 = supported, bit 1 = on)
                else if (TryGetColorInfo(paths, target, 9, 32, out flags))
                {
                    supported = (flags & 0x1) != 0;
                    enabled = (flags & 0x2) != 0;
                }
                else
                {
                    continue;
                }

                if (supported && enabled)
                    return true;
                if (supported)
                    anySupported = true;
            }
            return anySupported ? (bool?)false : null;
        }

        private static bool TryGetColorInfo(byte[] paths, int target, int type, int size, out uint flags)
        {
            // Header: type, size, adapter ID, target ID (20 bytes), followed by the flags
            byte[] packet = new byte[size];
            BitConverter.GetBytes(type).CopyTo(packet, 0);
            BitConverter.GetBytes(size).CopyTo(packet, 4);
            Array.Copy(paths, target, packet, 8, 12);
            bool ok = DisplayConfigGetDeviceInfo(packet) == 0;
            flags = BitConverter.ToUInt32(packet, 20);
            return ok;
        }

        // Lit bulb when HDR is on for any display, dim bulb when it's off or not available
        private void UpdateHdrIcon()
        {
            System.Drawing.Bitmap image = GetHdrState() == true ? hdrOnImage : hdrOffImage;
            if (btnToggleHDR.Image != image)
                btnToggleHDR.Image = image;
        }

        // Windows takes a moment to switch HDR, so check until the state changes (5 seconds at most)
        private void HdrTimer_Tick(object sender, EventArgs e)
        {
            UpdateHdrIcon();

            bool? state = GetHdrState();
            hdrChecksLeft--;
            if (hdrChecksLeft <= 0 || (state != null && state != hdrStateBeforeToggle))
                hdrTimer.Stop();
        }

        private void SimulateWinAltB()
        {
            hdrStateBeforeToggle = GetHdrState();

            keybd_event(VK_LWIN, 0, 0, 0);
            keybd_event(VK_MENU, 0, 0, 0);
            keybd_event(VK_B, 0, 0, 0);
            System.Threading.Thread.Sleep(50); // Brief delay to ensure key press registers
            keybd_event(VK_B, 0, KEYEVENTF_KEYUP, 0);
            keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, 0);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, 0);
            System.Threading.Thread.Sleep(50); // Brief delay to ensure toggle completes

            hdrChecksLeft = 10;
            hdrTimer.Start();
        }

        // Toggle HDR only if it isn't already in the wanted state; if the state is unknown, toggle anyway
        private void SetHdr(bool enable)
        {
            if (GetHdrState() != enable)
                SimulateWinAltB();
        }

        // Launch each program that exists; one failing (or a declined UAC prompt) doesn't stop the rest
        private void LaunchPrograms(IEnumerable<string> programPaths)
        {
            foreach (var exePath in programPaths)
            {
                if (!File.Exists(exePath))
                    continue;

                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        WorkingDirectory = Path.GetDirectoryName(exePath), // Keep logs out of GameMode.exe's folder
                        UseShellExecute = true
                    });
                }
                catch
                {
                    // ignore individual failures
                }
            }
        }

        private string RemoveTrademarkSymbols(string input)
        {
            if (string.IsNullOrEmpty(input))
                return input;
            return input.Replace("\u2122", "").Replace("\u00AE", "");
        }

        // Kill processes specified in the INI (section keys are the process names or full paths)
        private void KillProcessesFromSettings(Dictionary<string, Dictionary<string, string>> settings, string sectionKey)
        {
            if (settings == null || !settings.ContainsKey(sectionKey))
                return;

            foreach (var rawEntry in settings[sectionKey].Keys)
            {
                if (string.IsNullOrWhiteSpace(rawEntry))
                    continue;

                string entry = rawEntry.Trim().Trim('"');

                string imageName = entry;
                if (entry.IndexOfAny(new[] { '\\', ':' }) >= 0)
                {
                    imageName = Path.GetFileName(entry);
                }

                if (string.IsNullOrWhiteSpace(imageName))
                    continue;

                // Derive process name without extension for Process.GetProcessesByName
                string procName = Path.GetFileNameWithoutExtension(imageName);

                // taskkill /IM needs the full image name, so add .exe when the entry has no extension
                if (string.IsNullOrEmpty(Path.GetExtension(imageName)))
                    imageName += ".exe";

                try
                {
                    bool anyKilled = false;

                    try
                    {
                        var processes = Process.GetProcessesByName(procName);
                        foreach (var p in processes)
                        {
                            try
                            {
                                p.Kill();
                                anyKilled = true;
                            }
                            catch
                            {
                                // ignore individual failures
                            }
                        }
                    }
                    catch
                    {
                        // ignore enumeration errors
                    }

                    // If none matched, fallback to taskkill (/IM expects the image name, including extension)
                    if (!anyKilled)
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo
                            {
                                FileName = "taskkill",
                                Arguments = "/IM \"" + imageName + "\" /F",
                                CreateNoWindow = true,
                                UseShellExecute = false,
                                WindowStyle = ProcessWindowStyle.Hidden
                            };
                            Process.Start(psi);
                        }
                        catch
                        {
                            // ignore taskkill failures
                        }
                    }
                }
                catch
                {
                    // swallow any unexpected exceptions to avoid interrupting mode switching
                }
            }
        }

        private void LaunchGameSelector()
        {
            // Only one selector at a time; bring the open one forward instead
            if (gameSelector != null)
            {
                gameSelector.Activate();
                return;
            }

            var settings = ReadIniFile();
            var gameSelectorFolders = settings.ContainsKey("GameSelectorFolders")
                ? settings["GameSelectorFolders"].Keys.ToList()
                : new List<string>();
            var gameSelectorExclusions = settings.ContainsKey("GameSelectorExclusions")
                ? settings["GameSelectorExclusions"].Keys.ToList()
                : new List<string>();

            string commonStartMenu = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
            string userStartMenu = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            var paths = new List<string>();
            foreach (string folder in gameSelectorFolders)
            {
                paths.Add(Path.Combine(commonStartMenu, "Programs", folder));
                paths.Add(Path.Combine(userStartMenu, @"Microsoft\Windows\Start Menu\Programs", folder));
            }

            var games = paths
                .Where(Directory.Exists)
                .SelectMany(path => Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                .Where(IsGameShortcut)
                .Select(file => new
                {
                    BaseName = RemoveTrademarkSymbols(Path.GetFileNameWithoutExtension(file)).ToUpperInvariant(),
                    FullName = file
                })
                .Where(g => !gameSelectorExclusions.Contains(g.BaseName, StringComparer.OrdinalIgnoreCase))
                .Select(g => new
                {
                    g.BaseName,
                    g.FullName,
                    SortName = GetSortName(g.BaseName)
                })
                .OrderBy(g => g.SortName)
                .GroupBy(g => g.BaseName)
                .Select(g => g.First()) // Remove duplicates by BaseName
                .ToList();

            if (!games.Any())
            {
                return;
            }

            Form selectorForm = new Form();
            selectorForm.SuspendLayout();

            selectorForm.ShowIcon = false;
            selectorForm.Padding = new Padding(Dpi(8));
            selectorForm.Font = this.Font;
            selectorForm.Text = "Choose a Game";
            selectorForm.Size = new System.Drawing.Size(Dpi(300), Dpi(400));
            selectorForm.StartPosition = FormStartPosition.Manual;

            // Position off-screen first so any initial drawing is not visible
            selectorForm.Location = new System.Drawing.Point(-10000, -10000);

            selectorForm.FormBorderStyle = FormBorderStyle.FixedSingle;
            selectorForm.MaximizeBox = false;
            selectorForm.MinimizeBox = false;

            GameList listBox = new GameList
            {
                Font = new System.Drawing.Font(this.Font.FontFamily, 10F), // A little bigger than the buttons
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None, // The panel around it draws the rounded border
                SelectionMode = SelectionMode.One
            };

            RoundPanel listPanel = new RoundPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(Dpi(5)),
                CornerRadius = Dpi(8)
            };
            listBox.ItemHeight = listBox.Font.Height + Dpi(4);
            listPanel.Controls.Add(listBox);

            listBox.BeginUpdate();
            foreach (var game in games)
            {
                listBox.Items.Add(new { Display = game.BaseName, Path = game.FullName });
            }
            listBox.DisplayMember = "Display";
            listBox.EndUpdate();

            Button okButton = new RoundButton
            {
                CornerRadius = Dpi(8),
                Text = "OK",
                Dock = DockStyle.Bottom,
                Height = Dpi(30)
            };
            okButton.Click += (s, e) =>
            {
                if (listBox.SelectedItem != null)
                {
                    var selected = listBox.SelectedItem as dynamic;
                    ProcessStartInfo startInfo = new ProcessStartInfo
                    {
                        FileName = selected.Path,
                        WorkingDirectory = Path.GetDirectoryName((string)selected.Path),
                        UseShellExecute = true
                    };
                    try
                    {
                        Process.Start(startInfo);
                    }
                    catch (System.ComponentModel.Win32Exception ex)
                    {
                        // Leave the selector open so another game can be picked; stay quiet if the UAC prompt was declined
                        if (ex.NativeErrorCode != ERROR_CANCELLED)
                            MessageBox.Show(selectorForm, "Couldn't launch the game: " + ex.Message, "Game Mode", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    selectorForm.Close();
                }
            };

            Button cancelButton = new RoundButton
            {
                CornerRadius = Dpi(8),
                Text = "Cancel",
                Dock = DockStyle.Bottom,
                Height = Dpi(30)
            };
            cancelButton.Click += (s, e) => selectorForm.Close();

            selectorForm.Controls.Add(listPanel);
            selectorForm.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = Dpi(8) }); // Gap
            selectorForm.Controls.Add(okButton);
            selectorForm.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = Dpi(6) }); // Gap
            selectorForm.Controls.Add(cancelButton);

            // Fit the window to the longest title and the number of games, up to half of the screen each way
            var screenArea = Screen.PrimaryScreen.WorkingArea;
            int neededWidth = listBox.GetFullWidth() + listPanel.Padding.Horizontal + selectorForm.Padding.Horizontal +
                selectorForm.Width - selectorForm.ClientSize.Width;
            int neededHeight = Math.Max(listBox.Items.Count, 5) * listBox.ItemHeight + listPanel.Padding.Vertical +
                okButton.Height + cancelButton.Height + Dpi(8) + Dpi(6) + selectorForm.Padding.Vertical +
                selectorForm.Height - selectorForm.ClientSize.Height;
            selectorForm.Size = new System.Drawing.Size(
                Math.Min(Math.Max(selectorForm.Width, neededWidth), screenArea.Width / 2),
                Math.Min(neededHeight, screenArea.Height / 2));

            selectorForm.ResumeLayout(false);
            selectorForm.PerformLayout();

            selectorForm.FormClosed += (s, e) =>
            {
                gameSelector = null;
                selectorForm.Dispose();
            };

            selectorForm.Shown += (s, e) =>
            {
                selectorForm.Refresh();
                listBox.Refresh();
                okButton.Refresh();
                cancelButton.Refresh();

                // Move onscreen only after the first paint has already happened off-screen
                var screen = Screen.PrimaryScreen.WorkingArea;
                selectorForm.Location = new System.Drawing.Point(screen.Width - selectorForm.Width, 0);
            };

            gameSelector = selectorForm;
            ApplySelectorTheme(selectorForm, IsDarkMode());
            selectorForm.Show();
        }

        // Only list launchable shortcuts; skip hidden/system files (desktop.ini) and uninstallers
        private bool IsGameShortcut(string file)
        {
            string extension = Path.GetExtension(file);
            if (!string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".url", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".appref-ms", StringComparison.OrdinalIgnoreCase))
                return false;

            try
            {
                FileAttributes attributes = File.GetAttributes(file);
                if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                    return false;
            }
            catch
            {
                return false;
            }

            return !Path.GetFileNameWithoutExtension(file).StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase);
        }

        private string GetSortName(string baseName)
        {
            string[] words = baseName.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1 && (string.Equals(words[0], "A", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(words[0], "The", StringComparison.OrdinalIgnoreCase)))
            {
                return string.Join(" ", words.Skip(1));
            }
            return baseName;
        }

        // Default wait before the Game Mode sound, used when PlaySound is missing or unreadable
        private const double DefaultSoundDelaySeconds = 3.5;

        // Read PlaySound as the number of seconds to wait before playing the sound; 0 (or false) = no sound
        private double GetSoundDelaySeconds(Dictionary<string, string> section)
        {
            string value;
            if (!section.TryGetValue("PlaySound", out value))
                return DefaultSoundDelaySeconds;

            double seconds;
            if (double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds))
                return seconds > 0 ? seconds : 0;

            bool enabled;
            if (bool.TryParse(value.Trim(), out enabled) && !enabled)
                return 0;

            return DefaultSoundDelaySeconds;
        }

        private void PlayGameModeSoundAsync(double delaySeconds)
        {
            // Cap the wait so a huge INI value can't overflow Thread.Sleep
            int delayMs = (int)Math.Min(delaySeconds * 1000, int.MaxValue);

            Task.Run(() =>
            {
                System.Threading.Thread.Sleep(delayMs);

                // Play the embedded wav straight from the resource stream (runs on this background thread)
                using (Stream resourceStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Game_Mode.gamemode.wav"))
                {
                    if (resourceStream == null)
                        return;

                    using (var player = new System.Media.SoundPlayer(resourceStream))
                    {
                        player.PlaySync();
                    }
                }
            });
        }

        private void BtnGameMode_Click(object sender, EventArgs e)
        {
            UpdateHdrIcon();

            var settings = ReadIniFile();
            var gameModeSettings = settings.ContainsKey("GameMode") ? settings["GameMode"] : new Dictionary<string, string>();
            var vibranceSettings = settings.ContainsKey("VibranceSettings") ? settings["VibranceSettings"] : new Dictionary<string, string>();

            if (IsEnabled(gameModeSettings, "SetButtonColors"))
            {
                activeButton = btnGameMode;
                ApplyButtonColors(IsDarkMode());
            }

            KillProcessesFromSettings(settings, "GameModeKillAlso");

            if (IsEnabled(gameModeSettings, "LaunchGameSelector"))
            {
                LaunchGameSelector();
            }

            // Make sure the Game Mode option in Windows Settings is on
            if (IsEnabled(gameModeSettings, "SetWinGameMode"))
            {
                EnableWindowsGameMode();
            }

            // Set high performance power plan silently
            if (IsEnabled(gameModeSettings, "SetPowerPlan"))
            {
                ProcessStartInfo powerPlanInfo = new ProcessStartInfo
                {
                    FileName = "powercfg",
                    Arguments = "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(powerPlanInfo);
            }

            if (IsEnabled(gameModeSettings, "SetDigitalVibrance"))
            {
                string gameVibe = vibranceSettings.ContainsKey("GameVibe") ? vibranceSettings["GameVibe"] : "0";
                SetDigitalVibrance(gameVibe);
            }

            if (IsEnabled(gameModeSettings, "AdjustVolume"))
            {
                for (int i = 0; i < 50; i++)
                {
                    keybd_event(VK_VOLUME_UP, 0, 0, 0);
                    keybd_event(VK_VOLUME_UP, 0, KEYEVENTF_KEYUP, 0);
                }
            }

            if (IsEnabled(gameModeSettings, "ToggleHDR"))
            {
                SetHdr(true);
            }

            var gameModeLaunchAlso = settings.ContainsKey("GameModeLaunchAlso") ? settings["GameModeLaunchAlso"] : new Dictionary<string, string>();
            LaunchPrograms(gameModeLaunchAlso.Keys);

            // Play embedded gamemode.wav after the PlaySound delay (in seconds) without blocking the UI thread; 0 = no sound
            double soundDelay = GetSoundDelaySeconds(gameModeSettings);
            if (soundDelay > 0)
            {
                PlayGameModeSoundAsync(soundDelay);
            }
        }

        private void BtnDesktopMode_Click(object sender, EventArgs e)
        {
            UpdateHdrIcon();

            var settings = ReadIniFile();
            var desktopModeSettings = settings.ContainsKey("DesktopMode") ? settings["DesktopMode"] : new Dictionary<string, string>();
            var vibranceSettings = settings.ContainsKey("VibranceSettings") ? settings["VibranceSettings"] : new Dictionary<string, string>();

            if (IsEnabled(desktopModeSettings, "SetButtonColors"))
            {
                activeButton = btnDesktopMode;
                ApplyButtonColors(IsDarkMode());
            }

            KillProcessesFromSettings(settings, "DesktopModeKillAlso");

            // Set balanced power plan silently
            if (IsEnabled(desktopModeSettings, "SetPowerPlan"))
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = "powercfg",
                    Arguments = "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(startInfo);
            }

            if (IsEnabled(desktopModeSettings, "SetDigitalVibrance"))
            {
                string deskVibe = vibranceSettings.ContainsKey("DeskVibe") ? vibranceSettings["DeskVibe"] : "0";
                SetDigitalVibrance(deskVibe);
            }

            if (IsEnabled(desktopModeSettings, "AdjustVolume"))
            {
                for (int i = 0; i < 50; i++)
                {
                    keybd_event(VK_VOLUME_DOWN, 0, 0, 0);
                    keybd_event(VK_VOLUME_DOWN, 0, KEYEVENTF_KEYUP, 0);
                }
            }

            if (IsEnabled(desktopModeSettings, "ToggleHDR"))
            {
                SetHdr(false);
            }

            var desktopModeLaunchAlso = settings.ContainsKey("DesktopModeLaunchAlso") ? settings["DesktopModeLaunchAlso"] : new Dictionary<string, string>();
            LaunchPrograms(desktopModeLaunchAlso.Keys);
        }

        private void BtnToggleHDR_Click(object sender, EventArgs e)
        {
            SimulateWinAltB();
        }

        private void BtnSettings_Click(object sender, EventArgs e)
        {
            UpdateHdrIcon();

            if (File.Exists(iniPath))
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = "notepad.exe",
                    Arguments = "\"" + iniPath + "\"",
                    UseShellExecute = true,
                    Verb = "runas"
                };
                try
                {
                    Process.Start(startInfo);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // User declined the UAC prompt
                }
            }
        }

        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.btnGameMode = new RoundButton();
            this.btnDesktopMode = new RoundButton();
            this.btnToggleHDR = new RoundButton();
            this.btnSettings = new System.Windows.Forms.Button();
            this.toolTip = new System.Windows.Forms.ToolTip(this.components);
            this.SuspendLayout();
            this.btnGameMode.Location = new System.Drawing.Point(15, 30);
            this.btnGameMode.Name = "btnGameMode";
            this.btnGameMode.Size = new System.Drawing.Size(120, 100);
            this.btnGameMode.TabIndex = 0;
            this.btnGameMode.Text = "";
            this.btnGameMode.UseVisualStyleBackColor = true;
            this.btnGameMode.Image = LoadWindowsIconAsBitmap("DDORes.dll", 2207, Dpi(120), Dpi(100));
            this.btnGameMode.ImageAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this.btnGameMode.Click += new System.EventHandler(this.BtnGameMode_Click);
            this.toolTip.SetToolTip(this.btnGameMode, "Game Mode");
            this.btnDesktopMode.Location = new System.Drawing.Point(150, 30);
            this.btnDesktopMode.Name = "btnDesktopMode";
            this.btnDesktopMode.Size = new System.Drawing.Size(120, 100);
            this.btnDesktopMode.TabIndex = 1;
            this.btnDesktopMode.Text = "";
            this.btnDesktopMode.UseVisualStyleBackColor = true;
            this.btnDesktopMode.Image = LoadWindowsIconAsBitmap("imageres.dll", 110, Dpi(120), Dpi(100));
            this.btnDesktopMode.ImageAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this.btnDesktopMode.Click += new System.EventHandler(this.BtnDesktopMode_Click);
            this.toolTip.SetToolTip(this.btnDesktopMode, "Desktop Mode");
            this.btnToggleHDR.Location = new System.Drawing.Point(127, 140);
            this.btnToggleHDR.Name = "btnToggleHDR";
            this.btnToggleHDR.Size = new System.Drawing.Size(30, 30);
            this.btnToggleHDR.TabIndex = 2;
            this.btnToggleHDR.Text = "";
            this.btnToggleHDR.UseVisualStyleBackColor = true;
            this.hdrOnImage = LoadWindowsIconAsBitmap("wscui.cpl", 5005, Dpi(24), Dpi(24)); // Light bulb
            this.hdrOffImage = MakeDimmedIcon(this.hdrOnImage);
            this.btnToggleHDR.Image = this.hdrOffImage;
            this.btnToggleHDR.ImageAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this.btnToggleHDR.Click += new System.EventHandler(this.BtnToggleHDR_Click);
            this.toolTip.SetToolTip(this.btnToggleHDR, "Toggle HDR");
            this.btnSettings.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnSettings.FlatAppearance.BorderSize = 0;
            this.btnSettings.FlatAppearance.MouseOverBackColor = System.Drawing.Color.Transparent;
            this.btnSettings.FlatAppearance.MouseDownBackColor = System.Drawing.Color.Transparent;
            this.btnSettings.Location = new System.Drawing.Point(254, 161);
            this.btnSettings.Name = "btnSettings";
            this.btnSettings.Size = new System.Drawing.Size(30, 30);
            this.btnSettings.TabIndex = 3;
            this.btnSettings.Text = "";
            this.btnSettings.UseVisualStyleBackColor = true;
            this.btnSettings.Image = LoadWindowsIconAsBitmap("shell32.dll", 16826, Dpi(16), Dpi(16));
            this.btnSettings.ImageAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this.btnSettings.Click += new System.EventHandler(this.BtnSettings_Click);
            this.toolTip.SetToolTip(this.btnSettings, "Settings");
            this.toolTip.AutoPopDelay = 5000;
            this.toolTip.InitialDelay = 500;
            this.toolTip.ReshowDelay = 100;
            // The .NET Framework default font, set here because modern .NET defaults to a larger one
            this.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25F);
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(284, 191);
            this.Controls.Add(this.btnSettings);
            this.Controls.Add(this.btnToggleHDR);
            this.Controls.Add(this.btnDesktopMode);
            this.Controls.Add(this.btnGameMode);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowIcon = false;
            this.ShowInTaskbar = true;
            this.Name = "Form1";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "Game Mode";
            this.ResumeLayout(false);
        }

        #endregion

        private RoundButton btnGameMode;
        private RoundButton btnDesktopMode;
        private RoundButton btnToggleHDR;
        private System.Windows.Forms.Button btnSettings;
        private System.Windows.Forms.ToolTip toolTip;

        // Windows resource API, used to read icons out of the Windows icon files
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, uint dwFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindResource(IntPtr hModule, IntPtr lpName, IntPtr lpType);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LoadResource(IntPtr hModule, IntPtr hResInfo);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LockResource(IntPtr hResData);

        [DllImport("kernel32.dll")]
        private static extern uint SizeofResource(IntPtr hModule, IntPtr hResInfo);

        private const uint LOAD_LIBRARY_AS_DATAFILE = 0x2;
        private const uint LOAD_LIBRARY_AS_IMAGE_RESOURCE = 0x20;
        private const int RT_ICON = 3;
        private const int RT_GROUP_ICON = 14;

        private static byte[] ReadResource(IntPtr module, int id, int type)
        {
            IntPtr info = FindResource(module, (IntPtr)id, (IntPtr)type);
            if (info == IntPtr.Zero)
                throw new Exception("Resource " + id + " not found");

            byte[] data = new byte[SizeofResource(module, info)];
            Marshal.Copy(LockResource(LoadResource(module, info)), data, 0, data.Length);
            return data;
        }

        // Read an icon, with all of its sizes, from a file in System32 and return it in ICO file format
        private static byte[] ReadWindowsIcon(string fileName, int iconId)
        {
            string path = Path.Combine(Environment.SystemDirectory, fileName);
            IntPtr module = LoadLibraryEx(path, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE);
            if (module == IntPtr.Zero)
                throw new Exception("Cannot load " + path);

            try
            {
                byte[] group = ReadResource(module, iconId, RT_GROUP_ICON);
                int count = BitConverter.ToUInt16(group, 4);
                byte[][] images = new byte[count][];
                for (int i = 0; i < count; i++)
                    images[i] = ReadResource(module, BitConverter.ToUInt16(group, 6 + i * 14 + 12), RT_ICON);

                using (var ms = new MemoryStream())
                using (var writer = new BinaryWriter(ms))
                {
                    writer.Write((ushort)0);
                    writer.Write((ushort)1);
                    writer.Write((ushort)count);
                    int offset = 6 + 16 * count;
                    for (int i = 0; i < count; i++)
                    {
                        writer.Write(group, 6 + i * 14, 8);
                        writer.Write((uint)images[i].Length);
                        writer.Write((uint)offset);
                        offset += images[i].Length;
                    }
                    foreach (byte[] image in images)
                        writer.Write(image);
                    writer.Flush();
                    return ms.ToArray();
                }
            }
            finally
            {
                FreeLibrary(module);
            }
        }

        private System.Drawing.Bitmap LoadWindowsIconAsBitmap(string fileName, int iconId, int targetWidth, int targetHeight)
        {
            try
            {
                byte[] icoData = ReadWindowsIcon(fileName, iconId);

                // Get the sharpest image in the icon for the target size
                using (var originalBitmap = GetBestIcoFrame(icoData, Math.Max(targetWidth, targetHeight)))
                {
                    // Calculate scaling to fit within target dimensions while preserving aspect ratio
                    float aspectRatio = (float)originalBitmap.Width / originalBitmap.Height;
                    int newWidth, newHeight;
                    if (aspectRatio > (float)targetWidth / targetHeight)
                    {
                        newWidth = targetWidth;
                        newHeight = (int)(targetWidth / aspectRatio);
                    }
                    else
                    {
                        newHeight = targetHeight;
                        newWidth = (int)(targetHeight * aspectRatio);
                    }

                    var scaledBitmap = new System.Drawing.Bitmap(newWidth, newHeight);
                    using (var graphics = System.Drawing.Graphics.FromImage(scaledBitmap))
                    {
                        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        graphics.DrawImage(originalBitmap, 0, 0, newWidth, newHeight);
                    }
                    return scaledBitmap;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Error loading icon " + iconId + " from " + fileName + ": " + ex.Message);
                return null;
            }
        }

        // Pick the smallest image in the ICO that is at least neededSize (or the largest if none are),
        // decoding PNG-compressed frames directly since System.Drawing.Icon skips them
        private System.Drawing.Bitmap GetBestIcoFrame(byte[] icoData, int neededSize)
        {
            int count = BitConverter.ToUInt16(icoData, 4);
            int best = -1, bestSize = 0;
            for (int i = 0; i < count; i++)
            {
                int size = icoData[6 + i * 16];
                if (size == 0) size = 256;
                bool bestTooSmall = bestSize < neededSize;
                if (best < 0 ||
                    (bestTooSmall && size > bestSize) ||
                    (!bestTooSmall && size >= neededSize && size < bestSize))
                {
                    best = i;
                    bestSize = size;
                }
            }

            int length = (int)BitConverter.ToUInt32(icoData, 6 + best * 16 + 8);
            int offset = (int)BitConverter.ToUInt32(icoData, 6 + best * 16 + 12);

            // PNG signature
            if (icoData[offset] == 0x89 && icoData[offset + 1] == 0x50 && icoData[offset + 2] == 0x4E && icoData[offset + 3] == 0x47)
            {
                using (var pngStream = new MemoryStream(icoData, offset, length))
                using (var png = new System.Drawing.Bitmap(pngStream))
                {
                    return new System.Drawing.Bitmap(png);
                }
            }

            using (var icon = new System.Drawing.Icon(new MemoryStream(icoData), bestSize, bestSize))
            {
                return icon.ToBitmap();
            }
        }

        // Dim gray copy of an icon, used for the "off" light bulb
        private static System.Drawing.Bitmap MakeDimmedIcon(System.Drawing.Bitmap source)
        {
            if (source == null)
                return null;

            var gray = new System.Drawing.Imaging.ColorMatrix(new float[][]
            {
                new float[] { 0.18f, 0.18f, 0.18f, 0, 0 },
                new float[] { 0.35f, 0.35f, 0.35f, 0, 0 },
                new float[] { 0.07f, 0.07f, 0.07f, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 },
                new float[] { 0, 0, 0, 0, 1 }
            });

            var dimmed = new System.Drawing.Bitmap(source.Width, source.Height);
            using (var graphics = System.Drawing.Graphics.FromImage(dimmed))
            using (var attributes = new System.Drawing.Imaging.ImageAttributes())
            {
                attributes.SetColorMatrix(gray);
                graphics.DrawImage(source, new System.Drawing.Rectangle(0, 0, source.Width, source.Height),
                    0, 0, source.Width, source.Height, System.Drawing.GraphicsUnit.Pixel, attributes);
            }
            return dimmed;
        }
    }

    // Button with rounded corners, drawn here because Windows Forms buttons are always square
    internal sealed class RoundButton : Button
    {
        public int CornerRadius = 8;
        public System.Drawing.Color BorderColor;
        public System.Drawing.Color HoverColor;
        public System.Drawing.Color PressedColor;

        private bool hovered;
        private bool pressed;

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            pressed = e.Button == MouseButtons.Left;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            pressed = false;
            Invalidate();
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            System.Drawing.Graphics g = e.Graphics;
            System.Drawing.Color fill = pressed ? PressedColor : hovered ? HoverColor : BackColor;
            RoundedShape.Draw(g, this, CornerRadius, fill, BorderColor);

            if (Image != null)
                g.DrawImage(Image, (Width - Image.Width) / 2, (Height - Image.Height) / 2, Image.Width, Image.Height);

            if (!string.IsNullOrEmpty(Text))
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // Keyboard focus outline
            if (Focused && ShowFocusCues)
            {
                using (var path = RoundedShape.CreatePath(this, 3, Math.Max(1, CornerRadius - 3)))
                using (var pen = new System.Drawing.Pen(ForeColor))
                {
                    g.DrawPath(pen, path);
                }
            }
        }
    }

    // Panel with a rounded border, used around the game list
    internal sealed class RoundPanel : Panel
    {
        public int CornerRadius = 8;
        public System.Drawing.Color BorderColor;

        public RoundPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RoundedShape.Draw(e.Graphics, this, CornerRadius, BackColor, BorderColor);
        }
    }

    // List that shows the selected game in the accent color instead of highlighting the row
    internal sealed class GameList : ListBox
    {
        public System.Drawing.Color SelectedColor;

        private const TextFormatFlags TextFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

        public GameList()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
        }

        // Width needed to show every title in full, with room for the scroll bar
        public int GetFullWidth()
        {
            int width = 0;
            foreach (object item in Items)
            {
                var size = TextRenderer.MeasureText(GetItemText(item), Font, new System.Drawing.Size(int.MaxValue, int.MaxValue), TextFlags);
                width = Math.Max(width, size.Width);
            }
            return width + SystemInformation.VerticalScrollBarWidth;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0)
                return;

            using (var brush = new System.Drawing.SolidBrush(BackColor))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            bool selected = (e.State & DrawItemState.Selected) != 0;
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, e.Bounds, selected ? SelectedColor : ForeColor, TextFlags);
        }
    }

    internal static class RoundedShape
    {
        // Fill a control with a rounded, bordered box; the corners outside it match the parent
        public static void Draw(System.Drawing.Graphics g, Control control, int radius, System.Drawing.Color fill, System.Drawing.Color border)
        {
            g.Clear(control.Parent != null ? control.Parent.BackColor : control.BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            using (var path = CreatePath(control, 0, radius))
            using (var brush = new System.Drawing.SolidBrush(fill))
            using (var pen = new System.Drawing.Pen(border))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }

        public static System.Drawing.Drawing2D.GraphicsPath CreatePath(Control control, int inset, int radius)
        {
            int size = radius * 2;
            int right = control.Width - 1 - inset;
            int bottom = control.Height - 1 - inset;

            var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(inset, inset, size, size, 180, 90);
            path.AddArc(right - size, inset, size, size, 270, 90);
            path.AddArc(right - size, bottom - size, size, size, 0, 90);
            path.AddArc(inset, bottom - size, size, size, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
