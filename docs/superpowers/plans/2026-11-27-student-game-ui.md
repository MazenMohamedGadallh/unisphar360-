# Student Game Interface (B2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give students their own game-screen ("B2") shell and pages, in dark and light, without changing any behavior or API.

**Architecture:** `MainLayout` keeps all behavior and, for the Student role, renders a new `StudentShell` (sidebar plus HUD top bar). A student-only stylesheet scoped under `.student-shell` restyles every student page. Small shared components (`XpBar`, `LevelBadge`, `MissionPath`, `LevelUp`) carry the game parts, and a scoped `StudentProgress` notifier lets quiz pages refresh the HUD.

**Tech Stack:** .NET 10 Blazor Server, plain CSS with custom properties, xUnit.

**Spec:** `docs/superpowers/specs/2026-11-27-student-game-ui-design.md`

## Global Constraints

- Student only: no visual change for Doctor, Graduate or Admin. Every new rule sits under `.student-shell`.
- No new packages. No API, DTO or data changes. All 293 existing tests keep passing.
- UI text in English. "XP" replaces "point(s)" in student UI, one XP per mastered topic.
- Not childish: no emoji, no cartoon buttons, no pink. Take Duolingo's feeling only, never its look.
- Dark and light both supported through the existing `[data-theme="dark"]` switch (`ThemeService`).
- Reduced motion: every animation sits inside `@media (prefers-reduced-motion: no-preference)`.
- Phone width: no horizontal page scroll; the sidebar slides in as today.
- Commit only when the user asks (project rule); the plan has no commit steps.

## Review Focus

1. A subject with no topics yet (not split): the map, XP bar and badge must render "LV 1" with an empty bar, not crash or divide by zero. Owned by Task 1 (`Segments` with `Needed = 0`).
2. A completed subject: the badge shows "MAX" and the bar is full, with no exam button. Owned by Task 1.
3. Doctor, graduate and admin pages look exactly as before. Checked in Task 7, step 4.
4. A student with zero subjects: the HUD shows 0 XP and a 0 streak, not an error. Owned by Task 1 (`TotalXp` of empty).
5. The HUD XP number after a passed quiz matches the subjects list without a page reload. Checked in Task 5, step 4.

---

### Task 1: Game numbers (pure helpers)

**Files:**
- Create: `Services/StudentGame.cs`
- Test: `tests/UniSphere.Api.Tests/StudentGameTests.cs`

