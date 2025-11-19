using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Azure.Messaging.ServiceBus;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq; // If you're using JObject
using Conversium.Models;
using static Conversium.Services.EmailTriggerService;
using System.Text;
using Conversium.Utilities;
using Markdig;
using static Microsoft.ApplicationInsights.MetricDimensionNames.TelemetryContext;

namespace Conversium.Services
{
    public class EmailTriggerService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailTriggerService> _logger;
        private readonly AzureTableStorageClientAccountsService _azureTableStorageClientAccountsService;
        public EmailTriggerService(IConfiguration configuration, ILogger<EmailTriggerService> logger, AzureTableStorageClientAccountsService azureTableStorageClientAccountsService)
        {
            _configuration = configuration;
            _logger = logger;
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;
        }

        public async Task<(bool FlagExists, bool EmailSent)> IfExistsSendContactDetails(JObject chatPromptObject, List<string> auditLogEntries, string sessionId, string clientId)
        {
            try
            {
                
                if (CheckEmailSendFlag(chatPromptObject))
                {
                    //if (!CheckIfEmailAlreadySent(auditLogEntries)) //DECIDED TO SEND MULTIPLE EMAILS ATM
                    //{
                        try
                        {
                            // Uncomment and use the actual method call when ready
                            await EnqueueEmailRequestAsync(chatPromptObject, sessionId, clientId);
                            //bool emailSent = false; // TEMP UNTIL EMAIL WORKING
                            _logger.LogInformation($"Email request successfully queued to Azure Service Bus for session ID: {sessionId}.");
                            return (true, true); // Flag exists and email sent status
                        }
                        catch (Exception ex)
                        {
                            // Log the exception if an error occurs while enqueueing the email
                            _logger.LogError(ex, $"An error occurred while attempting to enqueue the email request for session ID: {sessionId}.");
                            return (true, false); // Flag exists but an error prevented the email from being sent
                        }
                    //}
                    //else
                    //{
                    //    _logger.LogInformation($"Email already sent for session ID: {sessionId}. Skipping new email dispatch.");
                    //    return (true, false); // Flag exists but email was not sent because it was previously sent
                    //}
                }
                return (false, false); // Flag doesn't exist, email not sent
            }
            catch (Exception ex)
            {
                // Log any other exceptions that occur during the process
                _logger.LogError(ex, $"An unexpected error occurred while processing the response for session ID: {sessionId}.");
                return (false, false); // An error occurred, flag status and email sent status are false
            }
        }

        private bool CheckEmailSendFlag(JObject chatPromptObject)
        {
            // Fetch the flag value from app settings
            var emailSendFlag = _configuration["ContactUsEmailTrigger:EmailSendFlag"];

            // If the emailSendFlag is null or empty, log a warning and exit the method
            if (string.IsNullOrEmpty(emailSendFlag))
            {
                _logger.LogWarning("ContactUsEmailTrigger:EmailSendFlag is not configured in appsettings.json.");
                return false;
            }

            // Access the messages array
            var messages = chatPromptObject["messages"] as JArray;
            if (messages == null || !messages.Any())
            {
                _logger.LogWarning("No messages found in chatPromptObject.");
                return false;
            }

            // Find the last message from the assistant
            var lastAssistantMessage = messages
                .Where(msg => (string)msg["role"] == "assistant")
                .Select(msg => (string)msg["content"])
                .LastOrDefault();

            // Check if the last message from the assistant contains the emailSendFlag
            bool flagExists = !string.IsNullOrEmpty(lastAssistantMessage) && lastAssistantMessage.Contains(emailSendFlag);

            // Return true if the flag was present, false otherwise
            return flagExists;
        }

        private async Task EnqueueEmailRequestAsync(JObject chatPromptObject, string sessionId, string clientId)
        {
            // Retrieve client metadata from Azure Table Storage
            var clientMetadata = await _azureTableStorageClientAccountsService.GetClientAccountMetadataAsync(clientId);

            var emailInfo = new EmailInfo
            {
                Recipient = clientMetadata.contactEmailAddress,
                Subject = $"Conversium: Contact Request from conversation id {sessionId}",
                TextBody = ReturnTextBody(chatPromptObject),
                HTMLBody = ReturnHTMLBody(chatPromptObject)
            };
            string messageContent = JsonConvert.SerializeObject(emailInfo);

            var connectionString = _configuration["ContactUsEmailTrigger:AzureServiceBusConnectionString"];
            var queueName = _configuration["ContactUsEmailTrigger:EmailQueueName"];

            await using var client = new ServiceBusClient(connectionString);
            ServiceBusSender sender = client.CreateSender(queueName);
            var message = new ServiceBusMessage(messageContent);

            // Enqueue the message without internal try-catch
            await sender.SendMessageAsync(message);
            
        }

        private string ReturnTextBody(JObject chatPromptObject)
        {
            string conversationText = ExtractTextConversation(chatPromptObject);

            // Crafting the email body
            StringBuilder emailBodyBuilder = new StringBuilder();
            emailBodyBuilder.AppendLine("Hi Sales Team,");
            emailBodyBuilder.AppendLine("A new lead has provided their Contact Details and would appreciate a reach out.");
            emailBodyBuilder.AppendLine("Below is the transcript of the conversation:");
            emailBodyBuilder.AppendLine();
            emailBodyBuilder.AppendLine("------ Conversation Transcript ------");
            emailBodyBuilder.AppendLine(conversationText);
            emailBodyBuilder.AppendLine("-------------------------------------");
            emailBodyBuilder.AppendLine();
            emailBodyBuilder.AppendLine("Please follow up with this lead to explore potential opportunities.");
            emailBodyBuilder.AppendLine("Many thanks,");
            emailBodyBuilder.AppendLine("Your Conversium team");

            return emailBodyBuilder.ToString();
        }

