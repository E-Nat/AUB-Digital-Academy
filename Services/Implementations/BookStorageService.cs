using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

public class BookStorageService : IBookStorageService
{
    private readonly string _storageFolder;
    private readonly ILogger<BookStorageService> _logger;

    private const string InternalBookRoutePrefix = "/Student/BookFile/";
    private const long MaxFileSize = 50L * 1024 * 1024; // 50 MB

    public BookStorageService(IWebHostEnvironment environment, ILogger<BookStorageService> logger)
    {
        _logger = logger;
        _storageFolder = Path.Combine(environment.ContentRootPath, "App_Data", "Uploads", "Books");
        if (!Directory.Exists(_storageFolder))
        {
            Directory.CreateDirectory(_storageFolder);
        }
    }

    /// <summary>
    /// Validates that a book FileUrl points strictly to an internal uploaded PDF
    /// served via /Student/BookFile/{fileName}.pdf (no external URLs or other formats).
    /// </summary>
    public static string? NormalizeInternalBookPdfUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;

        var trimmed = url.Trim();
        if (!trimmed.StartsWith(InternalBookRoutePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var fileName = trimmed[InternalBookRoutePrefix.Length..];
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName.Contains('/') ||
            fileName.Contains('\\') ||
            fileName.Contains('?') ||
            fileName.Contains('#') ||
            fileName != Path.GetFileName(fileName))
        {
            return null;
        }

        if (!string.Equals(Path.GetExtension(fileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return $"{InternalBookRoutePrefix}{fileName}";
    }

    public static bool IsInternalBookPdfUrl(string? url) => NormalizeInternalBookPdfUrl(url) != null;

    public static bool ValidatePdfSignature(Stream stream)
    {
        if (stream == null || !stream.CanRead) return false;

        var header = new byte[8];
        long originalPos = stream.CanSeek ? stream.Position : 0;
        int bytesRead = stream.Read(header, 0, header.Length);
        if (stream.CanSeek) stream.Position = originalPos;

        if (bytesRead < 4) return false;

        // Block Windows PE ('MZ') and Linux ELF executables
        if ((header[0] == 0x4D && header[1] == 0x5A) ||
            (header[0] == 0x7F && header[1] == 0x45 && header[2] == 0x4C && header[3] == 0x46))
        {
            return false;
        }

        // PDF magic bytes: %PDF (0x25, 0x50, 0x44, 0x46)
        return header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46;
    }

    public async Task<(bool Success, string? FileUrl, long? FileSize, string? ErrorMessage)> SaveBookPdfAsync(IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return (false, null, null, "Please select a PDF file to upload.");
        }

        if (file.Length > MaxFileSize)
        {
            return (false, null, null, "PDF file exceeds the 50 MB maximum upload limit.");
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!string.Equals(ext, ".pdf", StringComparison.Ordinal))
        {
            return (false, null, null, "Only PDF (.pdf) files are supported for books and resources.");
        }

        using (var stream = file.OpenReadStream())
        {
            if (!ValidatePdfSignature(stream))
            {
                return (false, null, null, "Uploaded file does not have a valid PDF signature.");
            }
        }

        var secureFileName = $"{Guid.NewGuid():N}.pdf";
        var destinationPath = Path.Combine(_storageFolder, secureFileName);
        var canonicalPath = Path.GetFullPath(destinationPath);
        if (!canonicalPath.StartsWith(Path.GetFullPath(_storageFolder), StringComparison.OrdinalIgnoreCase))
        {
            return (false, null, null, "Invalid book storage path.");
        }

        try
        {
            await using var fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await file.CopyToAsync(fs);
            _logger.LogInformation("Saved book PDF file {FileName} ({Size} bytes).", secureFileName, file.Length);
            return (true, $"{InternalBookRoutePrefix}{secureFileName}", file.Length, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save book PDF file.");
            return (false, null, null, "An internal error occurred while saving the PDF file.");
        }
    }

    public (string FullPath, string ContentType)? GetBookPhysicalPath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;

        var safeFileName = Path.GetFileName(fileName);
        if (!string.Equals(Path.GetExtension(safeFileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var fullPath = Path.Combine(_storageFolder, safeFileName);
        var canonicalPath = Path.GetFullPath(fullPath);
        if (!canonicalPath.StartsWith(Path.GetFullPath(_storageFolder), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!File.Exists(fullPath)) return null;

        return (fullPath, "application/pdf");
    }

    public Task<bool> DeleteBookFileAsync(string? storedPathOrUrl)
    {
        var normalized = NormalizeInternalBookPdfUrl(storedPathOrUrl);
        if (normalized == null)
        {
            return Task.FromResult(false);
        }

        var safeFileName = Path.GetFileName(normalized);
        var fullPath = Path.Combine(_storageFolder, safeFileName);
        var canonicalPath = Path.GetFullPath(fullPath);
        if (!canonicalPath.StartsWith(Path.GetFullPath(_storageFolder), StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(false);
        }

        if (!File.Exists(fullPath)) return Task.FromResult(false);

        try
        {
            File.Delete(fullPath);
            _logger.LogInformation("Deleted book PDF file {FileName}.", safeFileName);
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete book PDF file {FileName}.", safeFileName);
            return Task.FromResult(false);
        }
    }
}
