namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Unified compatibility facade aggregating focused curriculum, quiz, assignment, learning, and gradebook services.
/// New code should inject the focused domain interfaces directly.
/// </summary>
public interface ICurriculumService :
    ICurriculumAuthoringService,
    IQuizService,
    IAssignmentService,
    IStudentLearningService,
    IGradebookService
{
}