**Interfaces:**
- Produces:
  - `static class StudentGame` with:
    - `string LevelLabel(LevelStateDto s)`: "LV {Level+1}", or "MAX" when `Completed`.
    - `int UnlockedLevel(LevelStateDto afterPass)`: `afterPass.Level + 1`, the level named on "LEVEL n UNLOCKED".
    - `IReadOnlyList<bool> Segments(LevelStateDto s)`: `Needed` items, the first `InLevel` true. When `Completed`, a single true item. When `Needed <= 0`, an empty list.
    - `int TotalXp(IEnumerable<SubjectSummaryDto> subjects)`: the sum of `Level.Points`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void LevelLabel_ShowsTheLevelBeingWorkedOn()
{
    Assert.Equal("LV 1", StudentGame.LevelLabel(new LevelStateDto(0, 0, 0, 10, false, false)));
    Assert.Equal("LV 2", StudentGame.LevelLabel(new LevelStateDto(1, 12, 2, 15, false, false)));
    Assert.Equal("MAX", StudentGame.LevelLabel(new LevelStateDto(2, 25, 0, 0, false, true)));
    Assert.Equal(2, StudentGame.UnlockedLevel(new LevelStateDto(1, 10, 0, 15, false, false)));
}
[Fact] public void Segments_OnePerTopicOfTheLevel()
{
    var s = StudentGame.Segments(new LevelStateDto(0, 4, 4, 10, false, false));
    Assert.Equal(10, s.Count); Assert.Equal(4, s.Count(x => x));
    Assert.Empty(StudentGame.Segments(new LevelStateDto(0, 0, 0, 0, false, false)));
    Assert.Equal(new[] { true }, StudentGame.Segments(new LevelStateDto(2, 25, 0, 0, false, true)));
}
[Fact] public void TotalXp_SumsPointsOfAllSubjects()
{
    Assert.Equal(0, StudentGame.TotalXp(Array.Empty<SubjectSummaryDto>()));
    Assert.Equal(7, StudentGame.TotalXp(new[] {
        new SubjectSummaryDto(1, "A", "A", new LevelStateDto(0, 3, 3, 10, false, false)),
        new SubjectSummaryDto(2, "B", "B", new LevelStateDto(0, 4, 4, 10, false, false)) }));
}
```

- [ ] **Step 2: Run them to see them fail.** Run: `dotnet test tests/UniSphere.Api.Tests --filter StudentGameTests`. Expected: build error, `StudentGame` is not defined.
- [ ] **Step 3: Implement `StudentGame` in `Services/StudentGame.cs`** (namespace `UniSphere.Api.Services`).
- [ ] **Step 4: Run them again.** Same command. Expected: 3 passed.

### Task 2: Student stylesheet (B2 tokens, dark and light)

**Files:**
- Create: `wwwroot/css/student.css`
- Modify: `App.razor:13-14` to add the fonts and load `student.css` after `theme.css`, with the same `?v={Version(...)}` pattern.

**Interfaces:**
- Produces: these CSS variables on `.student-shell`, redefined under `[data-theme="dark"] .student-shell`:
  - `--g-bg`, `--g-surface`, `--g-surface-2`, `--g-line`, `--g-text`, `--g-muted`
  - `--g-accent` (cyan), `--g-now` (orange), `--g-locked`
  - `--g-cut` (corner size)
- Produces these classes:
  - `.g-cut` / `.g-cut-sm`: clipped corners.
  - `.g-btn` (accent mission button, parallelogram), `.g-btn-ghost`.
  - `.g-badge`: the level badge shape.
  - `.g-seg`: segmented bar; children `span`, with `span.on`.
  - `.g-hex` with `.done` / `.now` / `.lock`.
  - `.g-label`: small muted caption.
- Under `.student-shell` it also restyles the shared classes student pages use: `.card`, `.card-header`, `.btn*`, `.form-input`, `.form-select`, `.alert*`, `.status-badge`, `.recommendation-item`, `.mcq-option`, tables, `.page-header`, `.loading`, `.empty-state`.

- [ ] **Step 1: Write `student.css`.**
  - Dark values come from the approved mockup: background `#070b14`, surface `#0d1424`, surface-2 `#111c33`, line `#1d2b47`, text `#e6f1ff`, muted `#8aa0c6`, accent `#38e1ff`, now `#ff9a3c`, locked `#4c6390`.
  - Light is the same hues on light surfaces. The accent darkens to keep AA contrast on white (around `#0a8fb0`), and now becomes around `#d9700f`.
  - Fonts: "Chakra Petch" (600/700) for headings, badges and buttons, and "Barlow" (400/500/600) for text.
  - The cut corner is `clip-path: polygon(...)` with `--g-cut: 14px`.
  - Keyboard focus: a visible 2px accent outline. `clip-path` clips outlines, so use an outer ring with `outline-offset` on a wrapper, or a `box-shadow` inset.
- [ ] **Step 2: Load it.** Run `dotnet build`. Expected: Build succeeded. The CSS has no effect yet, because nothing has the `.student-shell` class.

### Task 3: Student shell with HUD

**Files:**
- Create:
  - `Components/StudentShell.razor`
  - `Services/StudentProgress.cs`
- Modify:
  - `Components/MainLayout.razor`: the authorized shell (lines 14-210) and the restoring shell (lines 211-283) render `StudentShell` when `_userRole == "Student"`.
  - `Program.cs`: register `builder.Services.AddScoped<StudentProgress>();`

