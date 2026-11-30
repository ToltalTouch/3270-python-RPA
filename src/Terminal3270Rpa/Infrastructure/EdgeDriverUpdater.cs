using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Terminal3270Rpa.Infrastructure;

public static class EdgeDriverUpdater
{
    private const string WingetPackageId = "Microsoft.EdgeDriver";

    private static readonly string[] EdgeCandidatePaths =
    [
        @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\Application\msedge.exe")
    ];

    public static string? GetInstalledEdgeVersion()
    {
        foreach (var path in EdgeCandidatePaths)
        {
            if (File.Exists(path))
            {
                var versionInfo = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(versionInfo.ProductVersion))
                {
                    return versionInfo.ProductVersion.Trim();
                }
            }
        }

        return null;
    }

    public static string? GetEdgeDriverVersion(string driverPath)
    {
        if (string.IsNullOrWhiteSpace(driverPath) || !File.Exists(driverPath))
        {
            return null;
        }

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = driverPath,
                    Arguments = "--version",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);

            var match = Regex.Match(output, @"\d+\.\d+\.\d+\.\d+");
            return match.Success ? match.Value : null;
        }
        catch (Exception ex)
        {
            AppLogger.Warning($"Não foi possível obter a versão do EdgeDriver em '{driverPath}': {ex.Message}");
            return null;
        }
    }

    public static int? GetMajorVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var match = Regex.Match(version, @"^(\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, out int major) ? major : null;
    }

    /// <summary>
    /// Verifica se o EdgeDriver está ausente ou incompatível com o Edge instalado e tenta atualizá-lo via winget.
    /// Retorna o caminho do msedgedriver.exe a ser utilizado, ou null caso deva usar o Selenium Manager.
    /// </summary>
    public static string? EnsureCompatibleDriver(string configuredDriverPath)
    {
        var edgeVersion = GetInstalledEdgeVersion();
        var edgeMajor = GetMajorVersion(edgeVersion);

        var currentDriverPath = File.Exists(configuredDriverPath)
            ? configuredDriverPath
            : FindWingetOrPathDriver();

        var driverVersion = currentDriverPath is not null ? GetEdgeDriverVersion(currentDriverPath) : null;
        var driverMajor = GetMajorVersion(driverVersion);

        AppLogger.Info($"Versão do Microsoft Edge detectada: {edgeVersion ?? "desconhecida"}");
        AppLogger.Info($"Versão do EdgeDriver atual ({currentDriverPath ?? "não encontrado"}): {driverVersion ?? "desconhecida"}");

        if (currentDriverPath is not null && edgeMajor is not null && driverMajor == edgeMajor)
        {
            return currentDriverPath;
        }

        var wingetDriver = FindWingetOrPathDriver();
        if (wingetDriver is not null && !string.Equals(wingetDriver, currentDriverPath, StringComparison.OrdinalIgnoreCase))
        {
            var wingetMajor = GetMajorVersion(GetEdgeDriverVersion(wingetDriver));
            if (edgeMajor is not null && wingetMajor == edgeMajor)
            {
                AppLogger.Info($"EdgeDriver compatível já encontrado em: {wingetDriver}");
                TrySyncToConfiguredPath(wingetDriver, configuredDriverPath);
                return File.Exists(configuredDriverPath) && GetMajorVersion(GetEdgeDriverVersion(configuredDriverPath)) == edgeMajor
                    ? configuredDriverPath
                    : wingetDriver;
            }
        }

        AppLogger.Warning(
            $"EdgeDriver desatualizado ou ausente (Driver: {driverVersion ?? "N/A"}, Edge: {edgeVersion ?? "N/A"}). " +
            "Tentando atualização automática via winget...");

        if (TryUpdateViaWinget())
        {
            var updatedDriver = FindWingetOrPathDriver();
            if (updatedDriver is not null)
            {
                var updatedVersion = GetEdgeDriverVersion(updatedDriver);
                var updatedMajor = GetMajorVersion(updatedVersion);
                AppLogger.Info($"EdgeDriver após winget ({updatedDriver}): versão {updatedVersion ?? "desconhecida"}");

                if (edgeMajor is null || updatedMajor == edgeMajor)
                {
                    TrySyncToConfiguredPath(updatedDriver, configuredDriverPath);
                    return File.Exists(configuredDriverPath) && GetMajorVersion(GetEdgeDriverVersion(configuredDriverPath)) == updatedMajor
                        ? configuredDriverPath
                        : updatedDriver;
                }

                AppLogger.Warning(
                    $"A versão instalada pelo winget ({updatedVersion}) ainda difere do Edge ({edgeVersion}). " +
                    "Será utilizado o Selenium Manager como fallback.");
                return null;
            }
        }

        AppLogger.Warning("Não foi possível atualizar o EdgeDriver via winget. Será utilizado o Selenium Manager como fallback.");
        return null;
    }

    public static bool TryUpdateViaWinget()
    {
        AppLogger.Info($"Executando: winget upgrade --id {WingetPackageId}");
        var upgradeExit = RunWinget($"upgrade --id {WingetPackageId} --exact --accept-package-agreements --accept-source-agreements --silent");
        if (upgradeExit == 0)
        {
            AppLogger.Info("EdgeDriver atualizado com sucesso via winget upgrade.");
            return true;
        }

        AppLogger.Info($"Executando: winget install --id {WingetPackageId}");
        var installExit = RunWinget($"install --id {WingetPackageId} --exact --accept-package-agreements --accept-source-agreements --silent");
        if (installExit == 0)
        {
            AppLogger.Info("EdgeDriver instalado com sucesso via winget install.");
            return true;
        }

        AppLogger.Warning($"winget retornou código de saída {installExit}.");
        return false;
    }

    private static int RunWinget(string arguments)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "winget",
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();

            if (!process.WaitForExit(120_000))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                AppLogger.Error("Timeout ao executar winget.");
                return -1;
            }

            if (!string.IsNullOrWhiteSpace(stdout))
            {
                AppLogger.Debug($"winget stdout: {stdout.Trim()}");
            }

            if (!string.IsNullOrWhiteSpace(stderr))
            {
                AppLogger.Debug($"winget stderr: {stderr.Trim()}");
            }

            return process.ExitCode;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao executar winget: {ex.Message}");
            return -1;
        }
    }

    public static string? FindWingetOrPathDriver()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var wingetLink = Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "msedgedriver.exe");
        if (File.Exists(wingetLink))
        {
            return wingetLink;
        }

        var packagesDir = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(packagesDir))
        {
            try
            {
                var found = Directory
                    .GetDirectories(packagesDir, "Microsoft.EdgeDriver*")
                    .SelectMany(d => Directory.GetFiles(d, "msedgedriver.exe", SearchOption.AllDirectories))
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();

                if (found is not null)
                {
                    return found;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Debug($"Erro ao procurar EdgeDriver em WinGet Packages: {ex.Message}");
            }
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), "msedgedriver.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static void TrySyncToConfiguredPath(string sourceDriver, string targetDriver)
    {
        try
        {
            if (string.Equals(Path.GetFullPath(sourceDriver), Path.GetFullPath(targetDriver), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var targetDir = Path.GetDirectoryName(targetDriver);
            if (!string.IsNullOrEmpty(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            File.Copy(sourceDriver, targetDriver, overwrite: true);
            AppLogger.Info($"EdgeDriver atualizado copiado para: {targetDriver}");
        }
        catch (Exception ex)
        {
            AppLogger.Warning($"Não foi possível copiar o EdgeDriver atualizado para '{targetDriver}': {ex.Message}");
        }
    }
}
