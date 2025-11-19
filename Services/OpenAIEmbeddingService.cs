using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Conversium.Services
{
    public class OpenAIEmbeddingService
    {
        private readonly HttpClient _client;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _env;

        public OpenAIEmbeddingService(IHttpClientFactory httpClientFactory, IConfiguration configuration, IWebHostEnvironment env)
        {
            _client = httpClientFactory.CreateClient("OpenAIEmbedding");
            _configuration = configuration;
            _env = env;
            // Set timeout for all requests made with this client instance
            //OpenAI timeout
            string timeoutStr = configuration["OpenAI:Timeout"];
            if (!double.TryParse(timeoutStr, out double timeout))
            {
                timeout = 6.0;  // Default timeout value if the configuration entry is missing or invalid
            }
            _client.Timeout = TimeSpan.FromSeconds(timeout);
        }

        public async Task<List<float>> GetEmbeddings(string contentText)
        {
            try
            {
                var payload = new
                {
                    model = _configuration["OpenAI:ApiEmbeddingModel"],
                    input = contentText
                };

                
                var response = await _client.PostAsync("", new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json"));

                if (!response.IsSuccessStatusCode)
                {
                    //Console.WriteLine($"Error calling OpenAI API. Status Code: {response.StatusCode}. Message: {await response.Content.ReadAsStringAsync()}");
                    // Log the error or do something else.
                    throw new Exception($"Error calling OpenAI API. Status Code: {response.StatusCode}. Message: {await response.Content.ReadAsStringAsync()}");

                }

                var responseBody = await response.Content.ReadAsStringAsync();
                var jsonResponse = JObject.Parse(responseBody);
                var data = jsonResponse["data"] as JArray;
                if (data == null || !data.Any())
                {
                    throw new Exception("Failed to retrieve 'data' from OpenAI response.");
                }

                return data[0]["embedding"]?.ToObject<List<float>>();
            }
            catch (TaskCanceledException e)
            {
                //Console.WriteLine("The request was canceled due to timeout: ", e.Message);
                throw new TimeoutException("The request to OpenAI timed out.", e);
            }
            catch (HttpRequestException e)
            {
                //Console.WriteLine("Error calling OpenAI API.", e.Message);
                // Handle connection problems, etc.
                throw new Exception("Error calling OpenAI API.", e);
            }
        }
    }
}
