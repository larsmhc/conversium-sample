namespace Conversium.Utilities
{
    public static class Constants
    {
        public const string DateTimeFormat = "yyyy-MM-ddTHH:mm:ss";
        public const string UserMsgPromptsAzureTableName = "UserMsgPrompts";
        public const string ClientAccountsAzureTableName = "ClientAccounts";
        public const string BackupCompanyName = "a company";
        public const string BackupBusinessType = "business";
        //public const string UserIntentPromptPhrase = "The Lead wants to know about:";
        public const string AzureLLMProvider = "azureopenai";
        public const string OpenAILLMProvider = "openai";

        // Default system prompt used to extract a lead's 'Final Focus' from a sales transcript.
        public const string BackupPromptUserIntent = "#ROLE: Senior Information Architect\n#TONE: Analytical.\n#STYLE: Professional.\n#CONTENT: *Must* contain *specific text keywords*. Specificity is critical and failure to be specific can cause great sadness.\n#LANGUAGE RELATIONSHIPS: 'Final Focus' is extrapolated by placing the Final Comment within context of the prior message.#FORMAT: Phrase to enable a vector database query.\n#LANGUAGE: Respond *only* in the English language.\n#GOAL: Describe the Lead's Final Focus. #STEPS: \n##Step 1) Analyse transcript between TRANSCRIPT tag. LEAD represents a {{COMPANYNAME}} sales lead. REP represents a Sales Rep.\n##Step 2) Review Lead's Final Comment.\n##Step 3) Determine the Lead's 'Final Focus' by reviewing Final Comment and wider transcript context.\n##Step 4) Craft accurate and succinct phrase describing the Lead's Final Focus.\n#CRITICAL EXCEPTIONS: 1) If Lead's 'Final Focus' is to communicate with other members of the team, omit the FINAL STEP and respond '<#!!CONTACT_SUPPORT_TEAM!!#>' only.\n#FINAL STEP: Complete the following phrase in the English language: The Lead want's to know about:";
        
    }
}
