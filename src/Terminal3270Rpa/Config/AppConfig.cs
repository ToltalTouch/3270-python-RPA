namespace Terminal3270Rpa.Config;

public class AppConfig
{
    // Link para download do token de acesso ao SERPRO
    public string Host { get; set; } = "https://hod.serpro.gov.br/a83016cv/";

    // Tamanho padrão da tela do terminal 3270
    public int LineWidth { get; set; } = 82;

    // Tempo de espera padrão para ações (segundos)
    public int DefaultTimeout { get; set; } = 60;
    public int ElementWaitTimeout { get; set; } = 260;
    public int SecurityCheckTimeout { get; set; } = 15;
    public int TerminalRecognitionTimeout { get; set; } = 40;
    public int ConnectionCheckInterval { get; set; } = 20;

    // Tentativas máximas para reconexão
    public int MaxRetries { get; set; } = 3;

    // Configurações do mecanismo anti-timeout (keep-alive)
    public bool UseBackgroundKeepAlive { get; set; } = true;
    public int KeepAliveIntervalSeconds { get; set; } = 35;
    public int KeepAliveDurationSeconds { get; set; } = 600;

    // Extensões e padrões de janelas
    public List<string> DownloadFileExtensions { get; set; } = [".jsp"];
    public List<string> SecurityWarningPatterns { get; set; } = [".*Advertência de Segurança.*"];
    public List<string> TerminalPatterns { get; set; } = [".*Terminal 3270.*"];

    // Pasta local do usuário (nunca na pasta compartilhada da automação)
    public string LocalDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Terminal3270Rpa");

    // Arquivo local de credenciais criptografadas (DPAPI)
    public string LocalCredentialsFile => Path.Combine(LocalDataDir, "credentials.dat");

    // Pasta e arquivo local de logs
    public string LogsDir => Path.Combine(LocalDataDir, "logs");
    public string LogFile => Path.Combine(LogsDir, "mainframe_automation.log");

    // Caminho padrão para diretório de download do usuário logado
    public string DownloadDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    // Caminho para o driver do Edge
    public string EdgePath =>
        Path.Combine(AppContext.BaseDirectory, "Drivers", "msedgedriver.exe");
}
