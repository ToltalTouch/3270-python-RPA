using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Terminal3270Rpa.Config;
using Terminal3270Rpa.Infrastructure;

namespace Terminal3270Rpa.Services;

public sealed record SavedCredentials(string Username, string Password);

/// <summary>
/// Persiste credenciais criptografadas via Windows DPAPI (CurrentUser) exclusivamente
/// na pasta local do usuário (%LOCALAPPDATA%\Terminal3270Rpa\credentials.dat),
/// nunca na pasta compartilhada da automação.
/// </summary>
public class LocalCredentialStore
{
    private readonly string _credentialsPath;

    public LocalCredentialStore(AppConfig config)
    {
        _credentialsPath = config.LocalCredentialsFile;
    }

    public string CredentialsPath => _credentialsPath;

    public bool HasSavedCredentials() => File.Exists(_credentialsPath);

    public SavedCredentials? Load()
    {
        if (!File.Exists(_credentialsPath))
        {
            return null;
        }

        try
        {
            var encrypted = File.ReadAllBytes(_credentialsPath);
            var decrypted = Unprotect(encrypted);
            var json = Encoding.UTF8.GetString(decrypted);
            return JsonSerializer.Deserialize<SavedCredentials>(json);
        }
        catch (Exception ex)
        {
            AppLogger.Warning($"Não foi possível carregar credenciais salvas localmente: {ex.Message}");
            return null;
        }
    }

    public void Save(string username, string password)
    {
        var dir = Path.GetDirectoryName(_credentialsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var payload = new SavedCredentials(username, password);
        var json = JsonSerializer.Serialize(payload);
        var plainBytes = Encoding.UTF8.GetBytes(json);
        var encrypted = Protect(plainBytes);
        File.WriteAllBytes(_credentialsPath, encrypted);

        AppLogger.Info($"Credenciais salvas localmente (criptografadas DPAPI) em: {_credentialsPath}");
    }

    public void Clear()
    {
        if (File.Exists(_credentialsPath))
        {
            try
            {
                File.Delete(_credentialsPath);
                AppLogger.Info("Credenciais locais removidas.");
            }
            catch (Exception ex)
            {
                AppLogger.Warning($"Erro ao remover credenciais locais: {ex.Message}");
            }
        }
    }

    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static byte[] Protect(byte[] data)
    {
        var inBlob = new DataBlob
        {
            cbData = data.Length,
            pbData = Marshal.AllocHGlobal(data.Length)
        };

        try
        {
            Marshal.Copy(data, 0, inBlob.pbData, data.Length);
            if (!CryptProtectData(ref inBlob, "Terminal3270Rpa", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out var outBlob))
            {
                throw new InvalidOperationException($"CryptProtectData falhou (Win32 {Marshal.GetLastWin32Error()}).");
            }

            try
            {
                var result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally
            {
                LocalFree(outBlob.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(inBlob.pbData);
        }
    }

    private static byte[] Unprotect(byte[] data)
    {
        var inBlob = new DataBlob
        {
            cbData = data.Length,
            pbData = Marshal.AllocHGlobal(data.Length)
        };

        try
        {
            Marshal.Copy(data, 0, inBlob.pbData, data.Length);
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out var outBlob))
            {
                throw new InvalidOperationException($"CryptUnprotectData falhou (Win32 {Marshal.GetLastWin32Error()}).");
            }

            try
            {
                var result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally
            {
                LocalFree(outBlob.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(inBlob.pbData);
        }
    }
}
