using Azure.Data.Tables;

namespace Conversium.Utilities
{
    public class UserMsgPromptsClient
    {

        public TableClient Client { get; }

        public UserMsgPromptsClient(TableClient client)
        {
            Client = client;
        }

    }

    public class ClientAccountsClient
    {

        public TableClient Client { get; }

        public ClientAccountsClient(TableClient client)
        {
            Client = client;
        }

    }
}
