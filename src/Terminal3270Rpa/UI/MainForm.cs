using System.Diagnostics;
using Terminal3270Rpa.Config;
using Terminal3270Rpa.Infrastructure;
using Terminal3270Rpa.Services;

namespace Terminal3270Rpa.UI;

public class MainForm : Form
{
    private readonly AppConfig _config;
    private readonly LocalCredentialStore _credentialStore;
    private Open3270Orchestrator? _activeOrchestrator;
    private CancellationTokenSource? _cts;
    private bool _isRunning;

    private Panel _pnlAuthError = null!;
    private Label _lblAuthError = null!;

    private TextBox _txtCpf = null!;
    private TextBox _txtPassword = null!;
    private CheckBox _chkShowPassword = null!;
    private CheckBox _chkSaveLocally = null!;
    private Button _btnClearSaved = null!;

    private NumericUpDown _numIntervalSeconds = null!;
    private NumericUpDown _numDurationMinutes = null!;
    private CheckBox _chkBackgroundKeepAlive = null!;

    private Button _btnStart = null!;
    private Button _btnStop = null!;
    private Button _btnClearLog = null!;
    private Button _btnOpenLogsFolder = null!;

    private RichTextBox _rtbLog = null!;
    private ToolStripStatusLabel _lblStatus = null!;

    public MainForm(AppConfig config)
    {
        _config = config;
        _credentialStore = new LocalCredentialStore(_config);

        InitializeComponent();
        LoadSavedCredentials();

        AppLogger.LogReceived += OnLogReceived;
        AppLogger.Configure(_config.LogFile);
    }

    private void InitializeComponent()
    {
        Text = "Terminal HOD - SERPRO";
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // Usa ícone padrão caso não consiga extrair
        }
        Size = new Size(880, 640);
        MinimumSize = new Size(760, 540);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
        BackColor = Color.FromArgb(245, 247, 250);

