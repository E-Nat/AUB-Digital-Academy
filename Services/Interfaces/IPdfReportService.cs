using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Generates standardized, server-side A4 PDF documents (no browser print dialog required).
/// </summary>
public interface IPdfReportService
{
    byte[] GenerateTranscriptPdf(StudentTranscriptViewModel model);

    byte[] GenerateDashboardReportPdf(AdminDashboardViewModel model);

    byte[] GenerateAnalyticsReportPdf(
        AdminReportsViewModel model,
        string? semesterLabel = null,
        string? majorLabel = null);
}
