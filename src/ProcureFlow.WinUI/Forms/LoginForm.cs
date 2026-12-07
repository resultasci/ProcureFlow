using System.Drawing.Drawing2D;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using ProcureFlow.Business.Services;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>
/// İki bölmeli giriş ekranı: solda uygulamayı tanıtan renkli marka paneli, sağda giriş alanları.
/// </summary>
public class LoginForm : XtraForm
{
    private const int FormWidth = 880;
    private const int FormHeight = 520;
    private const int BrandWidth = 380;

    private readonly AuthService _auth;
    private readonly IServiceProvider _services;
    private readonly TextEdit _username = new();
    private readonly ButtonEdit _password = new();
    private readonly SimpleButton _login = new();
    private readonly LabelControl _error = new();

    public LoginForm(AuthService auth, IServiceProvider services)
    {
        _auth = auth;
        _services = services;
        BuildUi();
    }

    private void BuildUi()
    {
        Text = "ProcureFlow - Giriş";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(FormWidth, FormHeight);
        IconOptions.SvgImage = Icons.Get(Icons.Order);

        Controls.Add(BuildFormPanel());
        Controls.Add(new BrandPanel { Dock = DockStyle.Left, Width = BrandWidth });

        AcceptButton = _login;
        Shown += (_, _) => _username.Focus();
    }

    private Control BuildFormPanel()
    {
        var panel = new PanelControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
        const int left = 70;
        const int width = 360;

        var title = new LabelControl { Text = "Tekrar hoş geldiniz", AutoSizeMode = LabelAutoSizeMode.None, Location = new Point(left, 78), Size = new Size(width, 54) };
        title.Appearance.Font = new Font("Segoe UI Semibold", 20f);

        var subtitle = new LabelControl { Text = "Devam etmek için hesabınızla oturum açın.", AutoSizeMode = LabelAutoSizeMode.None, Location = new Point(left, 138), Size = new Size(width, 22) };
        subtitle.Appearance.ForeColor = Color.Gray;

        var userCaption = Caption("Kullanıcı adı", left, 186, width);
        _username.Location = new Point(left, 208);
        _username.Size = new Size(width, 34);
        _username.Properties.NullValuePrompt = "ör. admin";
        _username.Properties.ContextImageOptions.SvgImage = Icons.Get(Icons.User);
        _username.Properties.ContextImageOptions.SvgImageSize = new Size(16, 16);
        _username.Properties.AutoHeight = false;

        var passCaption = Caption("Parola", left, 256, width);
        _password.Location = new Point(left, 278);
        _password.Size = new Size(width, 34);
        _password.Properties.AutoHeight = false;
        _password.Properties.NullValuePrompt = "Parolanız";
        _password.Properties.UseSystemPasswordChar = true;
        _password.Properties.ContextImageOptions.SvgImage = Icons.Get(Icons.Key);
        _password.Properties.ContextImageOptions.SvgImageSize = new Size(16, 16);
        _password.Properties.Buttons.Clear();
        var eye = new EditorButton(ButtonPredefines.Glyph) { ToolTip = "Parolayı göster / gizle" };
        eye.ImageOptions.SvgImage = Icons.Get(Icons.Show);
        eye.ImageOptions.SvgImageSize = new Size(16, 16);
        _password.Properties.Buttons.Add(eye);
        _password.ButtonClick += (_, _) =>
        {
            var hidden = !_password.Properties.UseSystemPasswordChar;
            _password.Properties.UseSystemPasswordChar = hidden;
            eye.ImageOptions.SvgImage = Icons.Get(hidden ? Icons.Show : Icons.Hide);
        };

        _error.AutoSizeMode = LabelAutoSizeMode.None;
        _error.Location = new Point(left, 320);
        _error.Size = new Size(width, 22);
        _error.Appearance.ForeColor = StatusColors.Red;

        _login.Text = "Giriş Yap";
        _login.Location = new Point(left, 348);
        _login.Size = new Size(width, 40);
        _login.Appearance.Font = new Font("Segoe UI Semibold", 10.5f);
        _login.Appearance.BackColor = Color.FromArgb(30, 120, 215);
        _login.Appearance.ForeColor = Color.White;
        _login.Appearance.Options.UseBackColor = true;
        _login.Appearance.Options.UseForeColor = true;
        _login.Click += async (_, _) => await LoginAsync();

        var hint = new LabelControl
        {
            Text = "<b>Demo hesaplar</b>\r\nadmin / Admin123!   ·   satinalma / Satin123!",
            AllowHtmlString = true,
            AutoSizeMode = LabelAutoSizeMode.None,
            Location = new Point(left, 420),
            Size = new Size(width, 50)
        };
        hint.Appearance.ForeColor = Color.Gray;
        hint.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var forgot = new HyperlinkLabelControl { Text = "Parolamı unuttum", Location = new Point(left + width - 110, 394), Cursor = Cursors.Hand };
        forgot.HyperlinkClick += (_, _) => Messages.Info(this,
            "Güvenlik nedeniyle parolalar yalnızca sistem yöneticisi tarafından sıfırlanabilir.\n\n" +
            "Yöneticinize başvurun: Personel ekranında \"Parolayı Sıfırla\" ile size tek kullanımlık geçici bir parola verir. " +
            "O parolayla girdiğinizde kendi yeni parolanızı belirlemeniz istenir.");

        panel.Controls.AddRange(new Control[] { title, subtitle, userCaption, _username, passCaption, _password, _error, _login, forgot, hint });
        return panel;
    }

