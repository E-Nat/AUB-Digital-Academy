using Microsoft.AspNetCore.Http;

namespace AUBDigitalAcademy.Services.Interfaces;

public interface IBookStorageService
{
    Task<(bool Success, string? FileUrl, long? FileSize, string? ErrorMessage)> SaveBookPdfAsync(IFormFile file);

    (string FullPath, string ContentType)? GetBookPhysicalPath(string fileName);

    Task<bool> DeleteBookFileAsync(string? storedPathOrUrl);
}