**Interfaces:**
- Produces:
  - `StudentProgress` (scoped) with `event Action? Changed` and `void Notify()`.
  - `StudentShell` parameters:
    - `RenderFragment ChildContent` (the page body)
    - `RenderFragment TopBarTools`: MainLayout's existing search, theme toggle, notifications and avatar markup, passed in unchanged.
    - `bool SidebarOpen`, `EventCallback<bool> SidebarOpenChanged`
    - `EventCallback OnLogout`
- Consumes:
  - `GET /api/student/today` → `TodayPlanDto.StreakDays`
  - `GET /api/student/subjects` → `List<SubjectSummaryDto>`, summed with `StudentGame.TotalXp`

- [ ] **Step 0: Take screenshots** of the doctor and admin home pages before changing `MainLayout`, for Task 7.
- [ ] **Step 1: Write `StudentProgress`** and register it.
- [ ] **Step 2: Write `StudentShell`.**
  - The root is `<div class="student-shell app-container">`.
  - Sidebar: logo, `<RoleNavMenu Role="Student" />`, Quick Links (Profile, Notifications, Settings, Help, Log out, as in MainLayout).
  - Top bar: menu toggle, a HUD with the streak ("{n}-day streak") and "{xp} XP", then `TopBarTools`.
  - It loads both numbers in `OnInitializedAsync`, subscribes to `StudentProgress.Changed` to reload them, and unsubscribes in `Dispose`.
  - If a call fails, it shows 0 and doesn't throw.
- [ ] **Step 3: In `MainLayout`, branch on `_userRole == "Student"`** in both shell copies.
  - Move the search, theme, notification and avatar markup into a `RenderFragment` field so both shells use one copy.
  - Other roles render exactly today's markup.
- [ ] **Step 4: Verify.** Run `dotnet build`. Then start the `api` preview and sign in as the demo student.
  - Expected: the B2 shell with the HUD, in both themes using the theme button.
  - A doctor account still sees the old shell.

### Task 4: Game parts on Home, My Subjects and the subject map

**Files:**
- Create:
  - `Components/XpBar.razor`
  - `Components/LevelBadge.razor`
  - `Components/MissionPath.razor`
- Delete: `Components/LevelBar.razor`, which is replaced by `XpBar`.
- Modify:
  - `Pages/Student/Subjects.razor:33`
  - `Pages/Student/Subject.razor` (the hero and the topic list; keep "From your doctor")
  - `Components/TodayCard.razor`
  - `wwwroot/css/student.css` for the component styles

**Interfaces:**
- Consumes: `StudentGame.LevelLabel`, `StudentGame.Segments`
- Produces:
  - `XpBar(LevelStateDto State, int Lit = -1)`: segments plus the caption "{InLevel} / {Needed} missions to the level exam". When `ExamReady`, the caption is "Level {Level+1} exam ready", and when `Completed` it is "Every topic mastered". `Lit` is the index of a segment that plays the light-up animation.
  - `LevelBadge(LevelStateDto State)`: the `.g-badge` text from `LevelLabel`.
  - `MissionPath(SubjectMapDto Map)`: per lecture, a `.g-label` title and the hexagons in winding positions (offsets cycle through a fixed pattern, such as −60, 20, 70, 20 px; on phone width they cap at ±25% of the width).
    - "next" topic: an orange hexagon with its title and "your next mission", linking to `/student/topics/{id}`.
    - mastered: links to the topic too.
    - locked: shows its number and has no link.
    - End of the path: the level exam tile, which links to `/student/subjects/{id}/exam` when `Level.ExamReady` and otherwise reads "LEVEL n EXAM · locked".

