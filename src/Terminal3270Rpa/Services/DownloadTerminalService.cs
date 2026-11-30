using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenQA.Selenium;
using OpenQA.Selenium.Edge;
using OpenQA.Selenium.Support.UI;
using Terminal3270Rpa.Config;
using Terminal3270Rpa.Infrastructure;

namespace Terminal3270Rpa.Services;

public class DownloadTerminalService : IDisposable
{
    private readonly AppConfig _config;
    private EdgeDriver? _driver;
    private WebDriverWait? _wait;
    private List<string>? _storedToken;

    public IWebDriver? Driver => _driver;
    public string? LastAuthError { get; private set; }

    public DownloadTerminalService(AppConfig config)
    {
        _config = config;
    }

    public IWebDriver SetupWebDriver()
    {
        try
        {
            var options = CreateEdgeOptions();
            var driverPath = EdgeDriverUpdater.EnsureCompatibleDriver(_config.EdgePath);

            try
            {
                _driver = CreateEdgeDriver(driverPath, options);
            }
            catch (Exception ex) when (IsVersionMismatchError(ex))
            {
                AppLogger.Warning($"Incompatibilidade de versão do EdgeDriver detectada ao iniciar o navegador: {ex.Message}");
                AppLogger.Info("Tentando atualizar o EdgeDriver via winget e reiniciar o WebDriver...");

                string? updatedPath = null;
                if (EdgeDriverUpdater.TryUpdateViaWinget())
                {
                    updatedPath = EdgeDriverUpdater.FindWingetOrPathDriver();
                }

                try
                {
                    _driver = CreateEdgeDriver(updatedPath, options);
                }
                catch (Exception retryEx) when (IsVersionMismatchError(retryEx) && updatedPath is not null)
                {
                    AppLogger.Warning("EdgeDriver do winget ainda incompatível. Usando Selenium Manager automático.");
                    _driver = CreateEdgeDriver(null, options);
                }
            }

            _wait = new WebDriverWait(_driver, TimeSpan.FromSeconds(_config.ElementWaitTimeout));
            return _driver;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao configurar o WebDriver: {ex.Message}");
            throw;
        }
    }

    private static EdgeOptions CreateEdgeOptions()
    {
        var options = new EdgeOptions();
        options.AddArgument("--headless");
        options.AddArgument("--no-sandbox");
        options.AddArgument("--disable-dev-shm-usage");
        return options;
    }

    private static EdgeDriver CreateEdgeDriver(string? driverPath, EdgeOptions options)
    {
        if (!string.IsNullOrEmpty(driverPath) && File.Exists(driverPath))
        {
            var driverDir = Path.GetDirectoryName(driverPath)!;
            var driverExe = Path.GetFileName(driverPath);
            var service = EdgeDriverService.CreateDefaultService(driverDir, driverExe);
            service.HideCommandPromptWindow = true;
            return new EdgeDriver(service, options);
        }

        AppLogger.Info("Inicializando EdgeDriver via Selenium Manager...");
        return new EdgeDriver(options);
    }

