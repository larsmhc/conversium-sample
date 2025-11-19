using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Microsoft.Extensions.Configuration;
using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using Conversium.Utilities;
using System.Linq;

namespace Conversium.Services
{
    public class ChatPromptService
    {
        private readonly FileService _fileService;
        private readonly IConfiguration _configuration;
        private readonly ErrorMessageService _errorMessageService;
        private readonly AzureTableStorageService _azureTableStorageService;
        private readonly AzureTableStorageClientAccountsService _azureTableStorageClientAccountsService;
        private readonly InitializationService _initializationService;
        private readonly ILogger _logger;

        public ChatPromptService(FileService fileService, ILogger<ChatPromptService> logger, IConfiguration configuration, 
            ErrorMessageService errorMessageService, AzureTableStorageService azureTableStorageService, 
            AzureTableStorageClientAccountsService azureTableStorageClientAccountsService, InitializationService initializationService)

        {
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
            _logger = logger;
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _errorMessageService = errorMessageService;
            _azureTableStorageService = azureTableStorageService;
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;
            _initializationService = initializationService;
        }


        public void UpdateActiveChatPromptAsset(ref JObject chatPromptObject, string newAssetText, string newPointId, string sessionId)
        {
            const string markdownTag = "INFO";
            const string assetTag = "leadlingoqpoint";

            string pattern = $"(?s)<{markdownTag}S><{markdownTag}>(.*?)</{markdownTag}></{markdownTag}S>";
            Regex regexPattern = new Regex(pattern, RegexOptions.Compiled | RegexOptions.Singleline);
            string allPointsPattern = $"<leadlingoqpoint id=(.*?)>(.*?)</leadlingoqpoint>";
            Regex regexAllPointsPattern = new Regex(allPointsPattern, RegexOptions.Compiled | RegexOptions.Singleline);
            string assetPattern = $"<leadlingoqpoint id=(?!.*_workflow).*?>(.*?)</leadlingoqpoint>";
            Regex regexAssetPattern = new Regex(assetPattern, RegexOptions.Compiled | RegexOptions.Singleline);
            string workflowAssetPattern = $"<leadlingoqpoint id=.*?_workflow.*?>(.*?)</leadlingoqpoint>";
            Regex regexWorkflowAssetPattern = new Regex(workflowAssetPattern, RegexOptions.Compiled | RegexOptions.Singleline);


            if (chatPromptObject?["messages"]?.First?["content"] == null)
            {
                _logger.LogError("Error: Invalid chatPromptObject structure.");
                return;
            }

            var currentMessage = chatPromptObject["messages"].First["content"].ToString();

            // Extract the INFOS content
            var match = regexPattern.Match(currentMessage);
            if (!match.Success)
            {
                _logger.LogError("Error: Could not find INFO content.");
                return;
            }

            var infosContent = match.Groups[1].Value;

            // Check if the 'new asset_text' has the same Id as a 'current asset_text'
            //MatchCollection allPointMatches = Regex.Matches(infosContent, allPointsPattern, RegexOptions.Singleline);
            MatchCollection allPointMatches = regexAllPointsPattern.Matches(infosContent);
            if (allPointMatches.Cast<Match>().Any(match => match.Groups[1].Value == newPointId))
            {
                _logger.LogError("Warning: New asset has the same ID as the current asset.");
                return;
            }

            // Handle non-workflow leadlingoqpoints
            StringBuilder updatedAssetContent = new StringBuilder();
            //MatchCollection assetMatches = Regex.Matches(infosContent, assetPattern, RegexOptions.Singleline);
            MatchCollection assetMatches = regexAssetPattern.Matches(infosContent);

            if (assetMatches.Count == 1)
            {
                // One previous asset, append the new one after the first asset
                updatedAssetContent.Append($"{assetMatches[0].Value}");
            }
            else if (assetMatches.Count >= 2)
            {
                // If there are two or more assets, keep the second one and append the new one
                updatedAssetContent.Append($"{assetMatches[1].Value}");
            }

            // Append new asset
            updatedAssetContent.Append($"<{assetTag} id={newPointId}>{newAssetText}</{assetTag}>");

            // Preserve workflow leadlingoqpoints
            //MatchCollection workflowMatches = Regex.Matches(infosContent, workflowAssetPattern, RegexOptions.Singleline);
            MatchCollection workflowMatches = regexWorkflowAssetPattern.Matches(infosContent);

            if (workflowMatches.Count > 0)
            {
                // One previous asset, append the new one after the first asset
                updatedAssetContent.Insert(0, $"{workflowMatches[0].Value}");
                if (workflowMatches.Count > 1)
                {
                    _logger.LogError("Warning: More than one workflow asset. First workflow retained.");
                }
            }

            // Clear the content inside <INFOS> tags
            //currentMessage = Regex.Replace(currentMessage, pattern, $"<{markdownTag}S><{markdownTag}></{markdownTag}></{markdownTag}S>", RegexOptions.Singleline);
            currentMessage = regexPattern.Replace(currentMessage, $"<{markdownTag}S><{markdownTag}></{markdownTag}></{markdownTag}S>", 1);

            //Repopulate <INFOS> tags
            string updatedMessage = currentMessage.Replace($"<{markdownTag}S><{markdownTag}></{markdownTag}></{markdownTag}S>", $"<{markdownTag}S><{markdownTag}>{updatedAssetContent}</{markdownTag}></{markdownTag}S>");

            chatPromptObject["messages"].First["content"] = updatedMessage;
        }

