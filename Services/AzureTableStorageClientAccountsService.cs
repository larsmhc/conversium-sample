using Azure.Data.Tables;
using Newtonsoft.Json.Linq;
using Microsoft.Extensions.Configuration;
using System.Configuration;
using Azure;
using Conversium.Utilities;
using Conversium.Models;
using Microsoft.Extensions.Caching.Memory;

namespace Conversium.Services
{
    public class AzureTableStorageClientAccountsService
    {
        private readonly IMemoryCache _cache;
        private readonly ILogger _logger;
        private const string CachePrefix = "ClientAccountsMetaData_";
        private readonly TimeSpan cacheExpiration;
        private readonly TableClient _clientAccountsClient;

        public AzureTableStorageClientAccountsService(ILogger<AzureTableStorageService> logger, IMemoryCache cache, 
            IConfiguration configuration, ClientAccountsClient clientAccountsClient)
        {
            _cache = cache;
            _logger = logger;
            string cacheExpirationConfig = configuration.GetValue<string>("ClientAccounts:CacheExpirationHMS");
            cacheExpiration = ParseExpiration(cacheExpirationConfig);
            _clientAccountsClient = clientAccountsClient.Client;
        }

        public async Task<ClientAccountsMetaData> GetClientAccountMetadataAsync(string clientId)
        {
            var cacheKey = CachePrefix + clientId;
            if (_cache.TryGetValue(cacheKey, out ClientAccountsMetaData cachedData))
            {
                return cachedData;
            }

            // Await the asynchronous call
            var data = await FetchFromTableStorageAsync(clientId);

            // Store the data in the cache with an expiration
            _cache.Set(cacheKey, data, cacheExpiration);

            return data;
        }


        public async Task<ClientAccountsMetaData> FetchFromTableStorageAsync(string clientId)
        {
            try
            {
                if (string.IsNullOrEmpty(clientId))
                {
                    _logger.LogError("FetchFromTableStorageAsync called with null or empty clientId");
                    throw new ArgumentException("Client ID cannot be null or empty", nameof(clientId));
                }

                var partitionFilter = TableClient.CreateQueryFilter($"(PartitionKey eq 'saleslead' or PartitionKey eq 'customersupport')");
                var statusFilter = TableClient.CreateQueryFilter($"RowKey eq {clientId}");
                var combinedFilter = $"{partitionFilter} and {statusFilter}";

                // Use asynchronous query method
                var results = new List<ClientAccountsMetaData>();
                await foreach (var result in _clientAccountsClient.QueryAsync<ClientAccountsMetaData>(combinedFilter))
                {
                    results.Add(result);
                }

                if (!results.Any())
                {
                    _logger.LogError("No ClientAccountsMetaData found for clientId: {ClientId}", clientId);
                    throw new InvalidOperationException($"No ClientAccountsMetaData found for clientId: {clientId}");
                }

                if (results.Count > 1)
                {
                    _logger.LogError("Multiple ClientAccountsMetaData records found for clientId: {ClientId}. This is unexpected.", clientId);
                    throw new InvalidOperationException($"Multiple ClientAccountsMetaData records found for clientId: {clientId}");
                }

                return results.Single();
            }
            catch (RequestFailedException ex) // Specific exception from Azure SDK
            {
                _logger.LogError(ex, "Error querying ClientAccountsMetaData from Azure Table for clientId: {ClientId}", clientId);
                throw new ApplicationException($"Error querying ClientAccountsMetaData from Azure Table for clientId: {clientId}", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An unexpected error occurred while querying ClientAccountsMetaData for clientId: {ClientId}", clientId);
                throw;
            }
        }
        private TimeSpan ParseExpiration(string expiration)
        {
            if (string.IsNullOrWhiteSpace(expiration))
                throw new ConfigurationErrorsException("Invalid cacheExpiration configuration");

            char timeUnit = expiration[^1]; // gets the last character
            if (!double.TryParse(expiration[..^1], out double value)) // gets the substring excluding the last character
                throw new ConfigurationErrorsException("Invalid cacheExpiration configuration");

            return timeUnit switch
            {
                'h' => TimeSpan.FromHours(value),
                'm' => TimeSpan.FromMinutes(value),
                's' => TimeSpan.FromSeconds(value),
                _ => throw new ConfigurationErrorsException($"Invalid time unit in cacheExpiration: {timeUnit}")
            };
        }
    }
}

