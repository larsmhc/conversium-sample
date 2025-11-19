using Newtonsoft.Json.Linq;

namespace Conversium.Services
{
    public class ErrorMessageService
    {
        public void AddErrorMessage(JObject stardustJson, string MsgText, string MsgType)
        {
            JObject errorMessage = new JObject
            {
                { "msg_text", MsgText },
                { "msg_type", MsgType }
            };

            JArray addErrorMsg = (JArray)stardustJson["dp_conversium"]["dp_trans"]["dp_errmsg"];
            addErrorMsg.Add(errorMessage);
        }
    }
}