    private static bool IsVersionMismatchError(Exception ex)
    {
        var msg = ex.Message;
        return ex is DriverServiceNotFoundException
            || (ex is WebDriverException && (
                msg.Contains("session not created", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("only supports Microsoft Edge version", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("This version of Microsoft Edge WebDriver", StringComparison.OrdinalIgnoreCase)));
    }

    private Dictionary<string, DateTime> SnapshotDownloadDir()
    {
        var snapshot = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(_config.DownloadDir))
        {
            return snapshot;
        }

        foreach (var file in Directory.GetFiles(_config.DownloadDir))
        {
            if (_config.DownloadFileExtensions.Any(ext => file.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
            {
                snapshot[file] = File.GetLastWriteTimeUtc(file);
            }
        }

        return snapshot;
    }

    public string? WaitForDownload(Dictionary<string, DateTime> initialSnapshot, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var timeoutMs = _config.DefaultTimeout * 1000;

        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (Directory.Exists(_config.DownloadDir))
            {
                var currentFiles = Directory
                    .GetFiles(_config.DownloadDir)
                    .Where(f => _config.DownloadFileExtensions.Any(ext =>
                        f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                var newOrUpdated = currentFiles
                    .Where(f => !initialSnapshot.TryGetValue(f, out var oldTime) || File.GetLastWriteTimeUtc(f) > oldTime)
                    .ToList();

                if (newOrUpdated.Count > 0)
                {
                    var newestFile = newOrUpdated
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .First();
                    AppLogger.Info($"Novo arquivo detectado: {newestFile}");
                    return newestFile;
                }
            }

            Thread.Sleep(500);
        }

        AppLogger.Warning($"Timeout de {_config.DefaultTimeout} segundos atingido sem novos downloads.");
        return null;
    }

    public string? Download3270Terminal(
        string username,
        string password,
        Func<string, string?>? requestNewPassword,
        Action<string>? onPasswordChanged,
        CancellationToken cancellationToken)
    {
        if (_driver is null || _wait is null)
        {
            throw new InvalidOperationException("WebDriver não foi inicializado. Chame SetupWebDriver() primeiro.");
        }

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            AppLogger.Error("CPF ou senha não informados.");
            return null;
        }

        _storedToken = null;
        LastAuthError = null;
        _driver.Navigate().GoToUrl(_config.Host);

        for (int retryAttempt = 0; retryAttempt <= _config.MaxRetries; retryAttempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (retryAttempt > 0)
                {
                    AppLogger.Info($"Tentativa {retryAttempt + 1} de download do terminal 3270.");
                    _driver.Navigate().GoToUrl(_config.Host);
                    Thread.Sleep(2000);
                }

                AppLogger.Info($"Tentativa {retryAttempt + 1} de login.");

                var userField = WaitUntilPresent(By.XPath("//*[@id=\"login_user\"]"), cancellationToken);
                userField.Clear();
                userField.SendKeys(username);

                var passField = WaitUntilPresent(By.XPath("//*[@id=\"login_password\"]"), cancellationToken);
                passField.Clear();
                passField.SendKeys(password);

                var initialSnapshot = SnapshotDownloadDir();

                _driver.FindElement(By.XPath("//*[@id=\"login_button\"]")).Click();
                Thread.Sleep(1500);

                var tokenButtons = _driver.FindElements(By.XPath("//*[@id=\"mensagem\"]/p[3]/span/button"));
                if (tokenButtons.Count > 0)
                {
                    AppLogger.Info("Token solicitado com sucesso.");
                    tokenButtons[0].Click();
                    Thread.Sleep(500);
                }

                var (hasMessages, messages) = CheckLoginMessages();
                if (hasMessages)
                {
                    var expiredMsg = FindExpiredPasswordMessage(messages);
                    if (expiredMsg is not null)
                    {
                        AppLogger.Warning($"Senha expirada detectada: {expiredMsg}");
                        return HandleExpiredPasswordFlow(
                            username,
                            password,
                            expiredMsg,
                            requestNewPassword,
                            onPasswordChanged,
                            cancellationToken);
                    }

                    var authError = messages.FirstOrDefault(m =>
                        m.Contains("Senha nao confere", StringComparison.OrdinalIgnoreCase)
                        || m.Contains("Usuário não cadastrado", StringComparison.OrdinalIgnoreCase));

                    if (authError is not null)
                    {
                        LastAuthError = authError;
                        AppLogger.Error($"Falha de autenticação no SERPRO: {authError}");
                        return null;
                    }

                    StoreNumericTokens(messages);
                }

                return WaitForDownload(initialSnapshot, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (WebDriverTimeoutException)
            {
                AppLogger.Error($"Tempo limite excedido na tentativa {retryAttempt + 1}.");
                TryReloadHost();
            }
            catch (NoSuchElementException ex)
            {
                AppLogger.Error($"Elemento não encontrado na tentativa {retryAttempt + 1}: {ex.Message}");
                TryReloadHost();
            }
        }

        AppLogger.Error("Falha em todas as tentativas de download do terminal 3270.");
        return null;
    }

    private string? HandleExpiredPasswordFlow(
        string username,
        string currentPassword,
        string initialMessage,
        Func<string, string?>? requestNewPassword,
        Action<string>? onPasswordChanged,
        CancellationToken cancellationToken)
    {
        if (requestNewPassword is null)
        {
            LastAuthError = initialMessage;
            AppLogger.Error("Senha expirada e nenhum manipulador de troca de senha foi configurado.");
            return null;
        }

        var promptMessage = initialMessage;

        for (int attempt = 0; attempt < 5; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var newPassword = requestNewPassword(promptMessage);
            if (string.IsNullOrEmpty(newPassword))
            {
                LastAuthError = "Troca de senha cancelada pelo usuário.";
                AppLogger.Warning("Troca de senha expirada cancelada pelo usuário.");
                return null;
            }

            AppLogger.Info($"Tentativa {attempt + 1} de alteração de senha: retornando à tela de login...");
            _driver!.Navigate().GoToUrl(_config.Host);
            Thread.Sleep(1500);

            var userField = WaitUntilPresent(By.XPath("//*[@id=\"login_user\"]"), cancellationToken);
            userField.Clear();
            userField.SendKeys(username);

            var passField = WaitUntilPresent(By.XPath("//*[@id=\"login_password\"]"), cancellationToken);
            passField.Clear();
            passField.SendKeys(currentPassword);

            AppLogger.Info("Clicando no botão 'Alterar Senha'...");
            var changeBtn = WaitUntilPresent(By.XPath("//*[@id=\"change_password_button\"]"), cancellationToken);
            changeBtn.Click();
            Thread.Sleep(1000);

            AppLogger.Info("Preenchendo nova senha e confirmação...");
            var newPassField = WaitUntilPresent(By.XPath("//*[@id=\"login_new_password\"]"), cancellationToken);
            newPassField.Clear();
            newPassField.SendKeys(newPassword);

            var confirmPassField = WaitUntilPresent(By.XPath("//*[@id=\"login_new_password_confirmed\"]"), cancellationToken);
            confirmPassField.Clear();
            confirmPassField.SendKeys(newPassword);

            var initialSnapshot = SnapshotDownloadDir();

            AppLogger.Info("Clicando em 'Avançar' para concluir alteração de senha e efetuar login...");
            var advanceBtn = WaitUntilPresent(By.XPath("//*[@id=\"login_change_password_button\"]"), cancellationToken);
            advanceBtn.Click();
            Thread.Sleep(1500);

            var tokenButtons = _driver.FindElements(By.XPath("//*[@id=\"mensagem\"]/p[3]/span/button"));
            if (tokenButtons.Count > 0)
            {
                AppLogger.Info("Token solicitado com sucesso após alteração de senha.");
                tokenButtons[0].Click();
                Thread.Sleep(500);
            }

            var (hasMessages, messages) = CheckLoginMessages();
            if (hasMessages)
            {
                var pureTokens = messages.Where(IsPureNumericToken).Distinct().ToList();
                var systemMessages = messages.Where(m => !IsPureNumericToken(m)).Distinct().ToList();

                // Se houve erro de validação da nova senha (ex.: "Nova Senha igual a uma das 3 últimas"),
                // volta ao login, preenche usuário/senha atual, clica em Alterar Senha e pede outra nova senha.
                if (IsPasswordChangeRejected(systemMessages) || (pureTokens.Count == 0 && systemMessages.Count > 0 && tokenButtons.Count == 0))
                {
                    promptMessage = string.Join(" | ", systemMessages);
                    AppLogger.Warning($"SERPRO rejeitou a nova senha: {promptMessage}. Reiniciando fluxo de alteração de senha...");
                    continue;
                }

                StoreNumericTokens(messages);
            }

            var downloadedFile = WaitForDownload(initialSnapshot, cancellationToken);
            if (!string.IsNullOrEmpty(downloadedFile))
            {
                AppLogger.Info("Senha alterada e login efetuado com sucesso.");
                onPasswordChanged?.Invoke(newPassword);
                return downloadedFile;
            }

            promptMessage = "Não foi possível concluir o login após alterar a senha. Tente informar uma nova senha.";
        }

        LastAuthError = "Não foi possível concluir a alteração de senha expirada.";
        return null;
    }

    private static bool IsPureNumericToken(string text) =>
        Regex.IsMatch(text.Trim(), @"^\d{4,10}$");

    private static bool IsPasswordChangeRejected(List<string> systemMessages)
    {
        string[] rejectionKeywords =
        [
            "não foi possível",
            "nao foi possivel",
            "autoriza",
            "igual a uma das",
            "últimas",
            "ultimas",
            "inválid",
            "invalid",
            "não confere",
            "nao confere",
            "erro",
            "caracteres",
            "não permitid",
            "nao permitid"
        ];

        return systemMessages.Any(m =>
            rejectionKeywords.Any(k => m.Contains(k, StringComparison.OrdinalIgnoreCase)));
    }

    private void StoreNumericTokens(List<string> messages)
    {
        var numericTokens = messages.Where(IsPureNumericToken).Distinct().ToList();
        if (numericTokens.Count > 0)
        {
            foreach (var msg in numericTokens)
            {
                AppLogger.Info($"Token capturado: {msg}");
            }

            _storedToken = numericTokens;
            AppLogger.Info("Token armazenado para inserção no terminal 3270.");
        }
    }

    private static string? FindExpiredPasswordMessage(List<string> messages)
    {
        string[] expiredKeywords =
        [
            "expir",
            "vencid",
            "nova senha",
            "alterar",
            "trocar",
            "validade",
            "renovar"
        ];

        return messages.FirstOrDefault(m =>
            expiredKeywords.Any(k => m.Contains(k, StringComparison.OrdinalIgnoreCase)));
    }

    private void TryReloadHost()
    {
        try
        {
            _driver?.Navigate().GoToUrl(_config.Host);
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao recarregar a página: {ex.Message}");
        }
    }

    private IWebElement WaitUntilPresent(By locator, CancellationToken cancellationToken)
    {
        return _wait!.Until(driver =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var elements = driver.FindElements(locator);
            return elements.Count > 0 ? elements[0] : null;
        })!;
    }

    private (bool HasMessages, List<string> Messages) CheckLoginMessages()
    {
        try
        {
            if (_driver is null)
            {
                return (false, []);
            }

            string[] tokenXpaths =
            [
                "//span[@class='mensagem' and contains(text(), 'Senha nao confere')]",
                "//span[@class='mensagem' and contains(text(), 'Usuário não cadastrado')]",
                "//span[@class='mensagem']",
                "//*[@id='mensagem']"
            ];

            string[] keywords =
            [
                "senha", "usuário", "erro", "token", "expir", "alterar", "vencid", "validade", "renovar",
                "autoriza", "igual", "últimas", "ultimas", "inválid", "invalid", "não foi possível", "nao foi possivel"
            ];
            var messages = new List<string>();

            foreach (var xpath in tokenXpaths)
            {
                try
                {
                    var elements = _driver.FindElements(By.XPath(xpath));
                    foreach (var element in elements)
                    {
                        if (!element.Displayed)
                        {
                            continue;
                        }

                        var text = element.Text.Trim();
                        if (string.IsNullOrEmpty(text) || messages.Contains(text))
                        {
                            continue;
                        }

                        if (IsPureNumericToken(text))
                        {
                            messages.Add(text);
                            AppLogger.Info($"Token numérico detectado: {text}");
                        }
                        else if (keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase)))
                        {
                            messages.Add(text);
                            AppLogger.Info($"Mensagem de sistema detectada: {text}");
                        }
                    }
                }
                catch (Exception xpathEx)
                {
                    AppLogger.Debug($"Erro ao processar xpath {xpath}: {xpathEx.Message}");
                }
            }

            return messages.Count > 0 ? (true, messages) : (false, []);
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao verificar token: {ex.Message}");
            return (false, []);
        }
    }

    public (bool HasToken, List<string> Tokens) GetStoredToken()
    {
        if (_storedToken is { Count: > 0 })
        {
            return (true, _storedToken);
        }

        return (false, []);
    }

    public void DriverQuit()
    {
        if (_driver is not null)
        {
            try
            {
                _driver.Quit();
                _driver.Dispose();
                _driver = null;
                AppLogger.Info("WebDriver encerrado com sucesso.");
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Erro ao encerrar o WebDriver: {ex.Message}");
            }
        }
    }

    public void Dispose()
    {
        DriverQuit();
        GC.SuppressFinalize(this);
    }
}
