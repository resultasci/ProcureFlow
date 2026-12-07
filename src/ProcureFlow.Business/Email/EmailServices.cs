using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Approvals;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Business.Email;

/// <summary>
/// E-posta ayarları (appsettings.json → "Email"). Varsayılan olarak kapalıdır; açılmazsa bildirimler yalnızca
/// program içindeki bildirim merkezinde görünür. Parola dosyaya yazılmamalı, PROCUREFLOW_Email__Password
/// ortam değişkeniyle verilmelidir.
/// </summary>
public sealed class EmailOptions
{
    public bool Enabled { get; set; }
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "ProcureFlow";

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromAddress);
}

public sealed record EmailMessage(IReadOnlyList<string> To, string Subject, string Body);

public interface IEmailSender
{
    bool IsEnabled { get; }
    Task SendAsync(EmailMessage message);
}

/// <summary>
/// SMTP ile gönderir. Gönderim arka planda yapılır: e-posta sunucusu yavaşsa ya da erişilemiyorsa kullanıcı
/// beklemez ve iş akışı (onay, ret) asla e-posta hatası yüzünden başarısız olmaz. Hatalar günlüğe yazılır.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;

    public SmtpEmailSender(EmailOptions options) => _options = options;

    public bool IsEnabled => _options.IsConfigured;

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProcureFlow", "email.log");

    public Task SendAsync(EmailMessage message)
    {
        if (!IsEnabled || message.To.Count == 0) return Task.CompletedTask;
        _ = Task.Run(() => SendNowAsync(message));
        return Task.CompletedTask;
    }

    /// <summary>Beklenen gönderim (ayar ekranındaki "Deneme e-postası" için); hata fırlatır.</summary>
    public async Task SendNowAsync(EmailMessage message)
    {
        try
        {
            using var client = new SmtpClient(_options.Host, _options.Port) { EnableSsl = _options.UseSsl, Timeout = 15000 };
            if (!string.IsNullOrWhiteSpace(_options.UserName))
                client.Credentials = new NetworkCredential(_options.UserName, _options.Password);
            using var mail = new MailMessage { From = new MailAddress(_options.FromAddress!, _options.FromName), Subject = message.Subject, Body = message.Body };
            foreach (var to in message.To) mail.To.Add(to);
            await client.SendMailAsync(mail);
        }
        catch (Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                await File.AppendAllTextAsync(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} '{message.Subject}' gönderilemedi: {ex.Message}{Environment.NewLine}");
            }
            catch { /* günlük yazılamazsa da iş akışı etkilenmemeli */ }
            throw;
        }
    }
}

/// <summary>
/// Satın alma iş akışındaki önemli anlarda ilgili kişilere e-posta yollar: talep onaya gelince sıradaki
/// onaycılara, karar verilince talep sahibine. E-posta kapalıysa hiçbir şey yapmaz; hata iş akışını durdurmaz.
/// </summary>
public class WorkflowMailer
{
    private readonly IEmailSender _sender;
    private readonly ProcureFlowDbContext _db;
    private readonly ApprovalChain _chain;

    public WorkflowMailer(IEmailSender sender, ProcureFlowDbContext db, ApprovalChain chain)
    {
        _sender = sender;
        _db = db;
        _chain = chain;
    }

    /// <summary>Talep onaya gönderildi ya da bir üst seviyeye iletildi: sıradaki seviyede imza yetkisi olanlara.</summary>
    public async Task PendingApprovalAsync(PurchaseRequest request)
    {
        if (!_sender.IsEnabled) return;
        try
        {
            var level = _chain.PendingLevel(request);
            if (level is null) return;
            var candidates = await _db.Employees.AsNoTracking()
                .Where(e => e.IsActive && e.Email != null && e.Email != "" && e.Id != request.RequesterId).ToListAsync();
            var to = candidates.Where(e => level.CanApprove(e, request, out _)).Select(e => e.Email!).Distinct().ToList();
            await _sender.SendAsync(new EmailMessage(to,
                $"Onayınızı bekleyen talep: {request.RequestNo} · {request.Title}",
                $"Merhaba,\n\n{request.RequestNo} numaralı \"{request.Title}\" talebi {level.Name} onayınızı bekliyor.\n" +
                $"Tahmini tutar: {request.EstimatedTotal:N2} TL\n\n" +
                "ProcureFlow'da Satın Alma Talepleri ekranından inceleyip onaylayabilir veya reddedebilirsiniz.\n\nProcureFlow"));
        }
        catch { /* e-posta hatası onay akışını etkilemez */ }
    }

    /// <summary>Talep onaylandı ya da reddedildi: talep sahibine.</summary>
    public async Task DecisionAsync(PurchaseRequest request, bool approved)
    {
        if (!_sender.IsEnabled) return;
        try
        {
            var email = await _db.Employees.AsNoTracking().Where(e => e.Id == request.RequesterId).Select(e => e.Email).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(email)) return;
            var body = approved
                ? $"Merhaba,\n\n{request.RequestNo} numaralı \"{request.Title}\" talebiniz onaylandı. Satın alma birimi teklif sürecini başlatacak.\n\nProcureFlow"
                : $"Merhaba,\n\n{request.RequestNo} numaralı \"{request.Title}\" talebiniz reddedildi.\nGerekçe: {request.RejectionReason}\n\n" +
                  "Talebi düzenleyip yeniden onaya gönderebilirsiniz.\n\nProcureFlow";
            await _sender.SendAsync(new EmailMessage([email],
                $"Talebiniz {(approved ? "onaylandı" : "reddedildi")}: {request.RequestNo}", body));
        }
        catch { /* e-posta hatası onay akışını etkilemez */ }
    }
}
