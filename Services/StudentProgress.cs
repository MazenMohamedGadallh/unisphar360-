namespace UniSphere.Api.Services;

// Tells the student shell that XP or the streak changed (a topic mastered, a level passed), so its HUD reloads.
public class StudentProgress
{
    public event Action? Changed;

    public void Notify() => Changed?.Invoke();
}