- [ ] **Step 1: Build the three components** with the classes from Task 2.
- [ ] **Step 2: Use them.**
  - Subjects: each card gets `LevelBadge` and `XpBar`.
  - Subject: the hero gets the title, `LevelBadge` and `XpBar`; the old `topic-path` list becomes `MissionPath`.
  - TodayCard, per subject row:
    - `LevelBadge`, `XpBar`, minutes, and "Next: {NextTopicTitle}".
    - The main button text is "START MISSION", "LEVEL EXAM" or "OPEN SUBJECT".
    - Copy says XP instead of points.
- [ ] **Step 3: Verify.** Run `dotnet test tests/UniSphere.Api.Tests`. Expected: 296 passed.
  - In the browser, as the student: the home, My Subjects, and `/student/subjects/212`, in both themes and at 375 px width.
  - Expected: no horizontal scroll, and the path, badge and bar match the mockup.

### Task 5: Topic, quiz, level exam and celebrations

**Files:**
- Create: `Components/LevelUp.razor`
- Modify:
  - `Components/QuizRunner.razor`
  - `Pages/Student/Topic.razor`
  - `Pages/Student/LevelExam.razor`
  - `wwwroot/css/student.css`

**Interfaces:**
- Consumes: `StudentProgress.Notify()`, `XpBar(State, Lit)`, `StudentGame.UnlockedLevel`
- Produces: `LevelUp(int Level, EventCallback OnClose)`, a full-screen overlay with "LEVEL {Level} UNLOCKED" and a "See new missions" button.

- [ ] **Step 1: Wire the quiz result.**
  - When `QuizRunner` gets `Passed == true`, it calls `StudentProgress.Notify()`.
  - `PassedText` default becomes "Mastered. +1 XP".
  - Topic page, on a pass:
    - Shows `XpBar State="_after.Level" Lit="_after.Level.InLevel - 1"`.
    - Shows a "+1 XP" element that rises and fades over about 1 s. With reduced motion it is static.
- [ ] **Step 2: Level exam pass.** On `Passed`, `LevelExam.razor` shows `LevelUp Level="StudentGame.UnlockedLevel(result.Level)"`. Closing it navigates to the subject map.
- [ ] **Step 3: Restyle the page bodies with the B2 classes.**
  - Topic: explanation card, parts, YouTube button.
  - Quiz: `.mcq-option`, textareas, right and missed states.
  - Exam intro.
  - Onboarding: the "Step 2 of 2" header, tag choices, course pickers.
- [ ] **Step 4: Verify in the browser** on a topic of course 212 as the student.
  - Pass the quiz (as in the earlier test runs). Expected: "+1 XP", one segment lights up, and the HUD XP grows by 1 without a reload.
  - Fail the quiz. Expected: the re-explanation shows in B2 style.
  - Then delete the test progress rows (TopicProgress and StudentQuizzes for UserId 1).

### Task 6: The other student pages

**Files:**
- Modify: `wwwroot/css/student.css`, plus page-specific selectors only where a page breaks.
- Pages to check: `/study-planner`, `/student/assistant`, `/analytics`, `/career-assistant`, `/profile`, `/settings`, `/notifications`, `/help`.

- [ ] **Step 1: Open each page as the student in both themes.** Fix:
  - unreadable contrast
  - leftover old colors (hard-coded values in `theme.css` and `app.legacy.css` beat the variables)
  - broken layout at 375 px

  Fix them with rules under `.student-shell` only.
- [ ] **Step 2: Verify.** Each page shows the same content as before, in B2 colors, type and corners, with no console errors.

### Task 7: Final checks

- [ ] **Step 1:** `dotnet test tests/UniSphere.Api.Tests`. Expected: 296 passed, 0 failed.
- [ ] **Step 2:** Turn on reduced motion (emulate `prefers-reduced-motion: reduce` in the browser). Expected: no animation, and results still visible.
- [ ] **Step 3:** Tab through Home and the subject map. Expected: a visible focus ring on every link and button.
- [ ] **Step 4:** Sign in as the demo doctor and as the admin. Expected: home and menus are identical to before (compare with screenshots taken before Task 3).
