using System.Diagnostics;
using System.Text.RegularExpressions;
using Terminal3270Rpa.Config;
using Terminal3270Rpa.Infrastructure;

namespace Terminal3270Rpa.Services;

public class Mainframe3270Automation
{
    private readonly AppConfig _config;
    private readonly DownloadTerminalService _downloadService;

    public Mainframe3270Automation(AppConfig config, DownloadTerminalService downloadService)
    {
        _config = config;
        _downloadService = downloadService;
    }

    public WindowInfo? EncontrarJanela(IEnumerable<string> termosBusca)
    {
        foreach (var termo in termosBusca)
        {
            var janela = Win32Automation.FindWindowBySubstring(termo);
            if (janela is not null)
            {
                AppLogger.Info($"Janela encontrada com o termo: '{termo}'");
                return janela;
            }
        }

        return null;
    }

    public bool EsperarJanelaDesaparecer(
        IEnumerable<string> termosBusca,
        CancellationToken cancellationToken,
        int timeout = 60,
        int intervalo = 2)
    {
        AppLogger.Info("Esperando a janela desaparecer...");
        var termos = termosBusca.ToList();
        var sw = Stopwatch.StartNew();

        while (sw.Elapsed.TotalSeconds < timeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var janela = EncontrarJanela(termos);
            if (janela is null)
            {
                AppLogger.Info("A janela desapareceu.");
                return true;
            }

            Thread.Sleep(intervalo * 1000);
        }

        AppLogger.Warning("Timeout atingido. A janela ainda está presente.");
        return false;
    }

    public WindowInfo? EsperarJanelaAparecer(
        IEnumerable<string> termosBusca,
        CancellationToken cancellationToken,
        int timeout = 60,
        int intervalo = 2)
    {
        AppLogger.Info("Esperando a janela aparecer...");
        var termos = termosBusca.ToList();
        var sw = Stopwatch.StartNew();

        while (sw.Elapsed.TotalSeconds < timeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var janela = EncontrarJanela(termos);
            if (janela is not null)
            {
                AppLogger.Info("Janela encontrada.");
                return janela;
            }

            Thread.Sleep(intervalo * 1000);
        }

        AppLogger.Warning("Timeout atingido. A janela não apareceu.");
        return null;
    }