        public async Task<JObject> UpdateChatPromptWithUserMsg(JObject prompt, string dpQuestion, string sessionId,string clientId)
        {
            var stopwatch = new Stopwatch();
            stopwatch.Start();
            _logger.LogInformation($"Time start UpdateChatPromptWithUserMsg: {stopwatch.ElapsedMilliseconds}ms");
            _logger.LogInformation($"Time before GetTransactionPromptUserAsync: {stopwatch.ElapsedMilliseconds}ms");
            // Get the template content from the configuration
            string templateContent = await _initializationService.GetTransactionPromptUserAsync();
            _logger.LogInformation($"Time after GetTransactionPromptUserAsync: {stopwatch.ElapsedMilliseconds}ms");
            

            // Get the "messages" array from the prompt
            JArray messages = (JArray)prompt["messages"];

            // Locate the last 'user' message
            for (int i = messages.Count - 1; i >= 0; i--)
            {
                JObject message = (JObject)messages[i];
                if (message["role"].ToString().ToLower() == "user")
                {
                    string content = message["content"].ToString();
                    content = content.Replace("```", ""); // remove triple backticks
                    //content = Regex.Replace(content, @"\[\*\*.*?\*\*\]", "");// Remove the pattern [**...**]
                    content = Regex.Replace(content, @"\[\*\*[^\]]*?\*\*\]", "", RegexOptions.Singleline);
                    message["content"] = content;
                    break; // exit once we've found and modified the latest user message
                }
            }

            _logger.LogInformation($"Time before GetClientAccountMetadataAsync: {stopwatch.ElapsedMilliseconds}ms");
            // Fetch the required data from Cache or Azure Table Storage using the ClientId
            var clientMetaData = await _azureTableStorageClientAccountsService.GetClientAccountMetadataAsync(clientId);
            _logger.LogInformation($"Time after GetClientAccountMetadataAsync: {stopwatch.ElapsedMilliseconds}ms");

            // Create the JSON objects for the user and assistant roles
            JObject userJsonLine = JObject.Parse(templateContent.Replace("{{ROLE}}", "user")
                                                                .Replace("{{PROMPTUSERDIRECTIVE}}", clientMetaData.promptGenesisDirective)
                                                                .Replace("{{TRANSACTION}}", dpQuestion)
                                                                .Replace("{{COMPANYNAME}}", clientMetaData.companyName ?? Constants.BackupCompanyName));

            // Add the new JSON lines to the array
            messages.Add(userJsonLine);

            _logger.LogInformation($"Time End UpdateChatPromptWithUserMsg: {stopwatch.ElapsedMilliseconds}ms");
            stopwatch.Stop();
            return prompt;
        }

