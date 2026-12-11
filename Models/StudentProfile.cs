using System.ComponentModel.DataAnnotations;

namespace UniSphere.Api.Models;

/// What the student told us at onboarding: why they joined, what makes studying hard,
/// and the fixed tags the study rules use.
public class StudentProfile
{
    [Key]
    public int UserId { get; set; }
    public string Goals { get; set; } = "";
    public string Problems { get; set; } = "";
    public string Tags { get; set; } = "";          // comma list of StudentProfileService.AllTags
    public DateTime? CompletedAtUtc { get; set; }
}
