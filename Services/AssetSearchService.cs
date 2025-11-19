using Conversium.Models;
using System.Configuration;
using System.Text.RegularExpressions;

namespace Conversium.Services
{
    public class AssetSearchService
    {
        private readonly OpenAIEmbeddingService _openAIEmbeddingService;
        private readonly QdrantService _qdrantService;
        private readonly AzureTableStorageClientAccountsService _azureTableStorageClientAccountsService;
        private readonly ILogger<AssetSearchService> _logger;
        private readonly IConfiguration _configuration;

        public AssetSearchService(OpenAIEmbeddingService openAIEmbeddingService, QdrantService qdrantService, AzureTableStorageClientAccountsService azureTableStorageClientAccountsService, ILogger<AssetSearchService> logger, IConfiguration configuration)
        {
            _openAIEmbeddingService = openAIEmbeddingService;
            _qdrantService = qdrantService;
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;
            _logger = logger;
            _configuration = configuration;
        }

        public async Task<List<AssetSearchResult>> SearchForRelevantAsset(string clientId, string userIntent)
        {
            var results = new List<AssetSearchResult>();

            // If userIntent does not match special phrase or if FetchFromClientAccountsMetaData fails or returns empty
            // Fetch embeddings from OpenAI
            List<float> requestEmbeddings = await _openAIEmbeddingService.GetEmbeddings(userIntent);
            _logger.LogInformation("Fetched embeddings for user intent.");

            // Fetch Asset from Qdrant
            return await _qdrantService.SearchQdrantForSalesInfo(clientId, requestEmbeddings);
        }

    }

}
