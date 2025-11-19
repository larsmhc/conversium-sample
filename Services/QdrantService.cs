using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System.Drawing;
using System.Net.Http;
using System.Text;
using System.Configuration;
using System.Diagnostics;
using Conversium.Models;
using Conversium.Utilities;

namespace Conversium.Services
{
    public class QdrantService
    {
        private readonly HttpClient _client;
        private readonly IConfiguration _configuration;
        private readonly ILogger _logger;

        public QdrantService(ILogger<QdrantService> logger,IHttpClientFactory httpClientFactory, IConfiguration configuration)
        {
            _client = httpClientFactory.CreateClient("QdrantAPI");
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<(string, string)> GetQdrantPointByAssetRoute(string clientGuid, string assetRoute)
        {
            //First Point get logic
            ValidateAssetRouteAndClientGuid(assetRoute, clientGuid);

            var collectionName = GetCollectionName();
            var content = PrepareAssetRouteAndClientGuidSearchRequest(clientGuid, assetRoute);

            var jsonResponse = await ExecuteSearchRequest(collectionName, content,"scroll");

            return ParseScrollResponse(jsonResponse);
        }

        private void ValidateAssetRouteAndClientGuid(string assetRoute, string clientGuid)
        {
            if (string.IsNullOrWhiteSpace(assetRoute))
            {
                _logger.LogError($"AssetRoute cannot be null or whitespace.");
                throw new ArgumentException(nameof(assetRoute), "AssetRoute cannot be null or whitespace.");
            }

            if (string.IsNullOrWhiteSpace(clientGuid))
            {
                _logger.LogError($"ClientGuid cannot be null or whitespace.");
                throw new ArgumentException(nameof(clientGuid), "ClientGuid cannot be null or whitespace.");
            }
        }

        private StringContent PrepareAssetRouteAndClientGuidSearchRequest(string clientGuid, string assetRoute)
        {
            var searchRequest = new JObject
            {
                ["filter"] = new JObject
                {
                    ["must"] = new JArray
            {
                new JObject
                {
                    ["key"] = "asset_route",
                    ["match"] = new JObject
                    {
                        ["value"] = assetRoute
                    }
                },
                new JObject
                {
                    ["key"] = "client_guid",
                    ["match"] = new JObject
                    {
                        ["value"] = clientGuid
                    }
                }
            }
                },
                ["limit"] = 1,
                ["with_payload"] = true
            };

            var serializedContent = JsonConvert.SerializeObject(searchRequest);

            return new StringContent(serializedContent, Encoding.UTF8, "application/json");
        }

        public async Task<List<AssetSearchResult>> SearchQdrantForSalesInfo(string clientGuid, List<float> embedding)
        {
            ValidateInputs(clientGuid, embedding);

            var collectionName = GetCollectionName();
            var content = PrepareSearchRequest(clientGuid, embedding);

            var jsonResponse = await ExecuteSearchRequest(collectionName, content, "search");

            return ParseSearchResponse(jsonResponse);
        }

        private void ValidateInputs(string clientGuid, List<float> embedding)
        {
            if (string.IsNullOrWhiteSpace(clientGuid))
                throw new ArgumentException(nameof(clientGuid), "ClientGuid cannot be null or whitespace.");

            if (embedding == null || !embedding.Any())
                throw new ArgumentException("Embedding cannot be null or empty.");
        }

        private string GetCollectionName()
        {
            return _configuration["Qdrant:QdrantCollectionName"] ?? throw new ConfigurationErrorsException("QdrantCollectionName is not set in the configuration.");
        }

        private StringContent PrepareSearchRequest(string clientGuid, List<float> embedding)
        {
            var searchRequest = new JObject
            {
                ["vector"] = JToken.FromObject(embedding.ToArray()),
                ["filter"] = new JObject
                {
                    ["must"] = new JArray
            {
                new JObject
                {
                    ["key"] = "client_guid",
                    ["match"] = new JObject
                    {
                        ["value"] = clientGuid
                    }
                }
            }
                },
                ["params"] = new JObject
                {
                    ["hnsw_ef"] = 10,
                    ["exact"] = false
                },
                ["limit"] = 1,
                ["with_payload"] = true
            };

            var serializedContent = JsonConvert.SerializeObject(searchRequest);

            return new StringContent(serializedContent, Encoding.UTF8, "application/json");
        }

        private async Task<string> ExecuteSearchRequest(string collectionName, StringContent content, string searchType)
        {
            HttpResponseMessage response;
            var stopwatch = new Stopwatch();
            stopwatch.Start();
            try
            {
                response = await _client.PostAsync($"/collections/{collectionName}/points/{searchType}", content);
                stopwatch.Stop();
                _logger.LogInformation($"Time taken for ExecuteSearchRequest: {stopwatch.ElapsedMilliseconds}ms");

            }
            catch (HttpRequestException ex)
            {
                _logger.LogError($"Error occurred while making the POST request to Qdrant: {ex.Message}");
                throw new Exception($"Error occurred while making the request to Qdrant: {ex.Message}", ex);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning($"Failed to search in Qdrant. Status Code: {response.StatusCode}. Reason: {response.ReasonPhrase}");
                throw new Exception($"Failed to search in Qdrant. Status Code: {response.StatusCode}. Reason: {response.ReasonPhrase}");
            }
            return await response.Content.ReadAsStringAsync();
        }

        private List<AssetSearchResult> ParseSearchResponse(string jsonResponse)
        {
            var jObject = JObject.Parse(jsonResponse);
            var results = jObject.SelectToken("result")?.ToObject<List<JObject>>() ?? new List<JObject>();
            var detailsList = new List<AssetSearchResult>();

            foreach (var result in results)
            {
                var assetText = result.SelectToken("payload.asset_text")?.ToString() ?? string.Empty;
                var pointId = result.SelectToken("id")?.ToString() ?? string.Empty;
                var assetRoute = result.SelectToken("payload.asset_route")?.ToString() ?? string.Empty;
                var score = float.Parse(result.SelectToken("score")?.ToString() ?? "0");

                if (string.IsNullOrWhiteSpace(assetText) || string.IsNullOrWhiteSpace(pointId) || string.IsNullOrWhiteSpace(assetRoute))
                {
                    throw new Exception("The Search payload is missing required information.");
                }
                //Not required until DataPod's query is operational
                //assetText = StringCleaning.CleanQdrantStringOfAugmentationInfo(assetText);

                detailsList.Add(new AssetSearchResult(assetText, pointId, assetRoute, score));
            }

            return detailsList;
        }


        private (string, string) ParseScrollResponse(string jsonResponse)
        {
            var jObject = JObject.Parse(jsonResponse);

            var assetText = jObject.SelectToken("result.points[0].payload.asset_text")?.ToString() ?? string.Empty;
            var pointId = jObject.SelectToken("result.points[0].id")?.ToString() ?? string.Empty;
            var assetRoute = jObject.SelectToken("result.points[0].payload.asset_route")?.ToString() ?? string.Empty;
            
            if (string.IsNullOrWhiteSpace(assetText))
                throw new Exception("The Scroll payload does not contain asset text.");

            if (string.IsNullOrWhiteSpace(pointId))
                throw new Exception("The Scroll payload does not contain point ID.");

            if (string.IsNullOrWhiteSpace(assetRoute))
                throw new Exception("The Scroll payload does not contain asset route.");

            return (assetText, pointId);
        }

        private (string, string) ParsePointResponse(string jsonResponse)
        {
            var jObject = JObject.Parse(jsonResponse);

            var assetText = jObject.SelectToken("result.payload.asset_text")?.ToString() ?? string.Empty;
            var pointId = jObject.SelectToken("result.id")?.ToString() ?? string.Empty;
            var assetRoute = jObject.SelectToken("result.payload.asset_route")?.ToString() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(assetText))
                throw new Exception("The point payload does not contain asset text.");

            if (string.IsNullOrWhiteSpace(pointId))
                throw new Exception("The point payload does not contain point ID.");

            if (string.IsNullOrWhiteSpace(assetRoute))
                throw new Exception("The point payload does not contain asset route.");

            return (assetText, pointId);
        }

