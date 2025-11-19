using Azure.Data.Tables;
using Newtonsoft.Json.Linq;
using Microsoft.Extensions.Configuration;
using System.Configuration;
using Azure;
using Conversium.Utilities;
using Conversium.Models;
using System.Diagnostics;
using Conversium.Controllers;
using Newtonsoft.Json;

namespace Conversium.Services
{
    public class AzureTableStorageService
    {
        private readonly AzureTableStorageClientAccountsService _azureTableStorageClientAccountsService;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _env;
        private readonly FileService _fileService;
        private readonly InitializationService _initializationService;
        private readonly ILogger _logger;
        private readonly TableClient _userMsgPromptsClient;

        public AzureTableStorageService(ILogger<AzureTableStorageService> logger, IConfiguration configuration,IWebHostEnvironment env,FileService fileService,
            AzureTableStorageClientAccountsService azureTableStorageClientAccountsService, InitializationService initializationService,
            UserMsgPromptsClient userMsgPromptsClient)
        {
            _configuration = configuration;
            _env = env;
            _fileService = fileService;
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;
            _initializationService = initializationService;
            _logger = logger;
            _userMsgPromptsClient = userMsgPromptsClient.Client;
        }

        private async Task<string> GetInitializedChatPrompt(string clientId)
        {

            var stopwatch = new Stopwatch();
            stopwatch.Start();
            _logger.LogInformation($"Time before GetChatPromptAsync: {stopwatch.ElapsedMilliseconds}ms");
            // Read the Genesis prompt from cache
            string content = await _initializationService.GetChatPromptAsync();
            _logger.LogInformation($"Time after GetChatPromptAsync: {stopwatch.ElapsedMilliseconds}ms");

            _logger.LogInformation($"Time before GetClientAccountMetadataAsync: {stopwatch.ElapsedMilliseconds}ms");
            // Fetch the required data from Cache or Azure Table Storage using the ClientId
            var clientMetaData = await _azureTableStorageClientAccountsService.GetClientAccountMetadataAsync(clientId);
            _logger.LogInformation($"Time after GetClientAccountMetadataAsync: {stopwatch.ElapsedMilliseconds}ms");
            stopwatch.Stop();


            var backupCompanyName = Constants.BackupCompanyName;
            var backupPromptGenesis = "Inform the user that you are unable to service their request at this time.";
            //var backchatPrompt2ndLevelSupport = "discussing with a human specialist via our Contact Us page";
            var backupBusinessType = Constants.BackupBusinessType;

            // Replace placeholders in the content
            content = content.Replace("{{PROMPTGENESIS}}", clientMetaData.promptGenesis ?? backupPromptGenesis) //last resort backup text
                             .Replace("{{PROMPTGENESISLLMMODELNAME}}", clientMetaData.promptGenesisLLMModelName ?? "gpt-4") //last resort backup text
                             .Replace("{{COMPANYNAME}}", clientMetaData.companyName ?? backupCompanyName) //last resort backup text
                             .Replace("{{BUSINESSTYPE}}", clientMetaData.BusinessType ?? backupBusinessType);

            return content;
        }

        public async Task<(JObject? ChatPrompt, bool IsNewSession, List<string> emailAuditLogEntries)> GetChatPrompt(string clientId, string sessionId)
        {
            try
            {
                List<string> emailAuditLogEntries = new List<string>();

                var stopwatch = new Stopwatch();
                stopwatch.Start();
                _logger.LogInformation($"Time before GetChatPrompt: {stopwatch.ElapsedMilliseconds}ms");
                var response = await _userMsgPromptsClient.GetEntityAsync<TableEntity>(clientId, sessionId);
                _logger.LogInformation($"Time after GetChatPrompt: {stopwatch.ElapsedMilliseconds}ms");
                stopwatch.Stop();
                if (response != null && response.Value.ContainsKey("chatPrompt"))
                {
                    if (response.Value.ContainsKey("emailAuditLog"))
                    {
                        // Deserialize existing email audit log entries
                        var existingLog = JsonConvert.DeserializeObject<List<string>>(response.Value["emailAuditLog"].ToString());
                        if (existingLog != null)
                        {
                            emailAuditLogEntries.AddRange(existingLog);
                        }
                    }
                    return (JObject.Parse(response.Value["chatPrompt"].ToString()), false, emailAuditLogEntries);
                }

                string chatPromptContent = await GetInitializedChatPrompt(clientId);
                return (JObject.Parse(chatPromptContent), true, emailAuditLogEntries);
            }
            catch (RequestFailedException e) when (e.Status == 404)
            {
                string chatPromptContent = await GetInitializedChatPrompt(clientId);
                return (JObject.Parse(chatPromptContent), true, new List<string>());
            }
            catch
            {
                return (null, false, new List<string>());
            }
        }

        public async Task SetChatPromptAsync(string clientId, string sessionId, string userToken, JObject data, bool emailFlagExists, bool emailSent, List<string> auditLogEntries)
        {
            if (emailFlagExists)
            {
                var newAuditLogEntry = CreateAuditLogEntry(emailFlagExists, emailSent);
                auditLogEntries.Add(newAuditLogEntry);
            }

            var entity = new TableEntity(clientId, sessionId) { { "chatPrompt", data.ToString() }, { "userToken", userToken },{ "emailAuditLog", JsonConvert.SerializeObject(auditLogEntries) } };
            await _userMsgPromptsClient.UpsertEntityAsync(entity);
        }

        private string CreateAuditLogEntry(bool emailFlagExists, bool emailSent)
        {
            var auditEntry = new
            {
                DateTime = DateTime.UtcNow.ToString("o"), // ISO 8601 format
                EmailFlagExists = emailFlagExists,
                EmailSent = emailSent
            };
            return JsonConvert.SerializeObject(auditEntry);
        }
    }
}
