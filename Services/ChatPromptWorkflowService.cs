using Newtonsoft.Json.Linq;
using System;
using System.Threading.Tasks;
using Conversium.Utilities;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;  // Ensure you have this namespace included for logging

namespace Conversium.Services
{
    public class ChatPromptWorkflowService
    {
        private AzureTableStorageClientAccountsService _tableStorageService;
        private readonly ILogger<ChatPromptWorkflowService> _logger;  // Logger instance

        public ChatPromptWorkflowService(AzureTableStorageClientAccountsService tableStorageService, ILogger<ChatPromptWorkflowService> logger)
        {
            _tableStorageService = tableStorageService;
            _logger = logger;
        }

        public async Task<JObject> UpdateChatPromptWithWorkflow(JObject chatPromptObject, string clientId, string userIntentAction)
        {
            JObject originalChatPromptObject = chatPromptObject.DeepClone() as JObject; // Create a deep clone to revert in case of error

            try
            {
                var clientMetaData = await _tableStorageService.GetClientAccountMetadataAsync(clientId);
                //string workflowText = clientMetaData.promptContactUsWorkflow;

                // Use reflection to get the property dynamically by name
                var propertyInfo = clientMetaData.GetType().GetProperty(userIntentAction);
                if (propertyInfo == null)
                {
                    throw new ArgumentException($"The specified userIntentAction '{userIntentAction}' does not exist in ClientAccountsMetaData.");
                }

                string workflowText = propertyInfo.GetValue(clientMetaData)?.ToString() ?? string.Empty;
                if (string.IsNullOrEmpty(workflowText))
                {
                    throw new ArgumentException("Workflow text is empty.");
                }


                string backupCompanyName = Constants.BackupCompanyName;
                string backupBusinessType = Constants.BackupBusinessType;

                workflowText = workflowText.Replace("{{COMPANYNAME}}", clientMetaData.companyName ?? backupCompanyName)
                              .Replace("{{BUSINESSTYPE}}", clientMetaData.BusinessType ?? backupBusinessType);

                string currentInfoContent = ExtractInfoContent(chatPromptObject);
                string cleanedInfoContent = Regex.Replace(currentInfoContent, @"<leadlingoqpoint id=.*?_workflow.*?>.*?</leadlingoqpoint>", "", RegexOptions.Singleline);
                cleanedInfoContent = $"{workflowText}{cleanedInfoContent}";

                UpdateInfoContent(chatPromptObject, cleanedInfoContent);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while updating chat prompt: {ErrorMessage}", ex.Message);
                return originalChatPromptObject; // Return the unchanged original object in case of error
            }

            return chatPromptObject;
        }

        private string ExtractInfoContent(JObject chatPromptObject)
        {
            var systemMessage = chatPromptObject["messages"].Children<JObject>()
                                .FirstOrDefault(msg => msg["role"].ToString() == "system");
            if (systemMessage != null)
            {
                string content = systemMessage["content"].ToString();
                Match infoMatch = Regex.Match(content, @"<INFOS><INFO>(.*?)</INFO></INFOS>", RegexOptions.Singleline);
                if (infoMatch.Success)
                {
                    return infoMatch.Groups[1].Value;
                }
            }
            return "";
        }

        private void UpdateInfoContent(JObject chatPromptObject, string newInfoContent)
        {
            var systemMessage = chatPromptObject["messages"].Children<JObject>()
                                .FirstOrDefault(msg => msg["role"].ToString() == "system");
            if (systemMessage != null)
            {
                systemMessage["content"] = Regex.Replace(systemMessage["content"].ToString(), @"<INFOS><INFO>.*?</INFO></INFOS>", $"<INFOS><INFO>{newInfoContent}</INFO></INFOS>", RegexOptions.Singleline);
            }
        }
    }
}
