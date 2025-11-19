namespace Conversium.Models
{
    public class EmailInfo
    {
        public string Recipient { get; set; }
        public string Subject { get; set; }
        public string TextBody { get; set; } // Plain text version of the email body
        public string HTMLBody { get; set; } // HTML version of the email body
    }
}
