
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Conversium.Services;
using Conversium.Models;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using System.Diagnostics;

namespace Conversium.Controllers
{

    [Route("api/[controller]")]
    [ApiController]
    public class ChatController : ControllerBase
    {
        private readonly ApiService _apiService;
        private readonly IConfiguration _configuration;
        private readonly SanitizationService _sanitizationService;
        private readonly FileService _fileService;
        private readonly ErrorMessageService _errorMessageService;
        private readonly OpenAIEmbeddingService _openAIEmbeddingService;
        private readonly QdrantService _qdrantService;
        private readonly JsonMessageService _jsonMessageService;
        private readonly ChatPromptService _chatPromptService;
        private readonly FirstResponseService _firstResponseService;
        private readonly AzureTableStorageService _azureTableStorageService;
        private readonly ILogger _logger;
        private readonly IntentExtractionService _intentExtractionService;
        private readonly ApiServiceCompletions _apiServiceCompletions;
        private readonly InitializationService _initializationService;
        private readonly EmailTriggerService _emailTriggerService;
        private readonly AssetSearchService _assetSearchService;
        private readonly ChatPromptWorkflowService _chatPromptWorkflowService;
        

        private readonly IWebHostEnvironment _env;
        private static readonly Dictionary<string, JObject> Sessions = new Dictionary<string, JObject>();
        private readonly float AcceptableSimilarityScore;

