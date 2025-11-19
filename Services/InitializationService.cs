using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs;
using Azure;
using Conversium.Utilities;
using Azure.Data.Tables;
using Azure.Data.Tables.Models;

namespace Conversium.Services
{
    // ***** SINGLETON SERVICE INITIATED ONCE AT APPLICATION START-UP. SEE: PROGRAM.CS ****
    public class InitializationService
    {

        private readonly IConfiguration _configuration;
        private readonly FileService _fileService;
        private readonly ILogger _logger;
        private string _getChatPrompt;
        private string _getUserIntentPrompt;
        private string _getTransactionPromptUser;
        private string _getTransactionPromptAssistant;
        private string _getChatJsonTemplate;
        
        public InitializationService(IConfiguration configuration, FileService fileService, ILoggerFactory loggerFactory)
        {
            _configuration = configuration;
            _fileService = fileService;
            _logger = loggerFactory.CreateLogger<InitializationService>();
        }

        public async Task LoadFileIntoCacheAsync()
        {
            _getChatJsonTemplate = await LoadFileAsync("Json", "GetChatJsonTemplate");
            _getChatPrompt = await LoadFileAsync("Prompt", "GetChatPrompt");
            _getUserIntentPrompt = await LoadFileAsync("Prompt", "GetUserIntentPrompt");
            _getTransactionPromptUser = await LoadFileAsync("Prompt", "GetTransactionPromptUser");
            _getTransactionPromptAssistant = await LoadFileAsync("Prompt", "GetTransactionPromptAssistant");
            
        }

        public async Task<string> GetChatJsonTemplate()
        {
            bool loadFromFileEachCall = _configuration.GetValue<bool>("LoadDiskFileOnEachCall");
            if (loadFromFileEachCall || _getChatJsonTemplate == null)
            {
                _getChatJsonTemplate = await LoadFileAsync("Json", "GetChatJsonTemplate"); 
            }
            return _getChatJsonTemplate;
        }

        public async Task<string> GetChatPromptAsync()
        {
            bool loadFromFileEachCall = _configuration.GetValue<bool>("LoadDiskFileOnEachCall");
            if (loadFromFileEachCall || _getChatPrompt == null)
            {
                _getChatPrompt = await LoadFileAsync("Prompt", "GetChatPrompt"); 
            }
            return _getChatPrompt;
        }

        public async Task<string> GetUserIntentPromptAsync()
        {
            bool loadFromFileEachCall = _configuration.GetValue<bool>("LoadDiskFileOnEachCall");
            if (loadFromFileEachCall || _getUserIntentPrompt == null)
            {
                _getUserIntentPrompt = await LoadFileAsync("Prompt", "GetUserIntentPrompt"); 
            }
            return _getUserIntentPrompt;
        }

        public async Task<string> GetTransactionPromptUserAsync()
        {
            bool loadFromFileEachCall = _configuration.GetValue<bool>("LoadDiskFileOnEachCall");
            if (loadFromFileEachCall || _getTransactionPromptUser == null)
            {
                _getTransactionPromptUser = await LoadFileAsync("Prompt", "GetTransactionPromptUser"); 
            }
            return _getTransactionPromptUser;
        }

        public async Task<string> GetTransactionPromptAssistantAsync()
        {
            bool loadFromFileEachCall = _configuration.GetValue<bool>("LoadDiskFileOnEachCall");
            if (loadFromFileEachCall || _getTransactionPromptAssistant == null)
            {
                _getTransactionPromptAssistant = await LoadFileAsync("Prompt","GetTransactionPromptAssistant"); 
            }
            return _getTransactionPromptAssistant;
        }

        private async Task<string> LoadFileAsync(string pathName, string configName)
        {
            return await _fileService.ReadFileContentsAsync(pathName, _configuration[configName]);
        }

        public async Task CreateUserMsgPromptsTableIfNotExistsAsync()
        {
            try
            {

                string connectionString = _configuration.GetValue<string>("UserMsgPrompts:AzureTableConnectionString");
                string tableName = Constants.UserMsgPromptsAzureTableName;

                TableServiceClient tableServiceClient = new TableServiceClient(connectionString);
                TableClient tableClient = tableServiceClient.GetTableClient(tableName);

                // Check if the table exists and create if it doesn't
                await tableClient.CreateIfNotExistsAsync();
            }
            catch (RequestFailedException ex) when (ex.ErrorCode == TableErrorCode.TableAlreadyExists)
            {
                // This catch block handles the specific case where a table is being created simultaneously from another operation.
                // Log a warning or informational message here if you have a logging system in place.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create table in CreateUserMsgPromptsTableIfNotExistsAsync");
                throw; // Re-throw the exception or handle it based on your requirements
            }
        }

        public async Task CreateClientAccountsTableIfNotExistsAsync()
        {
            try
            {

                string connectionString = _configuration.GetValue<string>("ClientAccounts:AzureTableConnectionString");
                string tableName = Constants.ClientAccountsAzureTableName;

                TableServiceClient tableServiceClient = new TableServiceClient(connectionString);
                TableClient tableClient = tableServiceClient.GetTableClient(tableName);

                // Check if the table exists and create if it doesn't
                await tableClient.CreateIfNotExistsAsync();
            }
            catch (RequestFailedException ex) when (ex.ErrorCode == TableErrorCode.TableAlreadyExists)
            {
                // This catch block handles the specific case where a table is being created simultaneously from another operation.
                // Log a warning or informational message here if you have a logging system in place.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create table in CreateClientAccountsTableIfNotExistsAsync");
                throw; // Re-throw the exception or handle it based on your requirements
            }
        }

    }
}