        public async Task<JObject> UpdateChatPromptWithAssistantMsg(JObject prompt, JObject llmJsonResponse)
        {
            try
            {
                // Ensure required keys exist
                if (llmJsonResponse?["choices"]?[0]?["message"] == null)
                    return prompt;

                JObject messageObject = (JObject)llmJsonResponse["choices"][0]["message"];

                // Extract the assistant message
                string assistantMessage = ExtractAssistantMessage(messageObject);

                // Serialize the message to ensure it's properly escaped
                assistantMessage = JsonConvert.SerializeObject(assistantMessage).Trim('"');

                // Get the template content and replace placeholders
                string templateContent = await _initializationService.GetTransactionPromptAssistantAsync();
                JObject assistantJsonLine = JObject.Parse(templateContent.Replace("{{ROLE}}", "assistant").Replace("{{TRANSACTION}}", assistantMessage));

                // Append the constructed message to the prompt's messages array
                JArray messages = (JArray)prompt["messages"];
                messages.Add(assistantJsonLine);

            }
            catch (Exception ex)
            {
                // Handle or log the exception as needed
                _logger.LogError($"Error updating chat prompt: {ex.Message}");
            }

            return prompt;
        }

        public async Task<JObject> UpdateChatPromptInStorage(JObject prompt, JObject llmJsonResponse, string sessionId, string clientId, string userToken, bool emailFlagExists, bool emailSent, List<string> emailAuditLogEntries)
        {
            try
            {
                // Update the azure table with the modified prompt
                await _azureTableStorageService.SetChatPromptAsync(clientId, sessionId, userToken, prompt, emailFlagExists, emailSent, emailAuditLogEntries);
            }
            catch (Exception ex)
            {
                // Handle or log the exception as needed
                _logger.LogError($"Error storing chat prompt: {ex.Message}");
            }

            return prompt;
        }

        private string ExtractAssistantMessage(JObject messageObject)
        {
            if (messageObject.ContainsKey("function_call"))
            {
                var functionCall = messageObject["function_call"];
                JObject functionArgs = JObject.Parse(functionCall["arguments"].ToString());

                if (functionArgs.ContainsKey("chat"))
                {
                    string chatMessage = functionArgs["chat"].ToString();

                    // Remove the pattern [**...**]
                    return Regex.Replace(chatMessage, @"\[\*\*.*?\*\*\]", "");
                }
            }
            else if (messageObject.ContainsKey("content"))
            {
                return messageObject["content"].ToString();
            }

            return string.Empty;
        }

        public void PopulateResponseJson(JObject stardustJson, JObject llmJsonResponse, string dpQuestion)
        {
            try
            {
                string dp_chat = string.Empty;

                if (((JObject)llmJsonResponse["choices"][0]["message"]).ContainsKey("function_call"))
                {
                    // Function call exists, so we can expect arguments
                    var functionCall = llmJsonResponse["choices"][0]["message"]["function_call"];
                    string functionArgsString = functionCall["arguments"].ToString();
                    JObject functionArgs = JObject.Parse(functionArgsString);

                    dp_chat = functionArgs.ContainsKey("chat") ? functionArgs["chat"].ToString() : "";
                }
                else if (((JObject)llmJsonResponse["choices"][0]["message"]).ContainsKey("content"))
                {
                    // Direct content in message, use this as chat
                    dp_chat = llmJsonResponse["choices"][0]["message"]["content"].ToString();
                }

                _logger.LogWarning($"LLM response before any clean: {dp_chat.ToString() ?? "NULL"}");

                dp_chat = StringCleaning.CleanChatStringOfSystemFlags(dp_chat);
                dp_chat = StringCleaning.DownScaleMarkdownHeadings(dp_chat);
                dp_chat = StringCleaning.RemoveMoreThanOneQuestion(dp_chat);

                // Populate stardustJson
                stardustJson["dp_conversium"]["dp_chat"] = dp_chat;
            }
            catch (Exception ex)
            {
                _errorMessageService.AddErrorMessage(stardustJson, ex.Message, "Exception");

                _logger.LogError($"An error occurred during execution of the PopulateResponseJson method: {ex.Message}");
                throw;
            }
        }
    }
}
