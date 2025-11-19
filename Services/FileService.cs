namespace Conversium.Services
{
    public class FileService
    {
        private readonly IWebHostEnvironment _env;

        public FileService(IWebHostEnvironment env)
        {
            _env = env;
        }

        public async Task<string> ReadFileContentsAsync(string pathName, string fileName)
        {
            string folderPath = Path.Combine(_env.ContentRootPath, pathName);
            string filePath = Path.Combine(folderPath, fileName);

            if (!System.IO.File.Exists(filePath))
            {
                throw new FileNotFoundException($"The file at {filePath} was not found.");
            }

            using (StreamReader reader = new StreamReader(filePath))
            {
                string content = await reader.ReadToEndAsync();
                return content.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            }
        }
    }
}
