namespace UniSphere.Api.Services;

public sealed record LearningResource(string Title, string Url, string Kind);

/// <summary>
/// Free places to learn each skill: the official documentation or a well-known free course, a roadmap.sh path where one
/// exists, and a YouTube search for full-length video courses (a search, so the links never go stale).
/// </summary>
public static class SkillResources
{
    private static readonly Dictionary<string, (string Docs, string DocsTitle, string? Roadmap)> Catalog = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C#"] = ("https://learn.microsoft.com/dotnet/csharp/", "C# documentation (Microsoft Learn)", "https://roadmap.sh/aspnet-core"),
        ["ASP.NET"] = ("https://learn.microsoft.com/aspnet/core/", "ASP.NET Core documentation (Microsoft Learn)", "https://roadmap.sh/aspnet-core"),
        ["Java"] = ("https://dev.java/learn/", "Learn Java (dev.java)", "https://roadmap.sh/java"),
        ["Spring Boot"] = ("https://spring.io/guides/", "Spring guides", "https://roadmap.sh/spring-boot"),
        ["Python"] = ("https://docs.python.org/3/tutorial/", "The Python tutorial", "https://roadmap.sh/python"),
        ["JavaScript"] = ("https://developer.mozilla.org/docs/Web/JavaScript/Guide", "JavaScript guide (MDN)", "https://roadmap.sh/javascript"),
        ["TypeScript"] = ("https://www.typescriptlang.org/docs/handbook/intro.html", "TypeScript handbook", "https://roadmap.sh/typescript"),
        ["React"] = ("https://react.dev/learn", "Learn React (react.dev)", "https://roadmap.sh/react"),
        ["Angular"] = ("https://angular.dev/tutorials", "Angular tutorials", "https://roadmap.sh/angular"),
        ["Vue.js"] = ("https://vuejs.org/guide/introduction.html", "Vue.js guide", "https://roadmap.sh/vue"),
        ["Node.js"] = ("https://nodejs.org/learn", "Learn Node.js", "https://roadmap.sh/nodejs"),
        ["HTML/CSS"] = ("https://developer.mozilla.org/docs/Learn_web_development", "Learn web development (MDN)", "https://roadmap.sh/frontend"),
        ["SQL"] = ("https://www.w3schools.com/sql/", "SQL tutorial (W3Schools)", "https://roadmap.sh/sql"),
        ["PostgreSQL"] = ("https://www.postgresql.org/docs/current/tutorial.html", "PostgreSQL tutorial", "https://roadmap.sh/postgresql-dba"),
        ["NoSQL"] = ("https://learn.mongodb.com/", "MongoDB University (free)", "https://roadmap.sh/mongodb"),
        ["Git"] = ("https://git-scm.com/book/en/v2", "Pro Git book", "https://roadmap.sh/git-github"),
        ["Docker"] = ("https://docs.docker.com/get-started/", "Docker getting started", "https://roadmap.sh/docker"),
        ["Kubernetes"] = ("https://kubernetes.io/docs/tutorials/kubernetes-basics/", "Kubernetes basics", "https://roadmap.sh/kubernetes"),
        ["Linux"] = ("https://labex.io/linuxjourney", "Linux Journey", "https://roadmap.sh/linux"),
        ["AWS"] = ("https://skillbuilder.aws/", "AWS Skill Builder (free courses)", "https://roadmap.sh/aws"),
        ["Azure"] = ("https://learn.microsoft.com/training/azure/", "Azure training (Microsoft Learn)", null),
        ["CI/CD"] = ("https://docs.github.com/actions", "GitHub Actions documentation", "https://roadmap.sh/devops"),
        ["Testing"] = ("https://martinfowler.com/articles/practical-test-pyramid.html", "The practical test pyramid", "https://roadmap.sh/qa"),
        ["Machine Learning"] = ("https://developers.google.com/machine-learning/crash-course", "Machine Learning Crash Course (Google)", "https://roadmap.sh/machine-learning"),
        ["Deep Learning"] = ("https://d2l.ai/", "Dive into Deep Learning (free book)", "https://roadmap.sh/machine-learning"),
        ["TensorFlow"] = ("https://www.tensorflow.org/tutorials", "TensorFlow tutorials", null),
        ["PyTorch"] = ("https://pytorch.org/tutorials/", "PyTorch tutorials", null),
        ["NLP"] = ("https://huggingface.co/learn/llm-course", "Hugging Face LLM and NLP course", null),
        ["Data Analysis"] = ("https://pandas.pydata.org/docs/getting_started/", "pandas getting started", "https://roadmap.sh/data-analyst"),
        ["Statistics"] = ("https://www.khanacademy.org/math/statistics-probability", "Statistics and probability (Khan Academy)", null),
        ["Power BI / Tableau"] = ("https://learn.microsoft.com/training/powerplatform/power-bi", "Power BI training (Microsoft Learn)", "https://roadmap.sh/data-analyst"),
        ["Excel"] = ("https://support.microsoft.com/excel", "Excel help and learning (Microsoft)", null),
        ["Go"] = ("https://go.dev/tour/", "A Tour of Go", "https://roadmap.sh/golang"),
        ["PHP"] = ("https://www.php.net/manual/en/getting-started.php", "PHP getting started", "https://roadmap.sh/php"),
        ["C/C++"] = ("https://www.learncpp.com/", "LearnCpp.com", "https://roadmap.sh/cpp"),
        ["Flutter"] = ("https://docs.flutter.dev/get-started/codelab", "Flutter first app codelab", "https://roadmap.sh/flutter"),
        ["Mobile Development"] = ("https://developer.android.com/courses", "Android developer courses", "https://roadmap.sh/android"),
        ["Agile/Scrum"] = ("https://scrumguides.org/", "The Scrum Guide", null),
        ["Problem Solving"] = ("https://neetcode.io/roadmap", "NeetCode practice roadmap", "https://roadmap.sh/datastructures-and-algorithms"),
    };

    public static IReadOnlyList<LearningResource> For(string skill)
    {
        var videos = new LearningResource($"{skill} video courses on YouTube",
            "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString($"{skill} full course for beginners"), "Video");
        if (!Catalog.TryGetValue(skill, out var c))
            return [videos, new($"{skill} articles on freeCodeCamp", "https://www.freecodecamp.org/news/search/?query=" + Uri.EscapeDataString(skill), "Article")];
        List<LearningResource> list = [videos, new(c.DocsTitle, c.Docs, "Docs")];
        if (c.Roadmap is not null) list.Add(new($"{skill} roadmap (roadmap.sh)", c.Roadmap, "Roadmap"));
        return list;
    }
}