        public async Task<(string, string)> GetQdrantPointById(string pointGuid)
        {
            ValidatePointGuid(pointGuid);

            var collectionName = GetCollectionName();
            var jsonResponse = await ExecuteGetPointRequest(collectionName, pointGuid);

            return ParsePointResponse(jsonResponse);
        }

        private void ValidatePointGuid(string pointGuid)
        {
            if (string.IsNullOrWhiteSpace(pointGuid))
            { 
                _logger.LogError($"PointGuid cannot be null or whitespace.");
                throw new ArgumentException(nameof(pointGuid), "PointGuid cannot be null or whitespace.");
            }
        }

        private async Task<string> ExecuteGetPointRequest(string collectionName, string pointGuid)
        {
            HttpResponseMessage response;
            var stopwatch = new Stopwatch();
            stopwatch.Start();
            try
            {
                response = await _client.GetAsync($"/collections/{collectionName}/points/{pointGuid}");
                stopwatch.Stop();
                _logger.LogInformation($"Time taken for ExecuteGetPointRequest: {stopwatch.ElapsedMilliseconds}ms");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError($"Error occurred while making the GET request to Qdrant: {ex.Message}");
                throw new Exception($"Error occurred while making the request to Qdrant: {ex.Message}", ex);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning($"Failed to retrieve point in Qdrant. Status Code: {response.StatusCode}. Reason: {response.ReasonPhrase}");
                throw new Exception($"Failed to retrieve point in Qdrant. Status Code: {response.StatusCode}. Reason: {response.ReasonPhrase}");
            }
            return await response.Content.ReadAsStringAsync();
        }
    }
}
