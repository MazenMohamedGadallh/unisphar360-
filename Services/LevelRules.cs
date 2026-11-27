namespace UniSphere.Api.Services;

/// Where a student stands in one subject. Level = levels already passed (starts at 0).
/// InLevel / Needed = topics mastered toward the next level. Points = all mastered topics.
public sealed record LevelState(int Level, int Points, int InLevel, int Needed, bool ExamReady, bool Completed);

public static class LevelRules
{
    /// Level n needs 10 + 5·(n−1) topics: 10, 15, 20, ...
    public static int TopicsForLevel(int level) => level < 1 ? 0 : 10 + 5 * (level - 1);

    /// Topics used up by levels 1..level.
    public static int TopicsThroughLevel(int level) => level < 1 ? 0 : 10 * level + 5 * level * (level - 1) / 2;

    /// totalTopics &lt; 0 means the subject is not split into topics yet (size unknown).
    public static LevelState Compute(int mastered, int passedLevel, int totalTopics)
    {
        var before = TopicsThroughLevel(passedLevel);
        var remaining = totalTopics < 0 ? int.MaxValue : Math.Max(0, totalTopics - before);
        // The last level of a small subject only needs the topics that are left.
        var needed = Math.Min(TopicsForLevel(passedLevel + 1), remaining);
        var inLevel = Math.Clamp(mastered - before, 0, needed);
        var completed = totalTopics > 0 && remaining == 0;
        var examReady = !completed && needed > 0 && inLevel >= needed;
        return new LevelState(passedLevel, mastered, inLevel, needed, examReady, completed);
    }
}
