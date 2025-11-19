using System.Text;
using System.Text.RegularExpressions;

namespace Conversium.Utilities
{
    public static class StringCleaning
    {
        public static string CleanMessageForJson(string message)
        {
            if (string.IsNullOrEmpty(message)) return message;

            // You can expand on this method to clean other characters as needed
            return message
                .Replace("\"", "\\\"")  //Replace " with \"
                .Replace("\\", "\\\\") // Replace \ with \\
                .Replace("}", "")
                .Replace("{", "");

        }

        public static string CleanChatStringOfSystemFlags(string message)
        {
            if (string.IsNullOrEmpty(message)) return message;

            // Use Regex.Replace for pattern matching and replacements
            message = Regex.Replace(message, @"\[\*\*.*?\*\*\]", string.Empty, RegexOptions.Singleline); //i.e. [**Directive:.....**]
            message = Regex.Replace(message, @"\[\^\d+\^\]", string.Empty);
            message = Regex.Replace(message, @"`", string.Empty, RegexOptions.Singleline);
            message = Regex.Replace(message, @"<#\!\!.*?\!\!#>", string.Empty, RegexOptions.Singleline); //i.e. <#!!CONTACT_CHATBOT_TEAM!!#>

            return message;

        }

        public static string CleanQdrantStringOfAugmentationInfo(string message)
        {
            if (string.IsNullOrEmpty(message)) return message;

            // Regex to remove the pattern [!!** **!!] including all contents between them
            string pattern = @"\[!!\*\*\s*.*?\*\*!!\]";
            message = Regex.Replace(message, pattern, string.Empty, RegexOptions.Singleline);

            return message;
        }


        public static string DownScaleMarkdownHeadings(string message)
        {
            // This regex finds Markdown headings and captures the pound/hash symbols and the heading text separately.
            Regex regex = new Regex(@"(#+)\s*(.*)");

            return regex.Replace(message, match =>
            {
                // Count the number of hash symbols to determine the heading level
                int headingLevel = match.Groups[1].Value.Length;

                // Increase the heading level to ensure no heading is larger than H3
                // If the heading level is less than 3, set it to 3 to make it no larger than H3
                int adjustedHeadingLevel = headingLevel < 4 ? 4 : headingLevel;

                // Construct the heading with the adjusted level
                string adjustedHeading = new String('#', adjustedHeadingLevel) + " " + match.Groups[2].Value;

                return adjustedHeading;
            });
        }

        public static string RemoveMoreThanOneQuestion(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return message;
            }

            // Define a regular expression to match up to the first question mark
            var regex = new Regex(@"^(.*?\?)[^?]*", RegexOptions.Singleline);

            // Match the regular expression with the message
            var match = regex.Match(message);

            if (match.Success)
            {
                // Return the string up to and including the first question mark
                return match.Groups[1].Value;
            }

            // If no question mark is found, return the original message
            return message;
        }


    }
}
