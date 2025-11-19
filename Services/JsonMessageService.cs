using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Microsoft.Extensions.Configuration;
using Conversium.Services;

namespace Conversium.Services
{
    public class JsonMessageService
    {
        private readonly FileService _fileService;
        private readonly IConfiguration _configuration;
        private readonly InitializationService _initializationService;

        public JsonMessageService(FileService fileService, IConfiguration configuration, InitializationService initializationService)
        {
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _initializationService = initializationService;
        }

        public async Task<JObject> GetChatTemplateJson()
        {
            string fileContents = await _initializationService.GetChatJsonTemplate();

            JObject jsonObject;

            try
            {
                jsonObject = JObject.Parse(fileContents);
            }
            catch (JsonReaderException ex)
            {
                // Log exception or do something with it here
                throw new ArgumentException("Invalid JSON in file.", ex);
            }

            return jsonObject;
        }
    }
}