    private static LabelControl Caption(string text, int x, int y, int width)
    {
        var label = new LabelControl { Text = text, AutoSizeMode = LabelAutoSizeMode.None, Location = new Point(x, y), Size = new Size(width, 20) };
        label.Appearance.Font = new Font("Segoe UI Semibold", 9f);
        return label;
    }

    /// <summary>Yönetici parolayı sıfırladıysa, geçici parolayla giren kullanıcı önce kendi parolasını belirler.</summary>
    private bool ForcePasswordChange(string temporaryPassword)
    {
        using var profile = new ProfileForm(
            Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<EmployeeService>(_services),
            Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<ProcureFlow.Business.Common.UserSession>(_services),
            temporaryPassword);
        return profile.ShowDialog(this) == DialogResult.OK;
    }

    private async Task LoginAsync()
    {
        _error.Text = string.Empty;
        _login.Enabled = false;
        UseWaitCursor = true;
        try
        {
            var user = await _auth.LoginAsync(_username.Text, _password.Text);
            if (user.MustChangePassword && !ForcePasswordChange(_password.Text))
            {
                _auth.Logout();
                _error.Text = "Devam etmek için yeni parolanızı belirlemelisiniz.";
                _password.Text = string.Empty;
                return;
            }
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

    /// <summary>Degrade arka planlı, uygulamanın adını ve öne çıkan özelliklerini gösteren panel.</summary>
    private sealed class BrandPanel : Control
    {
        private static readonly string[] Features =
        {
            "Talep → onay → teklif → sipariş → fatura akışı",
            "Tedarikçi puanlama ve teklif karşılaştırma",
            "Gemini destekli analiz ve öneriler",
            "Rol bazlı yetkilendirme"
        };

        public BrandPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(24, 90, 180), Color.FromArgb(70, 50, 160), 60f))
                g.FillRectangle(bg, ClientRectangle);

            // Dekoratif yarı saydam daireler.
            using (var circle = new SolidBrush(Color.FromArgb(22, Color.White)))
            {
                g.FillEllipse(circle, Width - 170, -90, 300, 300);
                g.FillEllipse(circle, -120, Height - 190, 280, 280);
            }

            // Logo rozeti.
            var badge = new Rectangle(44, 64, 56, 56);
            using (var path = StatusColors.RoundedRectangle(badge, 14))
            using (var fill = new SolidBrush(Color.FromArgb(40, Color.White)))
                g.FillPath(fill, path);
            var svg = Icons.Get(Icons.Order);
            using var logo = svg is null ? null : new DevExpress.Utils.Svg.SvgBitmap(svg).Render(null, 1.4);
            if (logo is not null)
                g.DrawImage(logo, badge.X + (badge.Width - logo.Width) / 2, badge.Y + (badge.Height - logo.Height) / 2);

            using var white = new SolidBrush(Color.White);
            using var soft = new SolidBrush(Color.FromArgb(215, Color.White));
            using var titleFont = new Font("Segoe UI Semibold", 34f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var subFont = new Font("Segoe UI", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var featureFont = new Font("Segoe UI", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var footFont = new Font("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);

            // Satırlar ölçülerek alt alta dizilir; böylece farklı DPI ayarlarında metinler üst üste binmez.
            var textWidth = Width - 88f;
            float y = badge.Bottom + 16;
            y = Draw(g, "ProcureFlow", titleFont, white, 38, y, textWidth);
            y = Draw(g, "Satın Alma ve Tedarikçi Yönetim Sistemi", subFont, soft, 44, y, textWidth) + 28;
            foreach (var feature in Features)
            {
                var lineHeight = featureFont.GetHeight(g);
                g.FillEllipse(white, 46, y + lineHeight / 2 - 3, 6, 6);
                y = Draw(g, feature, featureFont, soft, 62, y, textWidth - 18) + 10;
            }

            const string footer = "© 2026 ProcureFlow · Kurumsal satın alma yönetimi";
            var footerHeight = g.MeasureString(footer, footFont, (int)textWidth).Height;
            g.DrawString(footer, footFont, soft, new RectangleF(44, Height - 24 - footerHeight, textWidth, footerHeight + 2));
        }

        private static float Draw(Graphics g, string text, Font font, Brush brush, float x, float y, float width)
        {
            var size = g.MeasureString(text, font, (int)width);
            g.DrawString(text, font, brush, new RectangleF(x, y, width, size.Height + 2));
            return y + size.Height;
        }
    }
}