        public ChatController(ILogger<ChatController> logger, ErrorMessageService errorMessageService, FileService fileService, ApiService apiService,
            IConfiguration configuration, IWebHostEnvironment env, SanitizationService sanitizationService,
            OpenAIEmbeddingService openAIEmbeddingService, QdrantService qdrantService, JsonMessageService jsonMessageService, ChatPromptService chatPromptService,
            FirstResponseService firstResponseService, AzureTableStorageService azureTableStorageService, IntentExtractionService intentExtractionService,
            ApiServiceCompletions apiServiceCompletions, InitializationService initializationService, EmailTriggerService emailTriggerService, AssetSearchService assetSearchService, ChatPromptWorkflowService chatPromptWorkflowService)
        {
            _apiService = apiService;
            _apiServiceCompletions = apiServiceCompletions;
            _configuration = configuration;
            _env = env;
            _sanitizationService = sanitizationService;
            _fileService = fileService;
            _errorMessageService = errorMessageService;
            _openAIEmbeddingService = openAIEmbeddingService;
            _qdrantService = qdrantService;
            _jsonMessageService = jsonMessageService;
            _chatPromptService = chatPromptService;
            _firstResponseService = firstResponseService;
            _azureTableStorageService = azureTableStorageService;
            _logger = logger;
            _intentExtractionService = intentExtractionService;
            AcceptableSimilarityScore = float.Parse(_configuration["Qdrant:AcceptableSimilarityScore"]);
            _initializationService = initializationService;
            _emailTriggerService = emailTriggerService;
            _assetSearchService = assetSearchService;
            _chatPromptWorkflowService = chatPromptWorkflowService;
        }

#if !DEBUG
        [Authorize]
#endif
        [HttpPost]
        public async Task<ContentResult> Post([FromBody] ChatRequest chatRequest)
        {
            var stopwatch = new Stopwatch();
            stopwatch.Start();
            try
            {
                string clientId = User.FindFirstValue("ClientId");

                if (string.IsNullOrEmpty(clientId))
                {
                    _logger.LogError($"ClientId is missing:{clientId}");
                    throw new Exception();
                }

                string sessionId = chatRequest.SessionID;
                string userToken = chatRequest.UserToken;
                string sanitizedRequest = _sanitizationService.SanitizeUserInput(chatRequest.Request);

                // If it's the first session for this user get privacy and experiment text. The exit. In future should be another endpoint??
                if (sanitizedRequest == "[init]")
                {
                    try
                    {
                        JObject? jsonResponse = null;

                        jsonResponse = await _firstResponseService.GetFirstSessionResponse(clientId);

                        //_logger.LogInformation($"Time taken for isNewSession ChatRequest: {stopwatch.ElapsedMilliseconds}ms");
                        return JsonContent(jsonResponse);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError($"Error occurred while processing [init]: {ex.Message}");

                        var jsonResponse = new
                        {
                            dp_conversium = new
                            {
                                dp_chat = "",
                                dp_init_msg = "AI Assistant is experimental and may produce inaccurate information.  Regarding information you share, please see our Privacy Policy."
                            }
                        };

                        return JsonContent(jsonResponse);
                    }
                }
                _logger.LogInformation($"Time taken for AA: {stopwatch.ElapsedMilliseconds}ms");
                
                
                //BUILD GENESIS PROMPT
                //Fetch User's ChatPrompt or template prompt
                var (chatPromptObject, isNewSession, emailAuditLogEntries) = await _azureTableStorageService.GetChatPrompt(clientId, sessionId);

                if (chatPromptObject == null)
                {
                    // Handle the error if chatPromptObject is null
                    _logger.LogError($"Failed to get chat prompt. ClientId:{clientId}");
                    throw new Exception();
                }
                _logger.LogInformation($"Time taken for AB GetChatPrompt: {stopwatch.ElapsedMilliseconds}ms");
                //Initialise template prompt with default assistant msg and default asset_text from vector db
                if (isNewSession)
                {
                    chatPromptObject = await _firstResponseService.InitialiseFirstPromptObject(clientId, sessionId, userToken, chatPromptObject);
                }
                _logger.LogInformation($"Time taken for AC InitialiseFirstPromptObject: {stopwatch.ElapsedMilliseconds}ms");
                
                
                //add user's request to the Prompt
                chatPromptObject = await _chatPromptService.UpdateChatPromptWithUserMsg(chatPromptObject, sanitizedRequest, sessionId, clientId);
                _logger.LogInformation($"Time taken for AD UpdateChatPromptWithUserMsg: {stopwatch.ElapsedMilliseconds}ms");


                //GET USER INTENT
                string userIntent = sanitizedRequest; // Initialize with default value of User's sanitizedRequest
                
                try
                {
                    // Creating tasks for user intent and user action prompts
                    var userIntentPrompt = await _intentExtractionService.GetUserIntentPrompt(chatPromptObject, clientId,false);
                    
                    
                    // Execute GetLLMResponse in parallel for both intent and action prompts
                    var getLLMResponseTasks = new Task<JObject>[] {
                        _apiService.GetLLMResponse(userIntentPrompt, clientId),
                    };

                    // Await the completion of both LLM response tasks
                    var responses = await Task.WhenAll(getLLMResponseTasks);


                    // Extract responses
                    string LLMIntent = await _intentExtractionService.getExtractedIntent(responses[0], clientId,false);
                    
                    // Use LLM intent if it's not null or empty
                    if (!string.IsNullOrEmpty(LLMIntent))
                    {
                        _logger.LogWarning($"Extracted LLMIntent: {LLMIntent?.ToString()}");
                        userIntent = LLMIntent;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError($"Error extracting User Intent: {ex.Message}. Using sanitized request as fallback.");
                }
                _logger.LogInformation($"Time taken for AE cleanExtractedIntent: {stopwatch.ElapsedMilliseconds}ms");



                //update Prompt Body as required.
                string userIntentAction = "promptContactUsWorkflow"; //TEMP until we have need for additional workflow. Then we need above GetUserIntentPrompt
                chatPromptObject = await _chatPromptWorkflowService.UpdateChatPromptWithWorkflow(chatPromptObject, clientId, userIntentAction);
                _logger.LogInformation($"Time taken for AF UpdateChatPromptWithWorkflow: {stopwatch.ElapsedMilliseconds}ms");

                // Get Prompt Asset from ClientAccountsMetaData
                var searchResults = await _assetSearchService.SearchForRelevantAsset(clientId, userIntent);
                _logger.LogInformation($"Time taken for AG SearchForRelevantAsset: {stopwatch.ElapsedMilliseconds}ms");

                
                if (searchResults.Any())
                {
                    var firstResult = searchResults[0];
                    var firstScore = firstResult.Score;
                    _logger.LogWarning($"AcceptableSimilarityScore: {firstScore.ToString()}");
                    
                    if (firstScore >= AcceptableSimilarityScore)
                    {
                        //Update User's prompt with Relevant Sales Asset
                        _chatPromptService.UpdateActiveChatPromptAsset(ref chatPromptObject, firstResult.AssetText, firstResult.PointId, sessionId);
                    }
                }
                _logger.LogInformation($"Time taken for AH UpdateActiveChatPromptAsset: {stopwatch.ElapsedMilliseconds}ms");

                //GET LLM RESPONSE
                JObject stardustResponse;
                stardustResponse = await _apiService.GetLLMResponse(chatPromptObject, clientId);
                
                _logger.LogInformation($"Time taken for AI GetLLMResponse: {stopwatch.ElapsedMilliseconds}ms");

                JObject ChatJson = await _jsonMessageService.GetChatTemplateJson();
                _logger.LogInformation($"Time taken for AJ GetChatTemplateJson: {stopwatch.ElapsedMilliseconds}ms");
                
                //Also cleans ChatJson of System/LLM keywords
                _chatPromptService.PopulateResponseJson(ChatJson, stardustResponse, sanitizedRequest);
                _logger.LogInformation($"Time taken for AK PopulateResponseJson: {stopwatch.ElapsedMilliseconds}ms");

                //update prompt with latest LLM response
                chatPromptObject = await _chatPromptService.UpdateChatPromptWithAssistantMsg(chatPromptObject, stardustResponse);
                _logger.LogInformation($"Time taken for AL UpdateChatPromptWithAssistantMsg: {stopwatch.ElapsedMilliseconds}ms");

                //Are we sending an email
                var (emailFlagExists, emailSent) = await _emailTriggerService.IfExistsSendContactDetails(chatPromptObject, emailAuditLogEntries, sessionId, clientId);
                _logger.LogInformation($"Time taken for AM IfExistsSendContactDetails: {stopwatch.ElapsedMilliseconds}ms");

                //update azure storage with the latest Prompt
                chatPromptObject = await _chatPromptService.UpdateChatPromptInStorage(chatPromptObject, stardustResponse, sessionId, clientId, userToken, emailFlagExists, emailSent, emailAuditLogEntries);
                _logger.LogInformation($"Time taken for AN UpdateChatPromptInStorage: {stopwatch.ElapsedMilliseconds}ms");

                //Return the JSON
                _logger.LogInformation($"Time taken for ChatRequest: {stopwatch.ElapsedMilliseconds}ms");
                stopwatch.Stop();
                return JsonContent(ChatJson);

            }
            catch (Exception ex)
            {
                _logger.LogError($"Error occurred while processing ChatRequest: {ex.Message}");

                var jsonResponse = new
                {
                    dp_conversium = new
                    {
                        dp_chat = "Unfortunately a timeout occurred and I could not respond. Let's try again. Thanks.",
                        dp_init_msg = ""
                    }
                };
                return JsonContent(jsonResponse);
            }
        }
        private ContentResult JsonContent(object obj)
        {
            var jsonString = JsonConvert.SerializeObject(obj);
            return new ContentResult
            {
                Content = jsonString,
                ContentType = "application/json"
            };
        }
    }
}

