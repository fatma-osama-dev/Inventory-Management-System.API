using System.Net;
using System.Net.Mail;
using Inventory_Management_System.Application.Authentication;
using Microsoft.Extensions.Options;

namespace Inventory_Management_System.Infrastructure.Identity;

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    private readonly SmtpOptions _options = options.Value;

    public async Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Username) || string.IsNullOrWhiteSpace(_options.Password) || string.IsNullOrWhiteSpace(_options.From))
            throw new InvalidOperationException("SMTP credentials are not configured.");

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(_options.Username, _options.Password)
        };
        using var message = new MailMessage(_options.From, recipient, subject, body);
        await client.SendMailAsync(message, cancellationToken);
    }
}
