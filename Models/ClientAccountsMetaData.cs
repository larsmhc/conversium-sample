using Azure;
using Azure.Data.Tables;

namespace Conversium.Models
{
    public class ClientAccountsMetaData: ITableEntity
    {
        public string PartitionKey { get; set; }
        public string RowKey { get; set; }
        public DateTimeOffset? Timestamp { get; set; }
        public ETag ETag { get; set; }

        public string companyName { get; set; }
        public string websiteUrl { get; set; }
        
        public string privacyPageName { get; set; }
        public string privacyUrl { get; set; }
        public string aiFirstChat { get; set; }
        public string aiInitMsg { get; set; }
        public string aiPrivacyMsg { get; set; }

        
        public string firstLoadPointId { get; set; }
        public string LLMModelName { get; set; } //Note: This ONLY relates to LLMProvider: openai
        public string LLMProvider { get; set; }

        public string BusinessType { get; set; }

        public string promptContactUsWorkflow { get; set; }
        public string contactEmailAddress { get; set; }

        public string promptGenesis { get; set; }
        public string promptGenesisLLMModelName { get; set; }
        public string promptGenesisDirective { get; set; }
        
        public string promptUserIntent { get; set; }
        public string promptUserIntentLLMModelName { get; set; }

        public string promptUserIntentAction { get; set; }

        public string promptUserIntentActionLLMModelName { get; set; }
        




    }
}
