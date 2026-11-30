# Automação Terminal 3270 (SERPRO Mainframe) — C# (.NET 8)

Aplicação desktop em **C# (.NET 8 / Windows Forms)** para automatizar a autenticação, troca de senha expirada, lançamento e manutenção de sessão ativa (*keep-alive / anti-timeout* em segundo plano) no **Terminal 3270 (IBM Host On-Demand — SERPRO)**.

---

## Principais Recursos

### Interface Gráfica (Windows Forms)
- **Login com CPF e Senha**: inclui opção de exibir/ocultar senha e detecção de erros de autenticação (ex.: *"Senha nao confere"*, *"Usuário não cadastrado"*), exibindo um banner de alerta na própria janela com botão **Tentar Novamente**.
- **Salvamento local opcional e seguro**: quando marcado, as credenciais são salvas criptografadas via **Windows DPAPI (`CurrentUser`)** exclusivamente no perfil local do usuário (`%LOCALAPPDATA%\Terminal3270Rpa\credentials.dat`) — **nunca** na pasta compartilhada da automação. As credenciais só são gravadas após login bem-sucedido e podem ser removidas a qualquer momento pelo botão **Limpar dados salvos**.
- **Log em tempo real**: console colorido integrado à janela (`INFO`, `WARNING`, `ERROR`), gravação automática em arquivo local (`%LOCALAPPDATA%\Terminal3270Rpa\logs\mainframe_automation.log`) e atalho para abrir a pasta de logs.
- **Parada completa do HOD**: ao clicar em **Parar**, a automação é interrompida e **toda a interface do IBM Host On-Demand** (Terminal 3270, janelas e processos Java `javaw`/`jp2launcher` associados) é encerrada automaticamente.

### Troca Automática de Senha Expirada
- Ao detectar mensagem de senha expirada no portal SERPRO, abre automaticamente a janela **Alterar Senha** ([ChangePasswordDialog.cs](src/Terminal3270Rpa/UI/ChangePasswordDialog.cs)).
- Compara em tempo real os campos **Nova senha** e **Confirmar senha** (limite de 12 caracteres) e mantém o botão **Trocar Senha** desabilitado enquanto não forem idênticos.
- Retorna automaticamente à tela de login do SERPRO, preenche CPF e senha atual, clica em **Alterar Senha**, preenche a nova senha e confirmação, clica em **Avançar**, conclui o login e atualiza a senha na tela e no armazenamento local criptografado (se habilitado).

### Atualização Automática do Edge WebDriver
- Antes de iniciar o navegador, compara a versão do **Microsoft Edge** instalado com o `msedgedriver.exe` local.
- Caso esteja ausente ou desatualizado, executa silenciosamente `winget upgrade / install Microsoft.EdgeDriver` e sincroniza o binário automaticamente.
- Se o catálogo do `winget` estiver atrás da versão instalada do Edge ou indisponível, recorre automaticamente ao **Selenium Manager** (embutido no Selenium 4).

### Anti-Timeout em Segundo Plano (Sem Trocar de Janela)
- Mantém a sessão do Terminal 3270 ativa enviando `F5` diretamente ao maior controle `SunAwtCanvas` (Java AWT do IBM HOD) via `PostMessage` (`WM_ACTIVATE` / `WM_SETFOCUS` lógicos + `WM_KEYDOWN` / `WM_KEYUP`), **sem roubar foco e sem alternar janelas**.
- Intervalo (padrão **35 segundos**), duração total (padrão **10 minutos**) e modo de execução configuráveis diretamente na interface.
- Pausa automaticamente o envio caso detecte digitação ativa do usuário dentro do terminal e encerra o loop se a janela do terminal for fechada manualmente.

---

## Estrutura do Projeto

```text
Terminal3270Rpa.sln
├── src/
│   └── Terminal3270Rpa/
│       ├── Terminal3270Rpa.csproj
│       ├── Program.cs                        # Ponto de entrada WinForms
│       ├── Config/
│       │   └── AppConfig.cs                  # URL, timeouts, keep-alive e caminhos locais (%LOCALAPPDATA%)
│       ├── Infrastructure/
│       │   ├── AppLogger.cs                  # Logger thread-safe (arquivo local + evento para UI)
│       │   ├── EdgeDriverUpdater.cs          # Verificação de versão e atualização via winget / Selenium Manager
│       │   └── Win32Automation.cs            # P/Invoke Win32 (EnumWindows, PostMessage, SendInput, encerramento HOD)
│       ├── Services/
│       │   ├── LocalCredentialStore.cs       # Armazenamento local criptografado com Windows DPAPI
│       │   ├── DownloadTerminalService.cs    # Selenium Headless Edge, troca de senha expirada, token e .jsp
│       │   ├── Mainframe3270Automation.cs    # Reconhecimento do terminal, inserção de token e anti-timeout
│       │   └── Open3270Orchestrator.cs       # Orquestração completa do ciclo de vida e limpeza de temporários
│       ├── UI/
│       │   ├── MainForm.cs                   # Janela principal (login, configurações, alertas e log em tempo real)
│       │   └── ChangePasswordDialog.cs       # Diálogo modal de alteração de senha expirada com validação
│       └── Drivers/
│           └── msedgedriver.exe              # EdgeDriver empacotado
├── .gitignore
└── README.md
```

---

## Pré-requisitos

- **Sistema Operacional**: Windows 10 ou 11 (64-bit)
- **Runtime / SDK**: .NET 8 Desktop Runtime (para executar) ou .NET 8 SDK (para compilar)
- **Navegador**: Microsoft Edge instalado
- **WinGet** *(opcional, recomendado)*: utilizado para atualização automática do `Microsoft.EdgeDriver`
- **Ambiente Java / HOD**: configurado para abrir arquivos `.jsp` do Host On-Demand SERPRO

---

## Como Executar e Publicar

### Executar em desenvolvimento
```powershell
dotnet run --project src\Terminal3270Rpa\Terminal3270Rpa.csproj
```

### Compilar em modo Release
```powershell
dotnet build Terminal3270Rpa.sln -c Release
```

### Publicar executável único autocontido (não exige .NET 8 na máquina do usuário)
```powershell
dotnet publish src\Terminal3270Rpa\Terminal3270Rpa.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish\win-x64
```

---

## Segurança e Dados Locais

- **Credenciais**: nunca são gravadas na pasta do projeto ou em rede. Quando o usuário opta por salvar, os dados ficam criptografados via DPAPI (`DataProtectionScope.CurrentUser`) em `%LOCALAPPDATA%\Terminal3270Rpa\credentials.dat`, legíveis apenas pela conta Windows do próprio usuário na mesma máquina.
- **Arquivos temporários**: todos os arquivos `.jsp` baixados são removidos automaticamente após o lançamento do emulador.
- **Logs**: armazenados localmente em `%LOCALAPPDATA%\Terminal3270Rpa\logs\mainframe_automation.log`, evitando conflitos quando vários usuários executam a ferramenta a partir de uma pasta compartilhada.
