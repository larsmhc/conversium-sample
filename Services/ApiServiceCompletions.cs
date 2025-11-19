using System;
using System.Net.Http;
using System.Text;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json;
using System.Text.RegularExpressions;

namespace Conversium.Services
{
    public class ApiServiceCompletions
    {
        private readonly HttpClient _client;
        private readonly ILogger<ApiServiceCompletions> _logger;

        public ApiServiceCompletions(ILogger<ApiServiceCompletions> logger, IHttpClientFactory httpClientFactory)
        {
            _client = httpClientFactory.CreateClient("OpenAICompletions");
            _logger = logger;
        }

        public async Task<string> GetLLMResponse(JObject userIntentObject)
        {
            string? cleanedUserIntent = PrepareMessageForLLM(userIntentObject);

            if (string.IsNullOrWhiteSpace(cleanedUserIntent))
            {
                _logger.LogWarning("Cleaned user intent is empty or null.");
                return string.Empty;
            }

            HttpResponseMessage response = await SendRequestToLLM(cleanedUserIntent);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError($"Error occurred sending the HTTP request. StatusCode: {response.StatusCode}");
                throw new InvalidOperationException($"Failed to send HTTP request to LLM. StatusCode: {response.StatusCode}");
            }

            return ExtractIntentFromResponse(response);
        }

        private async Task<HttpResponseMessage> SendRequestToLLM(string cleanedUserIntent)
        {
            _logger.LogInformation($"cleanedUserIntent:{cleanedUserIntent}");
            StringContent content = new StringContent(cleanedUserIntent, Encoding.UTF8, "application/json");
            return await _client.PostAsync("", content);
        }

        private string ExtractIntentFromResponse(HttpResponseMessage response)
        {
            try
            {
                string responseBody = response.Content.ReadAsStringAsync().Result;
                JObject jsonResponse = JObject.Parse(responseBody);
                string intentText = jsonResponse["choices"]?[0]?["text"]?.ToString();

                return intentText ?? string.Empty;
            }
            catch (JsonException ex)
            {
                _logger.LogError($"Failed to parse the LLM response: {ex.Message}");
                throw new InvalidOperationException("Failed to parse the LLM response.", ex);
            }
        }

        private string? PrepareMessageForLLM(JObject originalChatPromptObject)
        {
            if (originalChatPromptObject == null)
            {
                _logger.LogWarning("ChatPromptObject is null.");
                return null;
            }

            try
            {
                // Serialize the JObject to a string
                string jsonString = originalChatPromptObject.ToString(Formatting.None);

                // Reduce multiple continuous white spaces down to a single white space.
                jsonString = Regex.Replace(jsonString, @"\s+", " ");

                // Remove \r and \n
                jsonString = jsonString.Replace("\r", "").Replace("\n", "");

                return jsonString;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error processing the JSON string: {ex.Message}");
                return null;
            }
        }
    }
}
