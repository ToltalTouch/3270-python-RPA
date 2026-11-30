namespace Terminal3270Rpa.UI;

public class ChangePasswordDialog : Form
{
    private readonly TextBox _txtNewPassword;
    private readonly TextBox _txtConfirmPassword;
    private readonly CheckBox _chkShowPasswords;
    private readonly Label _lblValidation;
    private readonly Button _btnConfirm;
    private readonly Button _btnCancel;

    public string NewPassword => _txtNewPassword.Text;

    public ChangePasswordDialog(string serproMessage)
    {
        Text = "Terminal HOD - Alterar Senha Expirada";
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // Ignora falha ao extrair ícone
        }
        Size = new Size(470, 335);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9.5F);
        BackColor = Color.FromArgb(245, 247, 250);

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = Color.FromArgb(180, 83, 9),
            Padding = new Padding(14, 8, 14, 8)
        };

        var lblHeaderTitle = new Label
        {
            Text = "Alteração de Senha Necessária",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(14, 8)
        };

        var formattedMessage = string.IsNullOrWhiteSpace(serproMessage)
            ? "Defina uma nova senha (máximo 12 caracteres) para continuar."
            : serproMessage.Replace("\r\n", " — ").Replace("\n", " — ");

        var lblHeaderSub = new Label
        {
            Text = formattedMessage,
            ForeColor = Color.FromArgb(255, 243, 224),
            Font = new Font("Segoe UI", 8.5F),
            AutoSize = true,
            MaximumSize = new Size(430, 40),
            Location = new Point(14, 32)
        };

        header.Controls.Add(lblHeaderTitle);
        header.Controls.Add(lblHeaderSub);

        var body = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 16, 18, 12)
        };

        var lblNew = new Label
        {
            Text = "Nova senha:",
            Location = new Point(18, 20),
            AutoSize = true
        };

        _txtNewPassword = new TextBox
        {
            Location = new Point(155, 17),
            Width = 260,
            MaxLength = 12,
            UseSystemPasswordChar = true,
            PlaceholderText = "Insira a nova senha (máx. 12)"
        };

        var lblConfirm = new Label
        {
            Text = "Confirmar senha:",
            Location = new Point(18, 56),
            AutoSize = true
        };

        _txtConfirmPassword = new TextBox
        {
            Location = new Point(155, 53),
            Width = 260,
            MaxLength = 12,
            UseSystemPasswordChar = true,
            PlaceholderText = "Confirme a nova senha"
        };

        _chkShowPasswords = new CheckBox
        {
            Text = "Mostrar senhas",
            Location = new Point(155, 86),
            AutoSize = true
        };
        _chkShowPasswords.CheckedChanged += (_, _) =>
        {
            bool hide = !_chkShowPasswords.Checked;
            _txtNewPassword.UseSystemPasswordChar = hide;
            _txtConfirmPassword.UseSystemPasswordChar = hide;
        };

        _lblValidation = new Label
        {
            Text = "Digite e confirme a nova senha.",
            ForeColor = Color.FromArgb(100, 110, 125),
            Font = new Font("Segoe UI", 8.8F, FontStyle.Italic),
            Location = new Point(18, 118),
            Size = new Size(400, 24)
        };

        _btnConfirm = new Button
        {
            Text = "Trocar Senha",
            Location = new Point(195, 162),
            Size = new Size(125, 36),
            BackColor = Color.FromArgb(0, 103, 192),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Enabled = false,
            DialogResult = DialogResult.OK,
            Cursor = Cursors.Hand
        };
        _btnConfirm.FlatAppearance.BorderSize = 0;

        _btnCancel = new Button
        {
            Text = "Cancelar",
            Location = new Point(328, 162),
            Size = new Size(88, 36),
            FlatStyle = FlatStyle.System,
            DialogResult = DialogResult.Cancel
        };

        _txtNewPassword.TextChanged += (_, _) => ValidatePasswords();
        _txtConfirmPassword.TextChanged += (_, _) => ValidatePasswords();

        body.Controls.AddRange(
        [
            lblNew, _txtNewPassword,
            lblConfirm, _txtConfirmPassword,
            _chkShowPasswords,
            _lblValidation,
            _btnConfirm, _btnCancel
        ]);

        Controls.Add(body);
        Controls.Add(header);

        AcceptButton = _btnConfirm;
        CancelButton = _btnCancel;
    }

    private void ValidatePasswords()
    {
        var p1 = _txtNewPassword.Text;
        var p2 = _txtConfirmPassword.Text;

        if (string.IsNullOrEmpty(p1) || string.IsNullOrEmpty(p2))
        {
            _lblValidation.Text = "Digite e confirme a nova senha.";
            _lblValidation.ForeColor = Color.FromArgb(100, 110, 125);
            _btnConfirm.Enabled = false;
            return;
        }

        if (!string.Equals(p1, p2, StringComparison.Ordinal))
        {
            _lblValidation.Text = "As senhas não conferem.";
            _lblValidation.ForeColor = Color.FromArgb(180, 35, 24);
            _btnConfirm.Enabled = false;
            return;
        }

        _lblValidation.Text = "Senhas conferem.";
        _lblValidation.ForeColor = Color.FromArgb(20, 128, 60);
        _btnConfirm.Enabled = true;
    }
}
