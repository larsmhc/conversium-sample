using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Microsoft.Extensions.Configuration;
using System;
using System.Text;
using System.Text.RegularExpressions;
using Conversium.Utilities;
using Conversium.Models;
using Conversium.Controllers;
using System.Xml.Linq;

namespace Conversium.Services
{
    public class IntentExtractionService
    {
        private readonly FileService _fileService;
        private readonly IConfiguration _configuration;
        private readonly ErrorMessageService _errorMessageService;
        private readonly AzureTableStorageClientAccountsService _azureTableStorageClientAccountsService;
        private readonly ILogger _logger;
        private readonly InitializationService _initializationService;

        public IntentExtractionService(ILogger<IntentExtractionService> logger, FileService fileService, IConfiguration configuration,
            ErrorMessageService errorMessageService, AzureTableStorageClientAccountsService azureTableStorageClientAccountsService, InitializationService initializationService)
        {
            _logger = logger;
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _errorMessageService = errorMessageService;
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;
            _initializationService = initializationService;
        }

        public async Task<string> getExtractedIntent(JObject extractedIntentObject, string clientId, bool IsAction = false)
        {
            try
            {
                var extractedIntent = extractedIntentObject["choices"]?[0]?["message"]?["content"]?.ToString();
                return await cleanExtractedIntent(extractedIntent, clientId, IsAction);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error getting user intent from extractedIntentObject: {ex.Message}");
                throw new InvalidOperationException("Error getting user intent from extractedIntentObject", ex);
            }
        }

