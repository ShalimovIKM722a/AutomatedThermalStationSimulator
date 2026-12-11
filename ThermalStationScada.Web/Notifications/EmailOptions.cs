namespace ThermalStationScada.Web.Notifications
{
    public class EmailOptions
    {
        public bool Enabled { get; set; }

        public string SmtpServer { get; set; } = "";

        public int SmtpPort { get; set; } = 587;

        public string SenderEmail { get; set; } = "";

        public string SenderPassword { get; set; } = "";

        public string RecipientEmail { get; set; } = "";

        public bool EnableSsl { get; set; } = true;
    }
}
