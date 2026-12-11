# Student learning journey Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the student side of UniSphere into a personal study path: onboarding profile, subjects split into topics with levels, a 100% topic quiz loop, and a deterministic daily plan.

**Architecture:** Blazor Server pages call ASP.NET controllers under `api/student/...`; services hold the rules; EF Core on SQLite with new tables created by `DbSchemaUpgrade` (`CREATE TABLE IF NOT EXISTS`, `AddColumnIfMissing`). AI is used only through `IAiCompletionService` for text work (tagging problems, splitting lectures, explanations, questions, grading); every time/difficulty decision is a pure function with unit tests.

**Tech Stack:** .NET 10, Blazor Server, EF Core SQLite, xUnit with `ApiFactory`.

**Spec:** `docs/superpowers/specs/2026-11-26-student-learning-journey-design.md`

## Global Constraints

- Tags are exactly `memorization`, `focus`, `slow_understanding`, `calculations`.
- `D = 40·G + 30·M + 15·C + 15·F`, clamped 0..100; default daily time 3 hours, minimum 15 minutes per subject.
- Level `n` needs `10 + 5·(n−1)` mastered topics, then a level exam.
- A topic or level exam passes only at 100%.
- Subjects = enrollments with Semester `Current`; last year's grades = enrollments with Semester `Previous`.
- Student-only endpoints use `[Authorize(Roles = "Student")]` and only touch the caller's own rows and courses of their university.

## Review Focus

- Onboarding saved twice: no duplicate enrollments; graded current courses are never deleted.
- AI unavailable during onboarding: tags fall back to keyword matching, onboarding still completes.
- A subject with no lecture text: subject page says so instead of failing.
- A course from another university in the onboarding request: ignored.
- Quiz answers posted for a topic of another student's course: rejected.

---

### Task 1: Onboarding and profile (this step)

**Files:**
- Create: `Models/StudentProfile.cs`, `Services/StudentProfileService.cs`, `Controllers/StudentProfileController.cs`, `Pages/Student/Onboarding.razor`, `tests/UniSphere.Api.Tests/StudentProfileTests.cs`
- Modify: `Data/AppDbContext.cs` (DbSet), `Data/DbSchemaUpgrade.cs` (table), `Dtos/Dtos.cs`, `Program.cs` (DI), `Pages/Dashboard.razor` (send students without a profile to onboarding)

**Interfaces:**
- Produces: `StudentProfileService.MatchTags(string text) -> IReadOnlyList<string>` (keyword fallback, pure);
  `GET /api/student/profile -> StudentProfileDto`; `POST /api/student/profile/tags {text} -> string[]`;
  `PUT /api/student/profile SaveStudentProfileRequest -> StudentProfileDto`;
  `StudentProfile { UserId, Goals, Problems, Tags (comma list), CompletedAtUtc }`.

- [ ] Test `MatchTags("I can't memorize and I lose focus fast")` returns `memorization`, `focus`.
- [ ] Test PUT with two current courses and one previous grade, then GET: profile completed, both courses current, grade stored as `Previous`; PUT again with one course: the ungraded dropped course is removed, a graded one is kept, no duplicates.
- [ ] Test a course id from another university is ignored and an invalid grade letter is rejected with 400.
- [ ] Implement, run all tests, check the page in the browser.

### Task 2: Topics, levels and the subject page
Lecture split into topics once by AI (`CourseTopic { Id, CourseId, MaterialId, OrderIndex, Title, Content }`), `TopicProgress { UserId, TopicId, MasteredAtUtc }`, pure `LevelRules.TopicsForLevel(n) = 10 + 5(n−1)` and `LevelRules.Progress(masteredCount) -> (Level, InLevel, Needed)`; page `/student/subjects/{courseId}`.

### Task 3: Topic loop
Explanation by style (cached `TopicExplanation { TopicId, Style, Content }`), YouTube search button, mixed quiz, AI grading of written answers against the topic text, 100% rule, re-explain missed points; level exam with the same rule.

### Task 4: Difficulty and daily plan
Pure `DifficultyRules.Score(...)` with the spec formula and title-keyword subject kind; Today card picks the next topics per subject by `D`.

### Task 5: Clean-up
Remove My Exams, Campus and Research Hub from the student menu; keep Career.
