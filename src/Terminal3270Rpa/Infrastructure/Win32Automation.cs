using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Terminal3270Rpa.Infrastructure;

public sealed record WindowInfo(IntPtr Handle, string Title)
{
    public bool IsMinimized => Win32Automation.IsWindowMinimized(Handle);

    public bool Activate() => Win32Automation.ActivateWindow(Handle);

    public bool Maximize() => Win32Automation.MaximizeWindow(Handle);

    public bool Minimize() => Win32Automation.MinimizeWindow(Handle);

    public bool Equals(WindowInfo? other) => other is not null && Handle == other.Handle;

    public override int GetHashCode() => Handle.GetHashCode();
}

public static class Win32Automation
{
    public const ushort VkTab = 0x09;
    public const ushort VkReturn = 0x0D;
    public const ushort VkMenu = 0x12; // Alt
    public const ushort VkSpace = 0x20;
    public const ushort VkX = 0x58;
    public const ushort VkF5 = 0x74;

    private const int SwMaximize = 3;
    private const int SwMinimize = 6;
    private const int SwRestore = 9;

    private const uint InputKeyboard = 1;
    private const uint KeyEventFKeyUp = 0x0002;
    private const uint KeyEventFUnicode = 0x0004;

    private const uint WmActivate = 0x0006;
    private const uint WmSetFocus = 0x0007;
    private const uint WmClose = 0x0010;
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WaActive = 1;
    private const uint MapVkToVsc = 0;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    public static List<WindowInfo> GetAllWindows()
    {
        var result = new List<WindowInfo>();
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
            {
                return true;
            }

            var title = GetWindowTitle(hWnd);
            if (!string.IsNullOrWhiteSpace(title))
            {
                result.Add(new WindowInfo(hWnd, title));
            }

            return true;
        }, IntPtr.Zero);

        return result;
    }

    public static WindowInfo? GetActiveWindow()
    {
        var hWnd = GetForegroundWindow();
        if (hWnd == IntPtr.Zero)
        {
            return null;
        }

        return new WindowInfo(hWnd, GetWindowTitle(hWnd));
    }

    public static WindowInfo? FindWindowBySubstring(string term)
    {
        return GetAllWindows().FirstOrDefault(w =>
            w.Title.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    public static WindowInfo? FindWindowByRegex(string pattern)
    {
        var regex = new Regex(pattern, RegexOptions.IgnoreCase);
        return GetAllWindows().FirstOrDefault(w => regex.IsMatch(w.Title));
    }

    public static string GetWindowTitle(IntPtr hWnd)
    {
        int length = GetWindowTextLength(hWnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder(length + 1);
        _ = GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static bool IsWindowMinimized(IntPtr hWnd) => IsIconic(hWnd);

    public static bool IsWindowOpen(IntPtr hWnd) => hWnd != IntPtr.Zero && IsWindow(hWnd);

    public static int GetWindowProcessId(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero)
        {
            return 0;
        }

        _ = GetWindowThreadProcessId(hWnd, out uint pid);
        return (int)pid;
    }

    /// <summary>
    /// Fecha todas as janelas e processos Java pertencentes à interface do IBM Host On-Demand (HOD).
    /// </summary>
    public static int CloseAllHodInterfaces(IEnumerable<int>? knownProcessIds = null)
    {
        string[] hodTitleTerms =
        [
            "TERMINAL 3270",
            "3270 TERMINAL",
            "IBM 3270",
            "IMPRESSORA 3270",
            "HOST ON-DEMAND",
            "PAINEL DE CONTROLE",
            "INICIANDO APLICATIVO",
            "ADVERTÊNCIA DE SEGURANÇA"
        ];

        string[] javaProcessNames = ["javaw", "java", "jp2launcher"];

        var targetPids = new HashSet<int>();
        if (knownProcessIds is not null)
        {
            foreach (var pid in knownProcessIds.Where(p => p > 0))
            {
                targetPids.Add(pid);
            }
        }

        var hodWindows = new List<WindowInfo>();
        foreach (var win in GetAllWindows())
        {
            bool titleMatches = hodTitleTerms.Any(t =>
                win.Title.Contains(t, StringComparison.OrdinalIgnoreCase));

            if (!titleMatches)
            {
                continue;
            }

            int pid = GetWindowProcessId(win.Handle);
            if (pid <= 0)
            {
                continue;
            }

            // Garante que "Painel de Controle" só seja fechado se pertencer a um processo Java (HOD)
            bool isExplicit3270 = win.Title.Contains("3270", StringComparison.OrdinalIgnoreCase)
                || win.Title.Contains("HOST ON-DEMAND", StringComparison.OrdinalIgnoreCase);

            bool isJavaProcess = false;
            try
            {
                using var proc = Process.GetProcessById(pid);
                isJavaProcess = javaProcessNames.Any(n =>
                    proc.ProcessName.Equals(n, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                continue;
            }

            if (isExplicit3270 || isJavaProcess)
            {
                hodWindows.Add(win);
                targetPids.Add(pid);
            }
        }

        // 1. Tenta fechamento gracioso via WM_CLOSE
        foreach (var win in hodWindows)
        {
            AppLogger.Info($"Fechando janela HOD: '{win.Title}'");
            PostMessage(win.Handle, WmClose, IntPtr.Zero, IntPtr.Zero);
        }

        if (hodWindows.Count > 0)
        {
            Thread.Sleep(800);
        }

        // 2. Encerra os processos Java/HOD restantes para garantir que toda a interface feche
        int closedCount = 0;
        foreach (var pid in targetPids)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (!proc.HasExited)
                {
                    AppLogger.Info($"Encerrando processo HOD ({proc.ProcessName}, PID {pid}).");
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(3000);
                    closedCount++;
                }
            }
            catch (ArgumentException)
            {
                // Processo já encerrado pelo WM_CLOSE
                closedCount++;
            }
            catch (Exception ex)
            {
                AppLogger.Warning($"Não foi possível encerrar processo PID {pid}: {ex.Message}");
            }
        }

        return Math.Max(closedCount, hodWindows.Count);
    }

    public static bool ActivateWindow(IntPtr hWnd)
    {
        if (IsIconic(hWnd))
        {
            ShowWindow(hWnd, SwRestore);
        }

        return SetForegroundWindow(hWnd);
    }

    public static bool MaximizeWindow(IntPtr hWnd) => ShowWindow(hWnd, SwMaximize);

    public static bool MinimizeWindow(IntPtr hWnd) => ShowWindow(hWnd, SwMinimize);

    /// <summary>
    /// Envia uma tecla diretamente para a janela em segundo plano via PostMessage (sem roubar o foco).
    /// Para aplicações Java AWT/Swing (IBM HOD), localiza o maior SunAwtCanvas e envia WM_ACTIVATE/WM_SETFOCUS lógicos antes da tecla.
    /// </summary>
    public static bool SendKeyBackground(IntPtr windowHandle, ushort virtualKey)
    {
        if (!IsWindowOpen(windowHandle))
        {
            return false;
        }

        var canvas = FindLargestJavaCanvasChild(windowHandle);
        var targetHandle = canvas?.Handle ?? windowHandle;

        if (canvas is not null)
        {
            AppLogger.Debug($"PostMessage alvo: SunAwtCanvas (0x{canvas.Value.Handle:X}, {canvas.Value.Width}x{canvas.Value.Height})");
        }
        else
        {
            AppLogger.Debug($"PostMessage alvo: janela principal (0x{windowHandle:X})");
        }

        uint scanCode = MapVirtualKey(virtualKey, MapVkToVsc);
        IntPtr lParamDown = (IntPtr)(1u | (scanCode << 16));
        IntPtr lParamUp = (IntPtr)(1u | (scanCode << 16) | (1u << 30) | (1u << 31));

        PostMessage(windowHandle, WmActivate, (IntPtr)WaActive, IntPtr.Zero);
        PostMessage(targetHandle, WmSetFocus, IntPtr.Zero, IntPtr.Zero);
        Thread.Sleep(20);

        bool downSent = PostMessage(targetHandle, WmKeyDown, (IntPtr)virtualKey, lParamDown);
        Thread.Sleep(50);
        bool upSent = PostMessage(targetHandle, WmKeyUp, (IntPtr)virtualKey, lParamUp);

        return downSent && upSent;
    }

    private static (IntPtr Handle, int Width, int Height)? FindLargestJavaCanvasChild(IntPtr parentHandle)
    {
        (IntPtr Handle, int Width, int Height)? best = null;
        long bestArea = -1;
        var className = new StringBuilder(256);

        EnumChildWindows(parentHandle, (childHwnd, _) =>
        {
            className.Clear();
            if (GetClassName(childHwnd, className, className.Capacity) > 0)
            {
                if (className.ToString().Equals("SunAwtCanvas", StringComparison.OrdinalIgnoreCase))
                {
                    int width = 0;
                    int height = 0;
                    long area = 0;
                    if (GetWindowRect(childHwnd, out var rect))
                    {
                        width = Math.Max(0, rect.Right - rect.Left);
                        height = Math.Max(0, rect.Bottom - rect.Top);
                        area = (long)width * height;
                    }

                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = (childHwnd, width, height);
                    }
                }
            }

            return true;
        }, IntPtr.Zero);

        return best;
    }

    public static void PressKey(ushort virtualKey, int presses = 1, int intervalMs = 0)
    {
        for (int i = 0; i < presses; i++)
        {
            var inputs = new[]
            {
                CreateKeyInput(virtualKey, 0, 0),
                CreateKeyInput(virtualKey, 0, KeyEventFKeyUp)
            };

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

            if (intervalMs > 0 && i < presses - 1)
            {
                Thread.Sleep(intervalMs);
            }
        }
    }

    public static void SendHotkey(ushort modifierKey, ushort key)
    {
        var inputs = new[]
        {
            CreateKeyInput(modifierKey, 0, 0),
            CreateKeyInput(key, 0, 0),
            CreateKeyInput(key, 0, KeyEventFKeyUp),
            CreateKeyInput(modifierKey, 0, KeyEventFKeyUp)
        };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void SendText(string text)
    {
        foreach (char c in text)
        {
            var inputs = new[]
            {
                CreateKeyInput(0, c, KeyEventFUnicode),
                CreateKeyInput(0, c, KeyEventFUnicode | KeyEventFKeyUp)
            };

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        }
    }

    /// <summary>
    /// Aguarda o intervalo especificado monitorando se alguma tecla do teclado foi pressionada.
    /// </summary>
    public static bool WaitAndDetectKeyboardActivity(int intervalSeconds, CancellationToken cancellationToken = default)
    {
        for (int vk = 0x08; vk <= 0xFE; vk++)
        {
            _ = GetAsyncKeyState(vk);
        }

        bool keyboardActive = false;
        var sw = Stopwatch.StartNew();
        var durationMs = intervalSeconds * 1000;

        while (sw.ElapsedMilliseconds < durationMs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!keyboardActive)
            {
                for (int vk = 0x08; vk <= 0xFE; vk++)
                {
                    if ((GetAsyncKeyState(vk) & 0x8001) != 0)
                    {
                        keyboardActive = true;
                        break;
                    }
                }
            }

            Thread.Sleep(50);
        }

        return keyboardActive;
    }

    private static INPUT CreateKeyInput(ushort vk, ushort scan, uint flags) => new()
    {
        type = InputKeyboard,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = scan,
                dwFlags = flags,
                time = 0,
                dwExtraInfo = IntPtr.Zero
            }
        }
    };
}
