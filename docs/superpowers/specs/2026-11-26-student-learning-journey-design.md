# Student learning journey — design

Approved by the project owner on 2026-11-26.

## Intent

UniSphere makes studying easier and shows the student the way. The problem it solves: students lack
sources, the sources are hard, or they cannot follow their lecturer. The student is the first user;
doctors and graduates come later. The doctor's role here is only to provide the reference material
the AI explains from and grades against.

Goals: a personal path per subject, simplified explanations, a game-like sense of progress, and a
plan that gives hard subjects more time. Non-goals for now: doctor exams and grading, campus pages,
research hub for students. Anti-goal: an AI that guesses — every decision about time and difficulty
is a fixed, explainable rule.

## 1. Onboarding (first visit)

- Name, year and university come from the account.
- The student picks their current subjects from their university catalog (stored as current
  enrollments).
- The student enters last year's subjects with a letter grade each (stored as enrollments in the
  "Previous" semester with that grade).
- The student writes, in their own words, why they joined and what problems they face. The AI reads
  this once and maps it to fixed tags: `memorization`, `focus`, `slow_understanding`, `calculations`.
  The student sees the tags and can switch them on or off. After that only the tags are used.

## 2. Difficulty per subject for this student (deterministic)

`D = 40·G + 30·M + 15·C + 15·F`, clamped to 0..100.

- `G` (grade gap) = `(4 − avg) / 4`, where `avg` is the average grade points of this subject's
  prerequisites the student entered; if none, the average of all their previous grades; if none,
  `G = 0.5`.
- `M` (subject kind vs weakness): the subject kind comes from fixed title keywords —
  `Calculation` (math, calculus, physics, statistics, algorithms, circuits, electronics, signals…),
  `Theory` (ethics, english, humanities, management, law, history, writing…), otherwise `Mixed`.
  `M = 1` for Theory + memorization or Calculation + calculations; `0.5` for Mixed with either tag;
  `0` otherwise.
- `C` = `min(credits, 6) / 6`.
- `F` = 1 when `slow_understanding` is on, else 0.

Daily time (default 3 hours) is split across subjects in proportion to `D`, at least 15 minutes each.

## 3. Subjects as games with levels

- Each lecture is split by the AI into its topics once; the split is stored. With the `focus` tag a
  topic is split into shorter parts.
- Every subject starts at level 0. Level `n` needs `10 + 5·(n−1)` mastered topics, then a level exam
  on that level's topics.
- One point per mastered topic. The subject page shows the topic map, current level and points.

## 4. One topic, start to finish

1. Simplified explanation in the student's style: `memorization` → only the key points plus memory
   aids; `slow_understanding` → more examples; `calculations` → worked step-by-step problems, then
   practice from easy to hard. Explanations are cached per topic and style.
2. A YouTube button. Temporary: opens a YouTube search for the topic. With a YouTube API key later:
   videos embedded in the app.
3. Topic quiz: multiple choice, true/false, definitions and essay. The AI grades definitions and
   essays against the doctor's material as the reference.
4. 100% → the topic is mastered and earns its point. Below 100% → the missed points are re-explained
   more simply, then a new quiz with new questions, until 100%.
5. Level exam: same rule; on failure only the failed topics are re-explained.

## 5. Home

Today's tasks are topics chosen by the difficulty split, plus reviews, plus points and level per
subject. This grows out of the existing Today card.

## 6. Clean-up

Removed from the student menu: My Exams, Campus, Research Hub. Kept: Career (the student will need
it as a graduate). Performance is simplified later.

## Build order

1. Onboarding and profile.
2. Topics, levels and the subject page.
3. The topic loop: explanation, video, 100% quiz, re-explain.
4. Difficulty algorithm and the daily plan.
5. Clean-up.

## Calls made by the builder (review these)

- Subjects and previous grades reuse the existing `Enrollments` table ("Current" / "Previous").
- Subject kind comes from title keywords, so it is fixed and explainable.
- Default daily study time is 3 hours until the student can set it.
- Students may upload their own files for subjects that have no material (later step).
