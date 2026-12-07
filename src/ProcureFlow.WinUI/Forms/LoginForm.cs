using DevExpress.XtraEditors;
using ProcureFlow.Business.Services;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

public class LoginForm : XtraForm
{
    private readonly AuthService _auth;
    private readonly TextEdit _username = new();
    private readonly TextEdit _password = new();
    private readonly SimpleButton _login = new();
    private readonly LabelControl _error = new();

    public LoginForm(AuthService auth)
    {
        _auth = auth;
        BuildUi();
    }

    private void BuildUi()
    {
        Text = "ProcureFlow - Giriş";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(420, 400);
        IconOptions.SvgImage = Icons.Get(Icons.Order);

        var logo = new PictureEdit { Location = new Point(170, 24), Size = new Size(80, 80), BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        logo.Properties.ShowMenu = false;
        logo.Properties.SizeMode = DevExpress.XtraEditors.Controls.PictureSizeMode.Zoom;
        logo.SvgImage = Icons.Get(Icons.Order);

        var title = new LabelControl { Text = "ProcureFlow", AutoSizeMode = LabelAutoSizeMode.None, Location = new Point(20, 110), Size = new Size(380, 34) };
        title.Appearance.Font = new Font("Segoe UI Semibold", 18f);
        title.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;

        var subtitle = new LabelControl { Text = "Satın Alma ve Tedarikçi Yönetim Sistemi", AutoSizeMode = LabelAutoSizeMode.None, Location = new Point(20, 146), Size = new Size(380, 20) };
        subtitle.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
        subtitle.Appearance.ForeColor = Color.Gray;

        _username.Location = new Point(60, 190);
        _username.Size = new Size(300, 28);
        _username.Properties.NullValuePrompt = "Kullanıcı adı";
        _username.Properties.ContextImageOptions.SvgImage = Icons.Get(Icons.User);
        _username.Properties.ContextImageOptions.SvgImageSize = new Size(16, 16);

        _password.Location = new Point(60, 228);
        _password.Size = new Size(300, 28);
        _password.Properties.NullValuePrompt = "Parola";
        _password.Properties.UseSystemPasswordChar = true;
        _password.Properties.ContextImageOptions.SvgImage = Icons.Get(Icons.Key);
        _password.Properties.ContextImageOptions.SvgImageSize = new Size(16, 16);

        _error.AutoSizeMode = LabelAutoSizeMode.None;
        _error.Location = new Point(20, 264);
        _error.Size = new Size(380, 20);
        _error.Appearance.ForeColor = Color.Firebrick;
        _error.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;

        _login.Text = "Giriş Yap";
        _login.Location = new Point(60, 290);
        _login.Size = new Size(300, 34);
        _login.Appearance.Font = new Font("Segoe UI Semibold", 10f);
        _login.Click += async (_, _) => await LoginAsync();

        var hint = new LabelControl
        {
            Text = "Demo: admin / Admin123!   •   satinalma / Satin123!",
            AutoSizeMode = LabelAutoSizeMode.None,
            Location = new Point(20, 350),
            Size = new Size(380, 20)
        };
        hint.Appearance.ForeColor = Color.Gray;
        hint.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;

        Controls.AddRange(new Control[] { logo, title, subtitle, _username, _password, _error, _login, hint });
        AcceptButton = _login;
        Shown += (_, _) => _username.Focus();
    }

    private async Task LoginAsync()
    {
        _error.Text = string.Empty;
        _login.Enabled = false;
        UseWaitCursor = true;
        try
        {
            await _auth.LoginAsync(_username.Text, _password.Text);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (ProcureFlow.Business.Common.BusinessRuleException ex)
        {
            _error.Text = ex.Message;
            _password.Text = string.Empty;
            _password.Focus();
        }
        catch (Exception ex)
        {
            Messages.ShowError(this, ex);
        }
        finally
        {
            UseWaitCursor = false;
            _login.Enabled = true;
        }
    }
}
