    using System.Net;
    using System.Net.Mail;
    using Microsoft.Extensions.Options;

    namespace ThermalStationScada.Web.Notifications
    {
        public class EmailChannel : INotificationChannel
        {
            private readonly EmailOptions _options;
            private readonly ILogger<EmailChannel> _logger;

            public EmailChannel(
                IOptions<EmailOptions> options,
                ILogger<EmailChannel> logger)
            {
                _options = options.Value;
                _logger = logger;
            }

            public string Name
            {
                get { return "Email"; }
            }

            public bool IsConfigured
            {
                get
                {
                    return _options.Enabled
                        && !string.IsNullOrWhiteSpace(_options.SmtpServer)
                        && !string.IsNullOrWhiteSpace(_options.SenderEmail)
                        && !string.IsNullOrWhiteSpace(_options.SenderPassword)
                        && !string.IsNullOrWhiteSpace(_options.RecipientEmail);
                }
            }

            public async Task<bool> SendAsync(string message)
            {
                if (!IsConfigured)
                {
                    return false;
                }

                try
                {
                    using MailMessage mail = new MailMessage();

                    mail.From = new MailAddress(_options.SenderEmail);
                    mail.To.Add(_options.RecipientEmail);
                    mail.Subject = "Сповіщення SCADA";
                    mail.Body = message;
                    mail.IsBodyHtml = false;

                    using SmtpClient smtp = new SmtpClient(
                        _options.SmtpServer,
                        _options.SmtpPort);

                    smtp.Credentials = new NetworkCredential(
                        _options.SenderEmail,
                        _options.SenderPassword);

                    smtp.EnableSsl = _options.EnableSsl;
                    smtp.Timeout = 10000;

                    await smtp.SendMailAsync(mail);

                    return true;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        "Помилка відправлення Email: {Message}",
                        ex.Message);

                    return false;
                }
            }
        }
    }
