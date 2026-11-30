using System.Diagnostics;
using System.Text;
using Terminal3270Rpa.Config;
using Terminal3270Rpa.Infrastructure;

namespace Terminal3270Rpa.Services;

public class Open3270Orchestrator
{
    private readonly AppConfig _config;
    private readonly object _pidLock = new();
    private readonly HashSet<int> _hodProcessIds = [];

    public Open3270Orchestrator(AppConfig config)
    {
        _config = config;
    }

    public void RegisterHodProcess(int pid)
    {
        if (pid <= 0)
        {
            return;
        }

        lock (_pidLock)
        {
            _hodProcessIds.Add(pid);
        }
    }

    public void CloseHodInterface()
    {
        int[] pids;
        lock (_pidLock)
        {
            pids = [.. _hodProcessIds];
            _hodProcessIds.Clear();
        }

        int closed = Win32Automation.CloseAllHodInterfaces(pids);
        if (closed > 0)
        {
            AppLogger.Info("Interface do HOD encerrada com sucesso.");
        }
        else
        {
            AppLogger.Info("Nenhuma janela do HOD aberta encontrada para encerrar.");
        }
    }

    public void Run(
        string username,
        string password,
        Action<string>? onStatusChanged,
        Action<string>? onAuthError,
        Action? onLoginSucceeded,
        Func<string, string?>? requestNewPassword,
        Action<string>? onPasswordChanged,
        CancellationToken cancellationToken)
    {
        using var downloadService = new DownloadTerminalService(_config);
        var mainframeAutomation = new Mainframe3270Automation(_config, downloadService);

        try
        {
            AppLogger.Info("Iniciando automação do mainframe.");
            onStatusChanged?.Invoke("Configurando Edge WebDriver...");

            var driver = downloadService.SetupWebDriver();
            cancellationToken.ThrowIfCancellationRequested();

            driver.Navigate().GoToUrl(_config.Host);
            Thread.Sleep(2000);

            onStatusChanged?.Invoke("Autenticando no SERPRO HOD...");
            AppLogger.Info("Iniciando processo de conexão com terminal 3270.");

            var downloadedFile = downloadService.Download3270Terminal(
                username,
                password,
                requestNewPassword,
                onPasswordChanged,
                cancellationToken);
            if (!string.IsNullOrEmpty(downloadService.LastAuthError))
            {
                onStatusChanged?.Invoke($"Erro de autenticação: {downloadService.LastAuthError}");
                onAuthError?.Invoke(downloadService.LastAuthError);
                return;
            }

            if (string.IsNullOrEmpty(downloadedFile))
            {
                AppLogger.Error("Falha no download do emulador 3270.");
                onStatusChanged?.Invoke("Falha na autenticação ou no download.");
                return;
            }

            onLoginSucceeded?.Invoke();

            // Encerra o Edge headless assim que o .jsp for baixado
            downloadService.DriverQuit();

            try
            {
                onStatusChanged?.Invoke("Abrindo emulador Terminal 3270...");
                if (!Open3270Emulator(downloadedFile))
                {
                    AppLogger.Error("Falha ao abrir emulador 3270.");
                    onStatusChanged?.Invoke("Falha ao abrir emulador 3270.");
                    return;
                }

                SecurityCheck(cancellationToken);
                mainframeAutomation.ReconhecerJanela(onStatusChanged, RegisterHodProcess, cancellationToken);
            }
            finally
            {
                DeleteTemporaryFile(downloadedFile);
            }

            onStatusChanged?.Invoke("Automação finalizada.");
        }
        catch (OperationCanceledException)
        {
            AppLogger.Warning("Execução cancelada pelo usuário.");
            onStatusChanged?.Invoke("Execução interrompida pelo usuário.");
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro durante execução: {ex.Message}");
            onStatusChanged?.Invoke("Erro na execução (verifique o log).");
        }
    }

    private bool SecurityCheck(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var pattern in _config.SecurityWarningPatterns)
            {
                AppLogger.Info("Procurando janela de segurança...");
                var sw = Stopwatch.StartNew();

                while (sw.Elapsed.TotalSeconds < _config.SecurityCheckTimeout)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var dlg = Win32Automation.FindWindowByRegex(pattern);
                    if (dlg is not null)
                    {
                        dlg.Activate();
                        Thread.Sleep(100);
                        Win32Automation.PressKey(Win32Automation.VkTab, presses: 2, intervalMs: 100);
                        Thread.Sleep(100);
                        Win32Automation.PressKey(Win32Automation.VkReturn);
                        AppLogger.Info("Janela de segurança fechada com sucesso.");
                        return true;
                    }

                    Thread.Sleep(500);
                }
            }

            return false;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro na verificação de segurança: {ex.Message}");
            return false;
        }
    }

    private static bool Open3270Emulator(string filePath)
    {
        try
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                AppLogger.Error($"Arquivo não encontrado: {filePath}");
                return false;
            }

            var content = File.ReadAllText(filePath, Encoding.UTF8);
            AppLogger.Info($"Conteúdo lido do arquivo {filePath} com codificação utf-8.");

            if (content.Contains("hodcivws", StringComparison.Ordinal))
            {
                AppLogger.Info("Emulador 3270 encontrado no arquivo.");
                var fileUrl = $"file:///{filePath.Replace('\\', '/')}";
                Process.Start(new ProcessStartInfo
                {
                    FileName = fileUrl,
                    UseShellExecute = true
                });
                return true;
            }

            AppLogger.Error("O arquivo baixado não contém referência ao emulador 'hodcivws'.");
            return false;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao abrir o arquivo no navegador: {ex.Message}");
            return false;
        }
    }

    private static void DeleteTemporaryFile(string filePath)
    {
        if (File.Exists(filePath))
        {
            try
            {
                File.Delete(filePath);
                AppLogger.Info($"Arquivo temporário removido: {filePath}");
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Erro ao remover arquivo temporário {filePath}: {ex.Message}");
            }
        }
    }
}
