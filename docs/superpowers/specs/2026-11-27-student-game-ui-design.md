# Student interface: game screen (B2)

## Why

The student interface feels boring and looks bad. UniSphere is supposed to make studying feel easy and fun,
like a game. The product already has the game parts (subjects split into topics, points, levels,
level exams, a streak), but they look like a university admin dashboard: grey cards, tables, numbers in text.
The redesign makes those game parts visible and felt.

## Decided with the user

- **Feeling:** studying is easy and fun, like a game. Reference for the feeling: Duolingo (colorful,
  simple, levels). Take the feeling only, never its look (no owl, no Duolingo green, no copied art).
- **Style: "B2, game screen".** Not childish: no emoji, no cartoon buttons, no pink neon.
  - Near-black navy surfaces, cyan as the main accent, orange for "now" and the streak.
  - Cut corners (clipped polygon corners) on cards, buttons and badges, like a PC game screen.
  - XP bar split into one segment per topic of the current level.
  - A level badge ("LV 1") on each subject.
  - Main call to action reads as a mission ("START MISSION").
- **Light mode stays.** B2 gets a dark and a light version; the theme switch stays for students.
  Light keeps the same shapes, segments and badges on light surfaces.
- **Student only.** Doctor, graduate and admin keep today's look, untouched.
- **All student pages, at two levels.**
  - Game pages get the game parts: Home, My Subjects, the subject map, topic + quiz, level exam,
    About you (onboarding).
  - Other student pages (Study Plan, AI Assistant, Performance, Career, Profile, Settings,
    Notifications, Help) get the B2 colors, type and corners only; what they do does not change.
- **Subject map: winding path.** Topics are hexagons on a path going down, grouped under their
  lecture's title. Mastered = cyan with a check, next = orange with a glow and its title beside it
  ("your next mission"), locked = dim with its number. The level exam sits at the end of the path.
  Header: subject name, LV badge, segmented XP bar, "4 / 10 missions to the level exam".
- **Celebrations, small and big.**
  - Small, on mastering a topic (quiz at 100%): one segment of the XP bar lights up and "+1 XP"
    rises, about one second.
  - Big, on passing a level exam: a full "LEVEL n UNLOCKED" screen, then the new topics open.
  - With the device's reduced-motion setting on, show the result with no motion.
- **Separate student shell.** Students get their own sidebar and top bar (approach 2 below), not a
  restyle of the shared ones.

## Approaches considered

1. Student style layer on top of the shared layout: a student-only stylesheet in dark and light,
   plus small shared parts. Least code, but the shell can only be restyled, not reshaped.
2. **Chosen: a separate student shell.** Students get their own sidebar and top bar markup, so the
   frame itself can look and work like a game screen. Cost: two shells to keep in step.
3. Rewrite the student pages from scratch. Most freedom, most work and risk; rejected because the
   pages already work and only their look is the problem.

## How it fits the code today

- `Components/MainLayout.razor` (≈860 lines) holds the shell for every role: sidebar with
  `RoleNavMenu`, Quick Links, top bar with search, theme toggle (`ThemeService`), notifications,
  avatar menu and the logout modal.
- Colors and type live in `wwwroot/css/theme.css` as CSS variables with a `[data-theme="dark"]`
  block; `app.legacy.css` still carries base layout rules.
- Student pages: `Pages/Dashboard.razor` (with `Components/TodayCard.razor`), `Pages/Student/*`
  (Subjects, Subject, Topic, LevelExam, Onboarding), `Components/QuizRunner.razor`,
  `Components/LevelBar.razor`, and the other student pages listed above.

## The student shell (builder's design, check these)

- `MainLayout` keeps all behavior (session, search, theme, notifications, logout) and, for the
  Student role, renders a new `StudentShell` component instead of today's sidebar and top bar.
  Behavior is passed in, not copied, so search, theme and logout keep one implementation.
- Sidebar: the student menu (Home, My Subjects, Study Plan, AI Assistant, Performance, Career) in
  B2 style, plus the existing Quick Links.
- Top bar works as a game HUD: streak and total XP always visible, next to search, theme,
  notifications and the avatar menu.
  - Streak: `StreakDays` from `GET /api/student/today`.
  - Total XP: the sum of `Level.Points` over all current subjects from `GET /api/student/subjects`
    (not from Today, which only lists the subjects picked for the day). Previous terms are left out.
  - The top bar updates right after a topic is mastered or a level is passed: the quiz pages tell
    the shell through a small scoped notifier service, and the shell fetches again. No API change.
- Naming: "XP" everywhere in the student UI, one XP per mastered topic; texts that say "point"
  (for example "You earned a point") become XP.
- Level numbers: the badge shows the level being worked on, `Level + 1` (a new student sees
  "LV 1"), matching "Take the Level n exam". On a pass, the big screen names the level that just
  opened ("LEVEL 2 UNLOCKED" after passing the level 1 exam). A completed subject shows "MAX".
- Phone width: same sidebar behavior as today (slides in); no new bottom tab bar.
- `MainLayout` also draws a copy of the shell while the session is being restored, before the role
  is known. Use the student shell there when the cached role is Student; a brief flash of the old
  shell otherwise is accepted.
- Every student element is scoped under a student class on the shell root, so no rule can leak to
  doctor, graduate or admin pages.

## New shared parts

- `XpBar`: segmented bar, one segment per topic of the current level, from `LevelStateDto`
  (`InLevel` of `Needed`); replaces `LevelBar`. Can light up one segment with the small celebration.
- `LevelBadge`: "LV n" cut-corner badge.
- `MissionPath`: the winding hexagon path for the subject map, from `SubjectMapDto`.
- `LevelUp`: the big "LEVEL n UNLOCKED" screen, shown by the level exam page on a pass.

## Constraints

- Blazor Server only; no React (`frontend/`) work. No new packages or dependencies.
- Behavior, API and data do not change; this is look and layout only. All 293 tests must still pass.
- Accessibility: readable contrast in both themes, visible keyboard focus, reduced motion respected,
  works at phone width without horizontal scrolling.
- UI text stays in English, as today.

## Non-goals

- Doctor, graduate and admin interfaces.
- New features, pages or data (the game logic already exists).
- Sounds.

## Anti-goals

- Childish: emoji, cartoon "GO" buttons, candy colors.
- Copying Duolingo's look.
- A pretty interface that breaks something that works today.

## Left to the builder

- Exact color values for dark and light, and the fonts (one display face for headings, one readable
  text face), within the B2 direction above.
- Exact motion timing and easing.
- How the other student pages map onto B2 (cards, tables, forms) without changing what they show.