    private static void InserirTokenNoTerminal(List<string> tokenMessages)
    {
        try
        {
            if (tokenMessages.Count == 0)
            {
                AppLogger.Error("Token inválido - lista vazia.");
                return;
            }

            var tokenText = tokenMessages[0];
            var match = Regex.Match(tokenText, @"\d+");
            if (match.Success)
            {
                var tokenToInsert = match.Value;
                AppLogger.Info($"Inserindo token no terminal: {tokenToInsert}");
                Win32Automation.SendText(tokenToInsert);
                Win32Automation.PressKey(Win32Automation.VkReturn);
                AppLogger.Info("Token inserido com sucesso no terminal.");
            }
            else
            {
                AppLogger.Error($"Não foi possível extrair números do token: {tokenText}");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao inserir token no terminal: {ex.Message}");
        }
    }

    public static string? ExtrairTituloJanela(WindowInfo janela)
    {
        try
        {
            var match = Regex.Match(janela.Title, @"AWV[A-Z0-9]+");
            if (match.Success)
            {
                return match.Value.Replace("AWV", "AWP", StringComparison.Ordinal);
            }

            AppLogger.Warning("Código AWV não encontrado no título da janela do terminal.");
            return null;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao extrair título da janela: {ex.Message}");
            return null;
        }
    }

    public bool ReconhecerJanela(
        Action<string>? onStatusChanged,
        Action<int>? onHodProcessDetected,
        CancellationToken cancellationToken)
    {
        int tempoTotal = _config.KeepAliveDurationSeconds;
        int intervaloSegundos = _config.KeepAliveIntervalSeconds;
        var modo = _config.UseBackgroundKeepAlive
            ? "PostMessage (segundo plano, sem trocar janela)"
            : "SendInput (trocando foco)";

        AppLogger.Info($"Iniciando mecanismo anti-timeout ({modo}, intervalo={intervaloSegundos}s, duração={tempoTotal}s).");
        onStatusChanged?.Invoke("Aguardando abertura do Terminal 3270...");

        if (!EsperarJanelaDesaparecer(["INICIANDO", "APLICATIVO", "INICIANDO APLICATIVO"], cancellationToken, timeout: 60))
        {
            AppLogger.Error("A janela de inicialização não fechou a tempo. Abortando.");
            return false;
        }

        AppLogger.Info("A janela de inicialização foi fechada. Continuando o processo.");

        if (!EsperarJanelaDesaparecer(["ERRO", "APLICATIVO", "ERRO DE APLICATIVO"], cancellationToken))
        {
            AppLogger.Error("Janela de erro detectada. Abortando.");
            return false;
        }

        var janelaTerminal = EsperarJanelaAparecer(["TERMINAL 3270", "3270 TERMINAL", "IBM 3270"], cancellationToken);
        if (janelaTerminal is null)
        {
            AppLogger.Error("Janela do terminal não encontrada. Encerrando.");
            return false;
        }

        onHodProcessDetected?.Invoke(Win32Automation.GetWindowProcessId(janelaTerminal.Handle));

        var tituloExtraido = ExtrairTituloJanela(janelaTerminal);
        if (!string.IsNullOrEmpty(tituloExtraido))
        {
            AppLogger.Info($"Título extraído do terminal: {tituloExtraido}");
        }

        try
        {
            janelaTerminal.Activate();
        }
        catch
        {
            AppLogger.Warning("Não foi possível ativar a janela do terminal, tentando prosseguir.");
        }

        try
        {
            Win32Automation.SendHotkey(Win32Automation.VkMenu, Win32Automation.VkSpace);
            Thread.Sleep(200);
            Win32Automation.PressKey(Win32Automation.VkX);
            janelaTerminal.Maximize();
            AppLogger.Info("Janela maximizada.");
        }
        catch (Exception ex)
        {
            AppLogger.Warning($"Erro ao maximizar a janela: {ex.Message}");
        }

        Thread.Sleep(1000);

        try
        {
            var (hasToken, tokenMessages) = _downloadService.GetStoredToken();
            if (hasToken)
            {
                InserirTokenNoTerminal(tokenMessages);
            }
            else
            {
                AppLogger.Info("Nenhum token armazenado encontrado, continuando operação normal.");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao recuperar token armazenado: {ex.Message}");
        }

        onStatusChanged?.Invoke($"Sessão ativa ({tituloExtraido ?? "Terminal 3270"}) - Anti-timeout em execução");

        (string Name, ushort KeyCode)[] teclasSeguras = [("f5", Win32Automation.VkF5)];
        int tempoLimite = tempoTotal;

        while (tempoLimite > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!Win32Automation.IsWindowOpen(janelaTerminal.Handle))
            {
                AppLogger.Info("Janela do terminal 3270 foi fechada. Encerrando anti-timeout.");
                break;
            }

            bool tecladoAtivo = Win32Automation.WaitAndDetectKeyboardActivity(intervaloSegundos, cancellationToken);
            var janelaAtivaAntes = Win32Automation.GetActiveWindow();

            if (janelaTerminal.Equals(janelaAtivaAntes) && tecladoAtivo)
            {
                AppLogger.Info("Atividade do teclado detectada no terminal. Pulando esta iteração.");
                tempoLimite -= intervaloSegundos;
                continue;
            }

            var teclaAtual = teclasSeguras[(tempoLimite / intervaloSegundos) % teclasSeguras.Length];

            if (_config.UseBackgroundKeepAlive)
            {
                bool enviado = Win32Automation.SendKeyBackground(janelaTerminal.Handle, teclaAtual.KeyCode);
                if (enviado)
                {
                    AppLogger.Info($"Tecla '{teclaAtual.Name}' enviada em segundo plano via PostMessage (sem mudar de janela).");
                }
                else
                {
                    AppLogger.Warning($"Falha ao enviar tecla '{teclaAtual.Name}' via PostMessage. A janela pode ter sido fechada.");
                }
            }
            else
            {
                bool estavaMinimizada = false;

                try
                {
                    estavaMinimizada = janelaTerminal.IsMinimized;
                    janelaTerminal.Activate();
                    Thread.Sleep(150);
                    if (estavaMinimizada)
                    {
                        janelaTerminal.Maximize();
                    }
                }
                catch
                {
                    AppLogger.Warning("Não foi possível ativar/maximizar a janela do terminal, tentando prosseguir.");
                }

                Win32Automation.PressKey(teclaAtual.KeyCode);
                AppLogger.Info($"Tecla '{teclaAtual.Name}' pressionada para manter sessão ativa.");

                if (janelaAtivaAntes is not null)
                {
                    janelaAtivaAntes.Activate();
                }

                try
                {
                    if (estavaMinimizada)
                    {
                        janelaTerminal.Minimize();
                        AppLogger.Info("Janela do terminal minimizada novamente.");
                    }
                }
                catch
                {
                    AppLogger.Warning("Não foi possível minimizar a janela do terminal novamente.");
                }
            }

            tempoLimite -= intervaloSegundos;
        }

        return true;
    }
}
