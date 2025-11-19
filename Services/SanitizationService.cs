namespace Conversium.Services
{
    public class SanitizationService
    {
        /// <summary>
        /// Sanitizes user input to prevent undesired characters and potential security issues.
        /// </summary>
        /// <param name="input">The raw user input.</param>
        /// <returns>The sanitized input string.</returns>
        public string SanitizeUserInput(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            // Remove or encode potentially harmful characters
            input = input.Replace("&", "&amp;");  // Do this first to avoid double encoding
            input = input.Replace("<", "&lt;");
            input = input.Replace(">", "&gt;");

            input = input.Replace("\\", "\\\\"); // Escape the backslash itself in JSON strings
            input = input.Replace("\"", "\\\""); // Then escape the double quotes

            // Remove backticks
            input = input.Replace("`", "");

            return input;
        }


    }

}
