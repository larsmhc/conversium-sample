using System;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json;
using System.Threading;
using System.Diagnostics;
using Conversium.Utilities;

namespace Conversium.Services
{
    public class ApiService
    {
        private readonly IConfiguration _configuration;
        private readonly HttpClient _clientOpenAI;
        private readonly HttpClient _clientAzureOpenAI;
        private readonly ILogger _logger;
        private readonly AzureTableStorageClientAccountsService _azureTableStorageClientAccountsService;

        public ApiService(IConfiguration configuration, ILogger<ApiService> logger, IHttpClientFactory httpClientFactory, AzureTableStorageClientAccountsService azureTableStorageClientAccountsService)
        {
            _configuration = configuration;
            _logger = logger;
            _clientOpenAI = httpClientFactory.CreateClient("OpenAI");
            _clientAzureOpenAI = httpClientFactory.CreateClient("AzureOpenAI");
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;

            //OpenAI timeout
            string timeoutStr = configuration["OpenAI:Timeout"];
            if (!double.TryParse(timeoutStr, out double timeout))
            {
                timeout = 10.0;  // Default timeout value if the configuration entry is missing or invalid
            }
            _clientOpenAI.Timeout = TimeSpan.FromSeconds(timeout);

            //Azure OpenAI timeout
            string azureTimeoutStr = configuration["AzureOpenAI:Timeout"];
            if (!double.TryParse(azureTimeoutStr, out double azureTimeout))
            {
                azureTimeout = 10.0;  // Default timeout value if the configuration entry is missing or invalid
            }
            _clientAzureOpenAI.Timeout = TimeSpan.FromSeconds(azureTimeout);
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;
        }

        public async Task<JObject> GetLLMResponse(JObject chatPromptObject, string clientId)
        {
            var stopwatch = new Stopwatch();
            stopwatch.Start();  // Start timing

            try
            {

                // If client has AzureOpenAI then remove 'model' from prompt: model is in the HTTPClient connection URL
                var clientMetadata = await _azureTableStorageClientAccountsService.GetClientAccountMetadataAsync(clientId);

                //remove PointId tags added to manage rotation of asset_text in Prompt
                string cleanedChatPrompt = PrepareMessageForLLM(chatPromptObject, clientMetadata.LLMProvider);
                
                _logger.LogInformation($"Cleaned Prompt: {cleanedChatPrompt.ToString() ?? "NULL"}");

                StringContent content = new StringContent(cleanedChatPrompt, Encoding.UTF8, "application/json");

                HttpResponseMessage? response = null;
                if (clientMetadata.LLMProvider == Constants.AzureLLMProvider)
                { 
                    //Azure OpenAI
                    response = await _clientAzureOpenAI.PostAsync("", content); 
                }
                else { 
                    //OpenAI is the default
                    response = await _clientOpenAI.PostAsync("", content);
                }

                // If the status code in the HTTP response doesn't indicate success, this will throw an exception
                response.EnsureSuccessStatusCode();

                string responseBody = await response.Content.ReadAsStringAsync();
                JObject jsonResponse = JObject.Parse(responseBody);

                _logger.LogInformation($"Time to LLM final response: {stopwatch.ElapsedMilliseconds} ms");
                stopwatch.Stop();
                
                return jsonResponse;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError($"An error occurred sending the HTTP request: {ex.Message}");
                throw new InvalidOperationException("Failed to send HTTP request to LLM", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError($"An unexpected error occurred: {ex.Message}");
                throw new InvalidOperationException("An unexpected error occurred while getting LLM response", ex);
            }
        }

        private string PrepareMessageForLLM(JObject originalChatPromptObject, string LLMProvider)
        {
            if (originalChatPromptObject == null)
            {
                _logger.LogError("Error: chatPromptObject is null.");
                return null;
            }

            // Serialize the JObject to a string
            string jsonString = originalChatPromptObject.ToString(Formatting.None);

            try
            {
                // Remove both opening and closing leadlingoqpoint tags
                //jsonString = Regex.Replace(jsonString, @"<leadlingoqpoint id=.*?>", "");
                //jsonString = Regex.Replace(jsonString, @"</leadlingoqpoint>", "\n\n");

                // Reduce multiple continuous white spaces down to a single white space.
                jsonString = Regex.Replace(jsonString, @"\s+", " ");

                // Remove \r and \n
                //jsonString = jsonString.Replace("\r", "").Replace("\n", ""); //let's keep the \n
                jsonString = jsonString.Replace("\r", "");


                if (LLMProvider == Constants.AzureLLMProvider) {
                    // Regular expression to match "model": "any model name"
                    string pattern = @"""model"":\s*""[^""]+"",";

                    // Replace the matched pattern with an empty string
                    jsonString = Regex.Replace(jsonString, pattern, "");
                }
                
                // Deserialize back to JObject
                //JObject cleanedObject = JObject.Parse(jsonString);
                return jsonString;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error processing the JSON string: {ex.Message}");
                return jsonString;  // Return the original object in case of an error
            }
        }
    }
}
