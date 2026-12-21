using System.IO;

namespace Hector.PDF
{
    // PdfPig reports a missing file differently per entry point, so Hector checks first and owns the exception.
    internal static class PDFPathGuard
    {
        public static void EnsureFileExists(string filePath)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"No file exists at: {filePath}", filePath);
            }
        }

        public static void EnsureFilesExist(string[] filePaths)
        {
            foreach (string filePath in filePaths)
            {
                EnsureFileExists(filePath);
            }
        }
    }
}
