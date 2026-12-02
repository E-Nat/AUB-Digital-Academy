using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Aggregates student assessment performance and course gradebook summaries.
/// </summary>
public interface IGradebookService
{
    Task<StudentGradesViewModel> GetStudentGradesAsync(string studentId, int? courseId = null);
}
