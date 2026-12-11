namespace UniSphere.Api.Services;

public sealed record BankQuestion(string Text, string Category, string SourceTitle, string SourceUrl);

/// <summary>
/// Interview questions drawn from public career-advice pages, in our own wording, each linked to the page it comes
/// from so the graduate can read the advice there. Sources were checked to be online and to list these question types.
/// </summary>
public static class InterviewQuestionBank
{
    public const string Common = "common";
    public const string Competency = "competency";
    public const int SessionSize = 5;

    private const string IndeedTop = "https://www.indeed.com/career-advice/interviewing/top-interview-questions-and-answers";
    private const string IndeedBehavioral = "https://www.indeed.com/career-advice/interviewing/behavioral-interview-questions";
    private const string WorkingOptions = "https://workingoptions.org.uk/student-zone/step-by-step-guide-to-competency-based-interviews/";
    private const string Prospects = "https://www.prospects.ac.uk/careers-advice/interview-tips/competency-based-interviews";
    private const string NationalCareers = "https://nationalcareers.service.gov.uk/careers-advice/interview-advice/the-star-method";

    private static BankQuestion Q(string text, string category, string title, string url) => new(text, category, title, url);

    public static readonly IReadOnlyDictionary<string, BankQuestion[]> Banks = new Dictionary<string, BankQuestion[]>
    {
        [Common] =
        [
            Q("Tell me about yourself and how your studies prepared you for this role.", "Background", "Indeed: top interview questions", IndeedTop),
            Q("Why are you interested in this role?", "Motivation", "Indeed: top interview questions", IndeedTop),
            Q("Why do you want to work for our company?", "Motivation", "Indeed: top interview questions", IndeedTop),
            Q("What are your greatest strengths, and how have you used them?", "Strengths", "Indeed: top interview questions", IndeedTop),
            Q("What is a weakness you are working on, and what are you doing about it?", "Self-awareness", "Indeed: top interview questions", IndeedTop),
            Q("Where do you see yourself in five years?", "Career goals", "Indeed: top interview questions", IndeedTop),
            Q("Why should we hire you rather than another candidate?", "Value", "Indeed: top interview questions", IndeedTop),
            Q("What do you know about our company and what we do?", "Research", "Indeed: top interview questions", IndeedTop),
            Q("What motivates you to do your best work?", "Motivation", "Indeed: top interview questions", IndeedTop),
            Q("How do you handle feedback or criticism of your work?", "Self-awareness", "Indeed: top interview questions", IndeedTop),
            Q("Describe the kind of work environment where you do your best.", "Fit", "Indeed: top interview questions", IndeedTop),
            Q("What questions do you have for us?", "Closing", "Indeed: top interview questions", IndeedTop),
        ],
        [Competency] =
        [
            Q("Tell me about a time you had to do something you had never done before.", "Adaptability", "Working Options: competency-based interviews", WorkingOptions),
            Q("Describe the biggest change you have had to deal with and how you handled it.", "Adaptability", "Working Options: competency-based interviews", WorkingOptions),
            Q("What is something interesting about you that is not on your CV?", "Culture fit", "Working Options: competency-based interviews", WorkingOptions),
            Q("Tell me about a time you worked with someone who was difficult to work with.", "Collaboration", "Working Options: competency-based interviews", WorkingOptions),
            Q("Describe a time a team you were in worked really well, and your part in it.", "Collaboration", "Working Options: competency-based interviews", WorkingOptions),
            Q("Tell me about a time you were the first to act on a problem nobody else had picked up.", "Initiative", "Working Options: competency-based interviews", WorkingOptions),
            Q("Tell me about a time you missed a deadline. What happened and what did you do?", "Taking ownership", "Working Options: competency-based interviews", WorkingOptions),
            Q("Describe a decision you made that was unpopular with others.", "Handling pressure", "Working Options: competency-based interviews", WorkingOptions),
            Q("Tell me about a time you had to learn something unfamiliar very quickly.", "Handling pressure", "Working Options: competency-based interviews", WorkingOptions),
            Q("Give an example of a time you led a group to reach a goal.", "Leadership", "Prospects: competency-based interviews", Prospects),
            Q("Describe a situation where you had to resolve a disagreement.", "Conflict", "Prospects: competency-based interviews", Prospects),
            Q("Tell me about a time you went beyond what was expected of you.", "Commitment", "Prospects: competency-based interviews", Prospects),
            Q("Tell me about a time you solved a problem in a creative way.", "Problem solving", "National Careers Service: the STAR method", NationalCareers),
            Q("Tell me about a mistake you made and what you learned from it.", "Learning from mistakes", "Indeed: behavioral interview questions", IndeedBehavioral),
            Q("Describe how you prioritised when you had several deadlines at the same time.", "Time management", "Indeed: behavioral interview questions", IndeedBehavioral),
            Q("Tell me about a difficult decision you had to make with limited information.", "Decision making", "Indeed: behavioral interview questions", IndeedBehavioral),
        ],
    };

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Common] = "Common interview questions",
        [Competency] = "Competency questions (STAR)",
    };

    /// <summary>A random set from one bank, spread over its categories so a session is not five questions on one topic.</summary>
    public static IReadOnlyList<BankQuestion> Pick(string bank, int count = SessionSize, Random? random = null)
    {
        random ??= Random.Shared;
        if (!Banks.TryGetValue(bank, out var all)) throw new ArgumentException($"Unknown question bank: {bank}.");
        return [.. all.GroupBy(q => q.Category).OrderBy(_ => random.Next())
            .Select(g => g.OrderBy(_ => random.Next()).First())
            .Concat(all.OrderBy(_ => random.Next()))
            .DistinctBy(q => q.Text).Take(count)];
    }
}