        public async Task<string> cleanExtractedIntent(string extractedIntent, string clientId, bool IsAction = false)
        {
            try
            {
                string finalFocus = string.Empty;
                string tTagName = IsAction ? "A" : "T";
                var tTagPattern = $@"<{tTagName}>.*?</{tTagName}>";  // Corrected regex
                extractedIntent = extractedIntent.Trim();

                var clientMetaData = await FetchClientMetaData(clientId);
                string companyName = clientMetaData.companyName ?? Constants.BackupCompanyName;

                var match = Regex.Match(extractedIntent, tTagPattern, RegexOptions.Singleline);

                if (match.Success)
                {
                    try
                    {
                        var xml = XElement.Parse($"<root>{extractedIntent}</root>");
                        finalFocus = xml.Element(tTagName)?.Value ?? string.Empty;
                        finalFocus = await cleanIntent(finalFocus, clientId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError($"Error parsing XML from extractedIntent: {ex.Message}");
                        finalFocus = await cleanIntent(extractedIntent, clientId);
                    }
                }
                else
                {
                    finalFocus = await cleanIntent(extractedIntent, clientId);
                    _logger.LogWarning("Processed as plain text due to lack of XML tags.");
                }

                return finalFocus;
            }
            catch (Exception ex)
            {
                _logger.LogError($"General error in cleanExtractedIntent with message: {ex.Message}");
                return extractedIntent;
            }
        }


        public async Task<string> cleanIntent(string extractedIntent, string clientId)
        {
            try
            {
                var clientMetaData = await FetchClientMetaData(clientId);
                string backupCompanyName = Constants.BackupCompanyName;

                string companyName = clientMetaData.companyName ?? backupCompanyName;
                // Remove company name from ExtractedIntent
                extractedIntent = extractedIntent.Replace(companyName + "'s", "");
                extractedIntent = extractedIntent.Replace(companyName, "");


                // Check if the first colon is within the first 60 characters
                //This removes the Entry sentence of the UserImtentPrompt
                //int colonIndex = extractedIntent.IndexOf(':');
                //if (colonIndex >= 0 && colonIndex < 60)
                //{
                    // Remove everything up to and including the first colon
                //    extractedIntent = extractedIntent.Substring(colonIndex + 1);
                //}

                // Return the cleaned intent
                return extractedIntent;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error cleaning user intent from extractedIntent: {ex.Message}");
                throw new InvalidOperationException("Error cleaning user intent from extractedIntent", ex);
            }
        }

        public async Task<JObject> GetUserIntentPrompt(JObject chatPromptObject, string clientId, bool IsAction = false)
        {
            try
            {
                string UserIntentPromptBase = await LoadIntentPromptBase();
                var clientMetaData = await FetchClientMetaData(clientId);

                if (IsAction) {
                    UserIntentPromptBase = IntentAction_ReplaceCurlyBrackets(UserIntentPromptBase, clientMetaData);
                } else { 
                    UserIntentPromptBase = Intent_ReplaceCurlyBrackets(UserIntentPromptBase, clientMetaData);
                }

                var transcriptRepresentation = CreateTranscriptRepresentation(chatPromptObject, out string lastUserMessage);

                JObject intentPrompt = ConstructIntentPrompt(UserIntentPromptBase, transcriptRepresentation, lastUserMessage);

                return intentPrompt;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error extracting user intent: {ex.Message}");
                throw new InvalidOperationException("Failed to extract user intent from chat prompt", ex);
            }
        }

        private async Task<string> LoadIntentPromptBase()
        {
            return await _initializationService.GetUserIntentPromptAsync();
        }

        private async Task<ClientAccountsMetaData> FetchClientMetaData(string clientId)
        {
            return await _azureTableStorageClientAccountsService.GetClientAccountMetadataAsync(clientId);
        }

        private string IntentAction_ReplaceCurlyBrackets(string basePrompt, ClientAccountsMetaData metaData)
        {
            //Note: we are piggybacking off the UserIntentPrompt.txt template
            return basePrompt.Replace("{{PROMPTUSERINTENT}}", metaData.promptUserIntentAction) //last resort backup text
                             .Replace("{{COMPANYNAME}}", metaData.companyName ?? Constants.BackupCompanyName)
                             .Replace("{{BUSINESSTYPE}}", metaData.BusinessType ?? Constants.BackupBusinessType)
                             .Replace("{{PROMPTUSERINTENTLLMMODELNAME}}", metaData.promptUserIntentActionLLMModelName ?? "gpt-4-0125-preview"); //last resort backup text
        }

        private string Intent_ReplaceCurlyBrackets(string basePrompt, ClientAccountsMetaData metaData)
        {
            return basePrompt.Replace("{{PROMPTUSERINTENT}}", metaData.promptUserIntent ?? Constants.BackupPromptUserIntent) //last resort backup text
                             .Replace("{{COMPANYNAME}}", metaData.companyName ?? Constants.BackupCompanyName)
                             .Replace("{{BUSINESSTYPE}}", metaData.BusinessType ?? Constants.BackupBusinessType)
                             .Replace("{{PROMPTUSERINTENTLLMMODELNAME}}", metaData.promptUserIntentLLMModelName ?? "gpt-4-0125-preview"); //last resort backup text
        }

        private string CreateTranscriptRepresentation(JObject chatPromptObject, out string lastUserMessage)
        {
            var messages = chatPromptObject["messages"]
                .Where(m => m["role"].ToString().ToLower() != "system") // Filter out system messages
                .Reverse() // Reverse to get the last messages first
                .Take(4) // Take only the last four messages
                .Reverse(); // Reverse back to the original order

            lastUserMessage = "";
            StringBuilder transcriptBuilder = new StringBuilder("<TRANSCRIPT>");

            foreach (var message in messages)
            {
                var role = message["role"].ToString().ToLower();
                var content = CleanMessageContent(message["content"].ToString());

                if (role == "user")
                {
                    lastUserMessage = content;
                    transcriptBuilder.Append($"{{USER:{content}}},");
                }
                else if (role == "assistant")
                {
                    transcriptBuilder.Append($"{{REP:{content}}},");
                }
            }

            if (transcriptBuilder.Length > 0)
            {
                transcriptBuilder.Remove(transcriptBuilder.Length - 1, 1); // Remove the last comma
            }

            transcriptBuilder.Append("</TRANSCRIPT>");

            return transcriptBuilder.ToString();
        }



        private string CleanMessageContent(string content)
        {
            return Regex.Replace(content.Replace("```", ""), @"\[\*\*[^\]]*?\*\*\]", "");
        }

        private JObject ConstructIntentPrompt(string basePrompt, string transcriptRepresentation, string lastUserMessage)
        {
            JObject intentPrompt = JObject.Parse(basePrompt);
            intentPrompt["messages"].First["content"] = intentPrompt["messages"].First["content"].ToString()
                                        .Replace("<TRANSCRIPT></TRANSCRIPT>", transcriptRepresentation);

            intentPrompt["messages"].First["content"] = intentPrompt["messages"].First["content"].ToString()
                                        .Replace("<FINALCOMMENT></FINALCOMMENT>", lastUserMessage);

            return intentPrompt;
        }


    }
}