        private string ReturnHTMLBody(JObject chatPromptObject)
        {
            string conversationText = ExtractHTMLConversation(chatPromptObject);

            // Crafting the email body with HTML and inline CSS for styling
            var emailBodyBuilder = new StringBuilder();

            emailBodyBuilder.AppendLine("<html>");
            emailBodyBuilder.AppendLine("<head>");
            emailBodyBuilder.AppendLine("<style>");
            emailBodyBuilder.AppendLine("body { font-family: Arial, sans-serif; }");
            emailBodyBuilder.AppendLine(".header { font-size: 12px; margin-bottom: 20px; color:#000000; }");
            emailBodyBuilder.AppendLine(".transcript { margin-top: 20px; margin-bottom: 20px; }");
            emailBodyBuilder.AppendLine("</style>");
            emailBodyBuilder.AppendLine("</head>");
            emailBodyBuilder.AppendLine("<body>");

            // Header
            emailBodyBuilder.AppendLine("<div class='header'>Hi Sales Team,</div>");
            emailBodyBuilder.AppendLine("<div class='header'>A new lead has provided their Contact Details and would appreciate a reach out.</div>");
            emailBodyBuilder.AppendLine("<div class='header'>Below is the transcript of the conversation:</div>");
            emailBodyBuilder.AppendLine("<div class='header'>Please follow up with this lead to explore potential opportunities.</div>");
            emailBodyBuilder.AppendLine("<div class='header'>Many thanks,</div>");
            emailBodyBuilder.AppendLine("<div class='header'>Your Conversium team</div>");

            // Conversation Transcript
            emailBodyBuilder.AppendLine("<div class='header'>");
            emailBodyBuilder.AppendLine("<strong>------ Transcript Start------</strong>");
            emailBodyBuilder.AppendLine("</div>");
            emailBodyBuilder.AppendLine(conversationText);
            emailBodyBuilder.AppendLine("<div class='header'>");
            emailBodyBuilder.AppendLine("<strong>------ Transcript End------</strong>");
            emailBodyBuilder.AppendLine("</div>");

            emailBodyBuilder.AppendLine("</body>");
            emailBodyBuilder.AppendLine("</html>");

            return emailBodyBuilder.ToString();
        }


        private string ExtractHTMLConversation(JObject chatPromptObject)
        {
            var conversationBuilder = new StringBuilder();

            // Start of the HTML structure
            conversationBuilder.AppendLine("<div style='font-family: Arial, sans-serif;'>");

            foreach (var message in chatPromptObject["messages"])
            {
                string role = (string)message["role"];
                string content = (string)message["content"];

                // Clean the content of special characters here
                string cleanedContent = StringCleaning.CleanChatStringOfSystemFlags(content).Trim();

                // Convert Markdown to HTML
                string htmlContent = Markdown.ToHtml(cleanedContent);

                // Define colors and styles for user and assistant messages
                string backgroundColor = role.Equals("user", StringComparison.OrdinalIgnoreCase) ? "#ECECEC" : "#0071B0"; // Light Grey for user, Blue for assistant
                string fontColor = role.Equals("user", StringComparison.OrdinalIgnoreCase) ? "#000000" : "#FFFFFF"; // Black for user, White for assistant
                string roleLabel = role.Equals("user", StringComparison.OrdinalIgnoreCase) ? "USER" : "ASSIST";

                // Append formatted message block
                if (role == "user" || role == "assistant")
                {
                    conversationBuilder.AppendLine($@"
                <div style='margin-bottom: 10px;'>
                    <div style='margin-bottom: 2px; color:#E5E9F1;font-size:14px '>{roleLabel}:</div>
                    <div style='padding: 10px; background-color: {backgroundColor}; color:{fontColor}; border-radius: 5px;'>
                        {htmlContent}
                    </div>
                </div>
                ");
                }
            }

            // End of the HTML structure
            conversationBuilder.AppendLine("</div>");

            return conversationBuilder.ToString();
        }


        private string ExtractTextConversation(JObject chatPromptObject)
        {
            StringBuilder conversationBuilder = new StringBuilder();
            foreach (var message in chatPromptObject["messages"])
            {
                string role = (string)message["role"];
                string content = (string)message["content"];

                // Clean the content of special characters here
                string cleanedContent = StringCleaning.CleanChatStringOfSystemFlags(content).Trim();

                // Append to conversation text
                if (role == "user" || role == "assistant")
                {
                    string formattedRole = role.ToUpper() == "USER" ? "User" : "Assistant";
                    conversationBuilder.AppendLine($"{formattedRole} said:");
                    conversationBuilder.AppendLine(cleanedContent);
                    conversationBuilder.AppendLine(); // Add an extra line for readability
                }
            }

            return conversationBuilder.ToString();
        }


        private bool CheckIfEmailAlreadySent(List<string> auditLogEntries)
        {
            foreach (var entryJson in auditLogEntries)
            {
                try
                {
                    var entry = JsonConvert.DeserializeObject<dynamic>(entryJson);
                    if (entry != null && entry.EmailSent == true)
                    {
                        return true; // An email has already been sent
                    }
                }
                catch (JsonException ex)
                {
                    _logger.LogError($"Failed to deserialize audit log entry: {ex.Message}");
                    return false; //if we can't check for some reason assume no email has been sent. 2 emails better than none.
                }
            }
            return false; // No entry with "EmailSent": true has been found
        }

    }
}