        // Cabeçalho
        var headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = Color.FromArgb(27, 54, 93),
            Padding = new Padding(16, 10, 16, 10)
        };

        var lblTitle = new Label
        {
            Text = "Automação Terminal 3270 (SERPRO)",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(16, 10)
        };

        var lblSubtitle = new Label
        {
            Text = "Autenticação automática, atualização do EdgeDriver e anti-timeout em segundo plano",
            ForeColor = Color.FromArgb(200, 216, 236),
            Font = new Font("Segoe UI", 8.8F, FontStyle.Regular),
            AutoSize = true,
            Location = new Point(17, 36)
        };

        headerPanel.Controls.Add(lblTitle);
        headerPanel.Controls.Add(lblSubtitle);

        // Painel superior (Credenciais + Configurações)
        var topContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 205,
            Padding = new Padding(14, 12, 14, 6)
        };

        var topGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1
        };
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56F));
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));

        // Grupo: Credenciais
        var grpCredentials = new GroupBox
        {
            Text = "Credenciais de Acesso (SERPRO)",
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 8, 12, 8),
            Margin = new Padding(0, 0, 8, 0),
            BackColor = Color.White
        };

        var lblCpf = new Label { Text = "CPF:", Location = new Point(14, 30), AutoSize = true };
        _txtCpf = new TextBox
        {
            Location = new Point(80, 27),
            Width = 240,
            PlaceholderText = "Digite seu CPF"
        };

        var lblPass = new Label { Text = "Senha:", Location = new Point(14, 64), AutoSize = true };
        _txtPassword = new TextBox
        {
            Location = new Point(80, 61),
            Width = 240,
            UseSystemPasswordChar = true,
            PlaceholderText = "Digite sua senha"
        };

        _chkShowPassword = new CheckBox
        {
            Text = "Mostrar",
            Location = new Point(328, 63),
            AutoSize = true
        };
        _chkShowPassword.CheckedChanged += (_, _) =>
        {
            _txtPassword.UseSystemPasswordChar = !_chkShowPassword.Checked;
        };

        _chkSaveLocally = new CheckBox
        {
            Text = "Salvar dados localmente neste computador (criptografado)",
            Location = new Point(14, 100),
            AutoSize = true
        };

        var lblLocalNote = new Label
        {
            Text = "Salvo apenas no seu perfil Windows (%LOCALAPPDATA%), nunca na pasta de rede.",
            ForeColor = Color.FromArgb(95, 105, 120),
            Font = new Font("Segoe UI", 8F),
            Location = new Point(32, 124),
            AutoSize = true
        };

        _btnClearSaved = new Button
        {
            Text = "Limpar dados salvos",
            Location = new Point(14, 148),
            Size = new Size(150, 28),
            FlatStyle = FlatStyle.System
        };
        _btnClearSaved.Click += BtnClearSaved_Click;

        grpCredentials.Controls.AddRange(
        [
            lblCpf, _txtCpf,
            lblPass, _txtPassword, _chkShowPassword,
            _chkSaveLocally, lblLocalNote, _btnClearSaved
        ]);

        // Grupo: Configurações e Controle
        var grpControl = new GroupBox
        {
            Text = "Anti-Timeout e Execução",
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 8, 12, 8),
            Margin = new Padding(8, 0, 0, 0),
            BackColor = Color.White
        };

        var lblInterval = new Label { Text = "Intervalo (seg):", Location = new Point(14, 30), AutoSize = true };
        _numIntervalSeconds = new NumericUpDown
        {
            Location = new Point(122, 27),
            Width = 72,
            Minimum = 5,
            Maximum = 600,
            Value = _config.KeepAliveIntervalSeconds
        };

        var lblDuration = new Label { Text = "Duração (min):", Location = new Point(206, 30), AutoSize = true };
        _numDurationMinutes = new NumericUpDown
        {
            Location = new Point(304, 27),
            Width = 62,
            Minimum = 1,
            Maximum = 480,
            Value = Math.Max(1, _config.KeepAliveDurationSeconds / 60)
        };

        _chkBackgroundKeepAlive = new CheckBox
        {
            Text = "Manter ativo em segundo plano (sem trocar janela)",
            Location = new Point(14, 64),
            AutoSize = true,
            Checked = _config.UseBackgroundKeepAlive
        };

        _btnStart = new Button
        {
            Text = "Iniciar Automação",
            Location = new Point(14, 110),
            Size = new Size(175, 40),
            BackColor = Color.FromArgb(0, 103, 192),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _btnStart.FlatAppearance.BorderSize = 0;
        _btnStart.Click += BtnStart_Click;

        _btnStop = new Button
        {
            Text = "Parar",
            Location = new Point(200, 110),
            Size = new Size(110, 40),
            BackColor = Color.FromArgb(196, 43, 28),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Enabled = false,
            Cursor = Cursors.Hand
        };
        _btnStop.FlatAppearance.BorderSize = 0;
        _btnStop.Click += BtnStop_Click;

        grpControl.Controls.AddRange(
        [
            lblInterval, _numIntervalSeconds,
            lblDuration, _numDurationMinutes,
            _chkBackgroundKeepAlive,
            _btnStart, _btnStop
        ]);

        topGrid.Controls.Add(grpCredentials, 0, 0);
        topGrid.Controls.Add(grpControl, 1, 0);
        topContainer.Controls.Add(topGrid);

        // Banner de erro de autenticação (exibido quando CPF/senha estiverem incorretos)
        _pnlAuthError = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            Visible = false,
            Padding = new Padding(14, 2, 14, 4)
        };

        var authErrorInner = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(253, 236, 234),
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(12, 8, 12, 8)
        };

        _lblAuthError = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(164, 38, 44),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        authErrorInner.Controls.Add(_lblAuthError);
        _pnlAuthError.Controls.Add(authErrorInner);

        // Painel de Log
        var logContainer = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 4, 14, 10)
        };

        var logHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 34
        };

        var lblLogTitle = new Label
        {
            Text = "Log de Execução em Tempo Real",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(40, 50, 65),
            AutoSize = true,
            Location = new Point(0, 7)
        };

        _btnOpenLogsFolder = new Button
        {
            Text = "Abrir pasta de logs",
            Size = new Size(135, 26),
            Dock = DockStyle.Right,
            FlatStyle = FlatStyle.System
        };
        _btnOpenLogsFolder.Click += BtnOpenLogsFolder_Click;

        var spacer = new Panel { Width = 8, Dock = DockStyle.Right };

        _btnClearLog = new Button
        {
            Text = "Limpar Log",
            Size = new Size(95, 26),
            Dock = DockStyle.Right,
            FlatStyle = FlatStyle.System
        };
        _btnClearLog.Click += (_, _) => _rtbLog.Clear();

        logHeader.Controls.Add(lblLogTitle);
        logHeader.Controls.Add(_btnClearLog);
        logHeader.Controls.Add(spacer);
        logHeader.Controls.Add(_btnOpenLogsFolder);

        _rtbLog = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = Color.FromArgb(30, 30, 30),
            ForeColor = Color.FromArgb(220, 220, 220),
            Font = new Font("Consolas", 9.5F),
            BorderStyle = BorderStyle.FixedSingle,
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Both
        };

        logContainer.Controls.Add(_rtbLog);
        logContainer.Controls.Add(logHeader);

        // Barra de status
        var statusStrip = new StatusStrip
        {
            BackColor = Color.FromArgb(232, 236, 242)
        };
        _lblStatus = new ToolStripStatusLabel("Pronto")
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var lblLocalPath = new ToolStripStatusLabel($"Armazenamento local: {_config.LocalDataDir}")
        {
            ForeColor = Color.FromArgb(90, 100, 115)
        };
        statusStrip.Items.Add(_lblStatus);
        statusStrip.Items.Add(lblLocalPath);

        // Ordem de adição importa para Dock
        Controls.Add(logContainer);
        Controls.Add(_pnlAuthError);
        Controls.Add(topContainer);
        Controls.Add(headerPanel);
        Controls.Add(statusStrip);

        AcceptButton = _btnStart;
        FormClosing += MainForm_FormClosing;
    }

    private void LoadSavedCredentials()
    {
        var saved = _credentialStore.Load();
        if (saved is not null)
        {
            _txtCpf.Text = saved.Username;
            _txtPassword.Text = saved.Password;
            _chkSaveLocally.Checked = true;
            _btnClearSaved.Enabled = true;
        }
        else
        {
            _btnClearSaved.Enabled = _credentialStore.HasSavedCredentials();
        }
    }

    private void BtnClearSaved_Click(object? sender, EventArgs e)
    {
        _credentialStore.Clear();
        _chkSaveLocally.Checked = false;
        _txtCpf.Clear();
        _txtPassword.Clear();
        _btnClearSaved.Enabled = false;
    }

    private void BtnOpenLogsFolder_Click(object? sender, EventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_config.LogsDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = _config.LogsDir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Erro ao abrir pasta de logs: {ex.Message}");
        }
    }

    private async void BtnStart_Click(object? sender, EventArgs e)
    {
        if (_isRunning)
        {
            return;
        }

        var cpf = _txtCpf.Text.Trim();
        var password = _txtPassword.Text;

        if (string.IsNullOrWhiteSpace(cpf) || string.IsNullOrWhiteSpace(password))
        {
            MessageBox.Show(
                this,
                "Informe o CPF e a senha para iniciar a automação.",
                "Dados obrigatórios",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        HideAuthError();

        if (!_chkSaveLocally.Checked && _credentialStore.HasSavedCredentials())
        {
            _credentialStore.Clear();
            _btnClearSaved.Enabled = false;
        }

        _config.KeepAliveIntervalSeconds = (int)_numIntervalSeconds.Value;
        _config.KeepAliveDurationSeconds = (int)_numDurationMinutes.Value * 60;
        _config.UseBackgroundKeepAlive = _chkBackgroundKeepAlive.Checked;

        SetRunningState(true);
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _activeOrchestrator = new Open3270Orchestrator(_config);
        var orchestrator = _activeOrchestrator;
        bool shouldSaveLocally = _chkSaveLocally.Checked;
        bool authFailed = false;
        string currentPassword = password;

        try
        {
            await Task.Run(() => orchestrator.Run(
                cpf,
                password,
                UpdateStatus,
                errorMsg =>
                {
                    authFailed = true;
                    ShowAuthError(errorMsg);
                },
                () =>
                {
                    if (shouldSaveLocally)
                    {
                        try
                        {
                            _credentialStore.Save(cpf, currentPassword);
                        }
                        catch (Exception ex)
                        {
                            AppLogger.Error($"Erro ao salvar credenciais localmente: {ex.Message}");
                        }
                    }
                },
                PromptForNewPassword,
                newPassword =>
                {
                    currentPassword = newPassword;
                    UpdatePasswordField(newPassword);
                },
                token), token);
        }
        catch (OperationCanceledException)
        {
            UpdateStatus("Execução interrompida pelo usuário.");
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetRunningState(false);

            if (authFailed)
            {
                _btnStart.Text = "Tentar Novamente";
                _txtPassword.Focus();
                _txtPassword.SelectAll();
            }
            else
            {
                _btnStart.Text = "Iniciar Automação";
            }
        }
    }

    private async void BtnStop_Click(object? sender, EventArgs e)
    {
        if (_cts is not null && !_cts.IsCancellationRequested)
        {
            AppLogger.Warning("Solicitando interrupção da automação e fechamento da interface do HOD...");
            UpdateStatus("Encerrando automação e fechando interface do HOD...");
            _btnStop.Enabled = false;
            _cts.Cancel();

            var orchestrator = _activeOrchestrator;
            await Task.Run(() =>
            {
                if (orchestrator is not null)
                {
                    orchestrator.CloseHodInterface();
                }
                else
                {
                    Win32Automation.CloseAllHodInterfaces();
                }
            });
        }
    }

    private void ShowAuthError(string errorMessage)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(() => ShowAuthError(errorMessage));
            return;
        }

        _lblAuthError.Text = $"Erro de login detectado: {errorMessage}. Corrija CPF/senha e clique em \"Tentar Novamente\".";
        _pnlAuthError.Visible = true;
    }

    private void HideAuthError()
    {
        _pnlAuthError.Visible = false;
        _lblAuthError.Text = string.Empty;
    }

    private string? PromptForNewPassword(string serproMessage)
    {
        if (IsDisposed)
        {
            return null;
        }

        if (InvokeRequired)
        {
            return Invoke(() => PromptForNewPassword(serproMessage));
        }

        UpdateStatus("Senha expirada. Aguardando definição de nova senha...");
        using var dialog = new ChangePasswordDialog(serproMessage);
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.NewPassword : null;
    }

    private void UpdatePasswordField(string newPassword)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(() => UpdatePasswordField(newPassword));
            return;
        }

        _txtPassword.Text = newPassword;
    }

    private void SetRunningState(bool running)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => SetRunningState(running));
            return;
        }

        _isRunning = running;
        _btnStart.Enabled = !running;
        _btnStop.Enabled = running;
        _txtCpf.Enabled = !running;
        _txtPassword.Enabled = !running;
        _chkShowPassword.Enabled = !running;
        _chkSaveLocally.Enabled = !running;
        _btnClearSaved.Enabled = !running && _credentialStore.HasSavedCredentials();
        _numIntervalSeconds.Enabled = !running;
        _numDurationMinutes.Enabled = !running;
        _chkBackgroundKeepAlive.Enabled = !running;
    }

    private void UpdateStatus(string status)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(() => UpdateStatus(status));
            return;
        }

        _lblStatus.Text = status;
    }

    private void OnLogReceived(LogEntry entry)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => AppendLogEntry(entry));
            }
            catch
            {
                // Ignora se a janela estiver fechando
            }
            return;
        }

        AppendLogEntry(entry);
    }

    private void AppendLogEntry(LogEntry entry)
    {
        if (_rtbLog.IsDisposed)
        {
            return;
        }

        var color = entry.Level switch
        {
            AppLogLevel.Error => Color.FromArgb(244, 135, 113),
            AppLogLevel.Warning => Color.FromArgb(235, 200, 80),
            AppLogLevel.Debug => Color.FromArgb(145, 150, 160),
            _ => Color.FromArgb(220, 224, 230)
        };

        _rtbLog.SelectionStart = _rtbLog.TextLength;
        _rtbLog.SelectionLength = 0;
        _rtbLog.SelectionColor = color;
        _rtbLog.AppendText(entry.FormattedLine + Environment.NewLine);
        _rtbLog.SelectionColor = _rtbLog.ForeColor;
        _rtbLog.ScrollToCaret();
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        AppLogger.LogReceived -= OnLogReceived;
        if (_cts is not null && !_cts.IsCancellationRequested)
        {
            _cts.Cancel();
        }
    }
}
