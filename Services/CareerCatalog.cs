using System.Text.RegularExpressions;

namespace UniSphere.Api.Services;

public static class CareerCatalog
{
    public static readonly Dictionary<string, string> SkillRegexes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C#"] = @"\bc#|csharp|\.net\b",
        ["ASP.NET"] = @"asp\.?net",
        ["Java"] = @"\bjava\b(?!script)",
        ["Spring Boot"] = @"spring\s?boot",
        ["JavaScript"] = @"java\s?script|\bjs\b",
        ["TypeScript"] = @"type\s?script",
        ["React"] = @"\breact\b",
        ["Angular"] = @"angular",
        ["Vue.js"] = @"\bvue(\.js)?\b",
        ["Node.js"] = @"node\.?js|\bexpress\b",
        ["Python"] = @"\bpython\b",
        ["TensorFlow"] = @"tensorflow",
        ["PyTorch"] = @"py\s?torch",
        ["Machine Learning"] = @"machine\s?learning|\bml\b",
        ["Deep Learning"] = @"deep\s?learning",
        ["NLP"] = @"natural\s?language|\bnlp\b",
        ["Data Analysis"] = @"data\s?analysis|analytics|pandas",
        ["Statistics"] = @"statistic",
        ["SQL"] = @"\bsql\b(?!ite)|postgre|mysql|\bmariadb\b",
        ["PostgreSQL"] = @"postgre",
        ["NoSQL"] = @"@nosql\b|.mongo",
        ["Git"] = @"\bgit\b",
        ["Docker"] = @"docker",
        ["Kubernetes"] = @"kubernetes|\bk8s\b",
        ["AWS"] = @"\baws\b|amazon\s?web",
        ["Azure"] = @"azure",
        ["Linux"] = @"linux|unix",
        ["CI/CD"] = @"ci\s?/?\s?cd|jenkins|github\s?actions",
        ["Testing"] = @"unit\s?test|\bxunit\b|\bpytest\b|selenium|qa\b|testing",
        ["Flutter"] = @"flutter",
        ["Mobile Development"] = @"mobile|android|ios",
        ["HTML/CSS"] = @"\bhtml\b|css3?|tailwind",
        ["PHP"] = @"\bphp\b|laravel",
        ["Go"] = @"\bgo(lang)?\b|\bgolang\b",
        ["C/C++"] = @"\bc\+\+|\bclang\b",
        ["Communication"] = @"communication",
        ["Teamwork"] = @"team\s?work|collaborat|team\s?player",
        ["Problem Solving"] = @"problem\s?solving|problem\s?solver",
        ["Time Management"] = @"time\s?manag",
        ["Agile/Scrum"] = @"agile|scrum|kanban",
        ["Power BI / Tableau"] = @"power\s?bi|tableau",
        ["Excel"] = @"\bexcel\b",
    };

    public static readonly string[] Struggles = ["CV / ATS", "Technical Interviews", "Problem Solving", "System Design", "Missing Skills"];
    public static readonly string[] ExperienceLevels = ["Entry-level", "Mid", "Senior"];
    public static readonly string[] CalibrationWorkModes = ["Remote", "Hybrid", "Onsite"];

    /// <summary>Career Quest curriculum for a role: level titles and what each quiz covers.</summary>
    public static (string Title, string Topic)[] QuestLevels(string role)
    {
        var core = RoleSkills.TryGetValue(role, out var skills) ? string.Join(", ", skills.Take(3)) : $"the core tools of a {role}";
        return
        [
            ("Git & Clean Code", "version control workflows, code review and readable, maintainable code"),
            ("Core Stack", $"{core} as used by a {role}"),
            ("Databases & Data", "data modelling, queries, indexing and data integrity"),
            ("APIs & Architecture", "API design, system architecture, scalability and trade-offs"),
            ("Testing & DevOps", "automated testing, CI/CD, deployment and debugging in production"),
            ("Mock Interview Readiness", "mixed technical and behavioral (STAR) interview scenarios")
        ];
    }

    public static readonly Dictionary<string, string[]> RoleSkills = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Machine Learning Engineer"] = ["Python", "Machine Learning", "Deep Learning", "TensorFlow", "SQL", "Git", "Docker"],
        ["Data Scientist"] = ["Python", "Data Analysis", "Statistics", "SQL", "Machine Learning", "Power BI / Tableau", "Communication"],
        ["Data Analyst"] = ["SQL", "Excel", "Data Analysis", "Power BI / Tableau", "Python", "Communication"],
        ["Backend Developer"] = ["C#", "ASP.NET", "SQL", "Git", "Docker", "Testing", "Azure"],
        ["Full-Stack Developer"] = ["JavaScript", "React", "Node.js", "SQL", "Git", "HTML/CSS", "CI/CD"],
        ["Frontend Developer"] = ["JavaScript", "React", "TypeScript", "HTML/CSS", "Git"],
        ["Mobile Developer"] = ["Flutter", "Mobile Development", "Javascript", "Git"],
        ["DevOps Engineer"] = ["Docker", "Kubernetes", "AWS", "CI/CD", "Linux", "Git"],
        ["QA Engineer"] = ["Testing", "Git", "Agile/Scrum", "JavaScript"],
        ["Software Engineer"] = ["C#", "Java", "Python", "SQL", "Git", "Testing", "Agile/Scrum"],
        ["NLP Engineer"] = ["Python", "NLP", "Machine Learning", "Deep Learning", "Git"]
    };

    public static readonly Dictionary<string, string> RoleDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Machine Learning Engineer"] = "Builds and ships machine learning models that run in real products.",
        ["Data Scientist"] = "Finds answers in data and builds models that predict what happens next.",
        ["Data Analyst"] = "Turns raw data into reports and dashboards that help people decide.",
        ["Backend Developer"] = "Builds the servers, APIs and databases behind apps and websites.",
        ["Full-Stack Developer"] = "Builds complete web apps, from the page in the browser to the database.",
        ["Frontend Developer"] = "Builds the screens people see and click in a web app.",
        ["Mobile Developer"] = "Builds apps for Android and iPhone.",
        ["DevOps Engineer"] = "Keeps software building, shipping and running smoothly on servers and the cloud.",
        ["QA Engineer"] = "Tests software and finds bugs before users do.",
        ["Software Engineer"] = "Designs, writes and maintains software in a team.",
        ["NLP Engineer"] = "Builds software that reads, understands and writes human language.",
    };

    // Course titles rarely name tools, so common course subjects map to the skills they teach.
    private static readonly (string Pattern, string[] Skills)[] CourseSkillHints =
    [
        (@"database|\bdbms\b|data\s?management", ["SQL"]),
        (@"\bweb\b|internet\s?programming", ["HTML/CSS", "JavaScript"]),
        (@"data\s?(mining|science|analytics|visuali)|big\s?data", ["Data Analysis", "Python"]),
        (@"artificial\s?intelligence|\bai\b", ["Machine Learning", "Python"]),
        (@"neural|computer\s?vision", ["Deep Learning", "Python"]),
        (@"programming|algorithm|data\s?structure", ["Problem Solving"]),
        (@"operating\s?system", ["Linux"]),
        (@"cloud", ["AWS", "Azure"]),
        (@"software\s?(engineering|testing|quality)", ["Testing", "Agile/Scrum", "Git"]),
        (@"probability|statistic", ["Statistics"]),
        (@"network|distributed", ["Linux"]),
        (@"mobile|android", ["Mobile Development"]),
        (@"project|technical\s?writing|presentation", ["Communication", "Teamwork"]),
    ];

    public static List<string> CourseSkills(string title, string? description)
    {
        var text = $"{title} {description}";
        var skills = DetectSkills(text);
        foreach (var (pattern, hinted) in CourseSkillHints)
            if (Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase))
                skills.AddRange(hinted);
        return skills.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// Match for one role: a skill from a passed course counts fully, one being learned now counts half.
    public static int MatchPercent(IReadOnlyCollection<string> required, ICollection<string> have, ICollection<string> learning)
    {
        if (required.Count == 0) return 0;
        var score = required.Sum(r => have.Contains(r) ? 1.0 : learning.Contains(r) ? 0.5 : 0);
        return (int)Math.Round(100 * score / required.Count, MidpointRounding.AwayFromZero);
    }

    public static readonly string[] DefaultSkills =["Communication", "Teamwork", "Problem Solving", "Time Management"];

    public static readonly Dictionary<string, string[]> InterviewQuestions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Technical"] =
        [
            "Walk me through a project you built end to end and the part you are proudest of.",
            "How do you test your code, and what do you do when a test fails in production?",
            "Describe a bug that took you a long time to fix. What made it hard and what did you learn?",
            "How do you decide between building something yourself and using a library or service?",
            "A requirement changed in the middle of your project. How did you adapt?"
        ],
        ["Behavioral"] =
        [
            "Tell me about a time you disagreed with a teammate. How did you resolve it?",
            "Describe a deadline you nearly missed and what you changed to recover.",
            "Give an example of feedback you received that improved your work.",
            "Tell me about a time you had to learn a new tool quickly to deliver a task.",
            "What achievement are you most proud of since graduating, and why?"
        ],
        ["Role specific"] =
        [
            "Which technologies are you strongest in, and demonstrate it with a short example.",
            "Why do you want to work as {role}, and what do you already know about us?",
            "Where do you want to be professionally in three years?",
            "What would your first 90 days in {role} look like?"
        ]
    };

    public static List<string> DetectSkills(string? text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var (name, pattern) in SkillRegexes)
        {
            if (Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase))
                result.Add(name);
        }
        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    public static bool MatchesSkill(string canonicalSkill, string candidate) =>
        SkillRegexes.TryGetValue(canonicalSkill, out var pattern)
            ? Regex.IsMatch(candidate, pattern, RegexOptions.IgnoreCase)
            : string.Equals(canonicalSkill, candidate, StringComparison.OrdinalIgnoreCase);
}
