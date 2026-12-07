using DevExpress.XtraEditors;
using DevExpress.XtraLayout;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Oturumdaki kullanıcının bilgileri ve parola değiştirme.</summary>
public sealed class ProfileForm : XtraForm
{
    private readonly EmployeeService _employees;
    private readonly UserSession _session;
    private readonly TextEdit _current = PasswordBox("Mevcut parolanız");
    private readonly TextEdit _new = PasswordBox("En az 8 karakter, harf ve rakam");
    private readonly TextEdit _repeat = PasswordBox("Yeni parolayı tekrar yazın");
    private readonly LabelControl _message = new();
    private readonly SimpleButton _save = new() { Text = "Parolayı Değiştir" };

    private readonly bool _forced;

    /// <param name="temporaryPassword">Doluysa zorunlu parola değişikliği: mevcut parola alanı gizlenir, pencere başarıyla kapanır.</param>
    public ProfileForm(EmployeeService employees, UserSession session, string? temporaryPassword = null)
    {
        _employees = employees;
        _session = session;
        _forced = temporaryPassword is not null;
        var user = session.RequireUser();

        Text = _forced ? "Yeni Parola Belirleyin" : "Profilim";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(520, 600);
        IconOptions.SvgImage = Icons.Get(Icons.User);

        var layout = new LayoutControl { Dock = DockStyle.Fill };
        Controls.Add(layout);
        layout.BeginUpdate();

        var info = layout.Root.AddGroup("Hesap Bilgileri");
        AddInfo(info, "Ad soyad", user.FullName);
        AddInfo(info, "Kullanıcı adı", user.Username);
        AddInfo(info, "Rol", EnumTexts.Get(user.Role));
        AddInfo(info, "Departman", user.Department?.Name ?? "-");
        AddInfo(info, "E-posta", string.IsNullOrWhiteSpace(user.Email) ? "-" : user.Email);

        var password = layout.Root.AddGroup(_forced ? "Yeni Parola" : "Parola Değiştir");
        if (_forced)
        {
            _current.Text = temporaryPassword;
            var notice = new LabelControl
            {
                Text = "Parolanız yönetici tarafından sıfırlandı. Devam etmek için yalnızca sizin bildiğiniz yeni bir parola belirleyin.",
                AutoSizeMode = LabelAutoSizeMode.Vertical
            };
            notice.Appearance.ForeColor = StatusColors.Orange;
            password.AddItem(string.Empty, notice).TextVisible = false;
        }
        else password.AddItem("Mevcut parola", _current);
        password.AddItem("Yeni parola", _new);
        password.AddItem("Yeni parola (tekrar)", _repeat);

        _message.AllowHtmlString = true;
        _message.AutoSizeMode = LabelAutoSizeMode.Vertical;
        var messageItem = password.AddItem(string.Empty, _message);
        messageItem.TextVisible = false;

        _save.ImageOptions.SvgImage = Icons.Get(Icons.Key);
        _save.ImageOptions.SvgImageSize = new Size(16, 16);
        var saveItem = password.AddItem(string.Empty, _save);
        saveItem.TextVisible = false;
        saveItem.SizeConstraintsType = SizeConstraintsType.Custom;
        saveItem.MinSize = saveItem.MaxSize = new Size(180, 36);
        layout.Root.AddItem(new EmptySpaceItem());
        layout.EndUpdate();

        _save.Click += async (_, _) => await ChangePasswordAsync();
        AcceptButton = _save;
        Shown += (_, _) => (_forced ? _new : _current).Focus();
    }

    private static TextEdit PasswordBox(string prompt)
    {
        var edit = new TextEdit();
        edit.Properties.UseSystemPasswordChar = true;
        edit.Properties.NullValuePrompt = prompt;
        return edit;
    }

    private static void AddInfo(LayoutControlGroup group, string caption, string value)
    {
        var label = new LabelControl { Text = value };
        label.Appearance.Font = new Font("Segoe UI Semibold", 9.5f);
        group.AddItem(caption, label);
    }

    private async Task ChangePasswordAsync()
    {
        if (_new.Text != _repeat.Text)
        {
            ShowMessage("Yeni parola ile tekrarı aynı değil.", error: true);
            _repeat.Focus();
            return;
        }

        _save.Enabled = false;
        try
        {
            await _employees.ChangePasswordAsync(_session.RequireUser().Id, _current.Text, _new.Text);
            _current.Text = _new.Text = _repeat.Text = string.Empty;
            Messages.Toast(Owner, "Parolanız değiştirildi. Bir sonraki girişte yeni parolanızı kullanın.", "Parola güncellendi");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (BusinessRuleException ex)
        {
            ShowMessage(ex.Message, error: true);
        }
        catch (Exception ex)
        {
            Messages.ShowError(this, ex);
        }
        finally
        {
            if (!IsDisposed) _save.Enabled = true;
        }
    }

    private void ShowMessage(string text, bool error)
    {
        _message.Text = text;
        _message.Appearance.ForeColor = error ? StatusColors.Red : StatusColors.Green;
    }
}
