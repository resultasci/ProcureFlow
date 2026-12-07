using ProcureFlow.DataAccess.Common;
using DevExpress.XtraBars.Alerter;
using DevExpress.XtraEditors;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Kullanıcıya gösterilen mesaj kutuları ve merkezi hata yönetimi.</summary>
public static class Messages
{
    private const string AppName = "ProcureFlow";

    /// <summary>Bir kayıt başka kullanıcıyla çakıştığında tetiklenir; ana pencere açık ekranı yeniler.</summary>
    public static event Action? ConcurrencyConflict;

    private static readonly AlertControl Alerts = new()
    {
        AutoFormDelay = 3500,
        FormLocation = AlertFormLocation.BottomRight,
        FormShowingEffect = AlertFormShowingEffect.SlideHorizontal,
        ShowPinButton = false,
        AllowHtmlText = true
    };

    /// <summary>
    /// İşlemin başarıyla bittiğini, kullanıcıyı durdurmadan köşede kısa süre görünen bir bildirimle söyler.
    /// Sahip pencere yoksa klasik mesaj kutusuna düşer.
    /// </summary>
    public static void Toast(IWin32Window? owner, string text, string caption = "İşlem tamamlandı")
    {
        if (owner is Form form && form.IsHandleCreated && form.Visible)
            Alerts.Show(form, caption, text);
        else
            Info(owner, text);
    }

    public static void Info(IWin32Window? owner, string text)
        => XtraMessageBox.Show(owner, text, AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void Warning(IWin32Window? owner, string text)
        => XtraMessageBox.Show(owner, text, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static bool Confirm(IWin32Window? owner, string text)
        => XtraMessageBox.Show(owner, text, AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    /// <summary>İstisnanın türüne göre uygun mesajı gösterir (try/catch blokları buraya yönlenir).</summary>
    public static void ShowError(IWin32Window? owner, Exception ex)
    {
        switch (ex)
        {
            case ValidationException v:
                XtraMessageBox.Show(owner, v.Message, "Eksik veya hatalı bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                break;
            case BusinessRuleException b:
                XtraMessageBox.Show(owner, b.Message, "İşlem yapılamadı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                break;
            case ConcurrencyConflictException c:
                XtraMessageBox.Show(owner, c.Message, "Kayıt başka biri tarafından değiştirildi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                // Eski veriyi gösteren düzenleme penceresi kapanır, ekran güncel verilerle yenilenir.
                if (owner is Form { Modal: true } dialog) dialog.DialogResult = DialogResult.Cancel;
                ConcurrencyConflict?.Invoke();
                break;
            case DbUpdateException db:
                XtraMessageBox.Show(owner,
                    "Kayıt veritabanına yazılamadı. Aynı bilgilerle başka bir kayıt olabilir.\n\nAyrıntı: " +
                    (db.InnerException?.Message ?? db.Message),
                    "Veritabanı hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                break;
            default:
                XtraMessageBox.Show(owner, "Beklenmeyen bir hata oluştu:\n\n" + ex.Message, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                break;
        }
    }
}
