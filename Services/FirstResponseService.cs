using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json.Linq;
using System.Threading.Tasks;
using System.Diagnostics;

namespace Conversium.Services
{
    public class FirstResponseService
    {
        private readonly IConfiguration _configuration;
        private readonly FileService _fileService;
        private readonly QdrantService _qdrantService;
        private static readonly Dictionary<string, JObject> Sessions = new Dictionary<string, JObject>();
        private readonly JsonMessageService _jsonMessageService;
        private readonly ChatPromptService _chatPromptService;
        private readonly AzureTableStorageService _azureTableStorageService;
        private readonly AzureTableStorageClientAccountsService _azureTableStorageClientAccountsService;
        private readonly InitializationService _initializationService;
        private readonly ILogger _logger;

        public FirstResponseService(IConfiguration configuration, FileService fileService, QdrantService qdrantService,
            JsonMessageService jsonMessageService, ChatPromptService chatPromptService, AzureTableStorageService azureTableStorageService, AzureTableStorageClientAccountsService azureTableStorageClientAccountsService, InitializationService initializationService, ILogger logger)
        {
            _configuration = configuration;
            _fileService = fileService;
            _qdrantService = qdrantService;
            _jsonMessageService = jsonMessageService;
            _chatPromptService = chatPromptService;
            _azureTableStorageService = azureTableStorageService;
            _azureTableStorageClientAccountsService = azureTableStorageClientAccountsService;
            _initializationService = initializationService;
            _logger = logger;
        }

        public async Task<JObject> GetFirstSessionResponse(string clientId)
        {

            // Get the template content from the configuration
            JObject ChatJson = await _jsonMessageService.GetChatTemplateJson();

            // Fetch ClientAccountsMetaData for the clientId
            var clientMetadata = await _azureTableStorageClientAccountsService.GetClientAccountMetadataAsync(clientId);

            //Ultimate backup text
            string backupInitMsg = "AI Assistant is experimental and may produce inaccurate information.  Regarding information you share, please see our Privacy Policy";

            // Add boilerplate message and first chat transaction text to the JSON.
            ChatJson["dp_conversium"]["dp_init_msg"] = clientMetadata.aiInitMsg ?? backupInitMsg;

            return ChatJson;
        }

        public async Task<JObject> InitialiseFirstPromptObject(string clientId, string sessionId, string userToken, JObject chatPromptObject)
        {


            // Get the template content from the configuration
            string templateContent = await _initializationService.GetTransactionPromptAssistantAsync();

            // Fetch ClientAccountsMetaData for the clientId
            var clientMetadata = await _azureTableStorageClientAccountsService.GetClientAccountMetadataAsync(clientId);

            //Ultimate backup text
            string backupFirstChatMsg = "What would you like to know?";

            JObject assistantJsonLine = JObject.Parse(templateContent.Replace("{{ROLE}}", "assistant").Replace("{{TRANSACTION}}", clientMetadata.aiFirstChat ?? backupFirstChatMsg));

            // Get the "messages" array from the prompt
            JArray messages = (JArray)chatPromptObject["messages"];
            messages.Add(assistantJsonLine);


            //Get and add initial Asset_Text
            string firstLoadPointId = clientMetadata.firstLoadPointId;

            string assetText;
            string pointId;
            if (string.IsNullOrWhiteSpace(firstLoadPointId))
            {
                var stopwatch = new Stopwatch();
                stopwatch.Start();
                _logger.LogInformation($"Time before GetQdrantPointByAssetRoute: {stopwatch.ElapsedMilliseconds}ms");
                (assetText, pointId) = await _qdrantService.GetQdrantPointByAssetRoute(clientId, "/");
                _logger.LogInformation($"Time after GetQdrantPointByAssetRoute: {stopwatch.ElapsedMilliseconds}ms");
                stopwatch.Stop();
            }
            else
            {
                var stopwatch = new Stopwatch();
                stopwatch.Start();
                _logger.LogInformation($"Time before GetQdrantPointByAssetRoute: {stopwatch.ElapsedMilliseconds}ms");
                (assetText, pointId) = await _qdrantService.GetQdrantPointById(firstLoadPointId);
                _logger.LogInformation($"Time after GetQdrantPointByAssetRoute: {stopwatch.ElapsedMilliseconds}ms");
                stopwatch.Stop();
            }

            //Update User's prompt with Relevant Sales Asset
            _chatPromptService.UpdateActiveChatPromptAsset(ref chatPromptObject, assetText, pointId, sessionId);

            //Console.WriteLine($"chatPromptObject: {chatPromptObject.ToString()}");

            // Update the azure table with the modified prompt
            //await _azureTableStorageService.SetChatPromptAsync(clientId, sessionId, userToken, chatPromptObject, false);

            return chatPromptObject;
        }
    }
}
