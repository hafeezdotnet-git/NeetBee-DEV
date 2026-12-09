# NEET BEE: Member Dashboard redesign and Study Planner

## How it fits the existing solution

- **Project:** `Web\WebApplication` (ASP.NET Core MVC, .NET 11), the project `iTutor.sln` builds.
- **Data access:** plain ADO.NET (`Microsoft.Data.SqlClient`) stores and numbered SQL scripts in `Database\`, the same as `UserPlanService`, `SidebarLinkStore` and `RevisionLessonStore`. The solution has no EF Core, so this feature adds scripts `038` and `039` instead of EF migrations. It adds no new packages.
- **Auth:** the existing cookie sign-in. The member id is always read from `ClaimTypes.NameIdentifier`. Every planner query is limited to that member's active plan, and lookups by task id also check the member id. Changes need the anti-forgery token.
- **Chapters:** `dbo.SyllabusChapters` holds the NEET syllabus and is also filled from the existing `dbo.Questions.Topic` values. The Planner therefore links to the Question Bank and shows the question count for each chapter.
- **Integration:** each task links to the module that helps with it. Study tasks open Revision Notes, Practice tasks open the Question Bank for the subject, Mock tests open Practice Tests (`/Study/MockTests`), and Audio tasks open Audio Lessons.

## Install

1. Run the SQL scripts (in order):
   ```
   sqlcmd -S localhost -E -I -f 65001 -i Database\038_study_planner.sql
   sqlcmd -S localhost -E -i Database\039_sidebar_planner.sql
   ```
   `039` adds **Planner** (with the NEW badge) to the member menu and arranges it as Dashboard, Practice Tests, Question Bank, Audio Lessons, Planner, My Tests, Saved Items, Performance, Achievements, Subscription and Settings. No link is deleted or disabled. The other links move to a "Resources" group, and you can rename or reorder anything later in Admin > Manage User Links.
2. Apply the small edits to existing files (only if they were not applied for you):
   ```
   python tools\apply_planner_edits.py
   ```
   It edits `Program.cs` (dependency injection), `Views\Shared\_DashboardLayout.cshtml` (navy sidebar stylesheet and a Planner shortcut in the phone bottom bar) and `Services\SidebarLinkStore.cs` (Planner in the fallback menu). It is safe to run twice.
3. Build: `dotnet build iTutor.sln`, then run the WebApplication as usual.
4. Optional: `appsettings.json` → `"Planner": { "TimeZone": "Asia/Kolkata" }`. This is the default, and it decides what "today" means for members.

## Testing checklist

**Dashboard (`/Dashboard`)**
- [ ] The left sidebar is dark navy in both light and dark mode. Planner shows a NEW badge, and the active page is highlighted with the cyan-to-purple gradient.
- [ ] The hero banner reads "Crack NEET with NEET BEE". The stats, preparation ring, Physics/Chemistry/Biology bars, 4 quick-access tiles, Today's Plan and Quick Start all render.
- [ ] Without a plan, Today's Plan shows "Create my study plan". With a plan, ticking a task updates the completed and pending counts without reloading the page.
- [ ] Before `038` is run, the dashboard still loads (the planner summary is simply empty).

**Planner: My Plan (`/Planner`)**
- [ ] Create a plan with NEET 2027, the default target date, 6 h/day, Monday to Saturday and all chapters. The overview then appears with the countdown, stats, today's tasks and subject progress.
- [ ] Try invalid input (a past target date, no study days, no chapters). You should see a clear error and nothing should be saved.
- [ ] A very short timeframe (e.g. 2 weeks, 1 h/day, all chapters) creates the plan and shows a warning that some chapters did not fit.

**Study Schedule**
- [ ] The month view shows subject dots, mock and revision dots, a done/total count and hours per day. Rest days are shaded.
- [ ] Week view, previous/next and Today all work. Clicking a day lists its tasks.
- [ ] Add, edit (including changing the date, which shows "Moved from…") and delete a task.
- [ ] Mark some past tasks as not done, then use **Reschedule missed tasks** on My Plan. They move to the next study days that have room.

**Targets**
- [ ] The suggested target comes from the schedule. Saving your own target changes the chip to "Your target", and the actual-vs-target bars update as tasks are ticked.

**Progress**
- [ ] The 14-day and 8-week charts, subject progress, chapter table (with filters and a status dropdown) and activity log all work.
- [ ] Finishing every Study session of a chapter marks it Completed and shows a toast.
- [ ] The streak counts consecutive study days with at least one completed task. Rest days do not break it.
- [ ] The weekly report shows tiles, a day-by-day table, time by subject, highlights and pending tasks. Use previous/next week, and **Download / Print** prints only the report.

**Settings**
- [ ] Change daily hours, study days or chapters, then save. The pending schedule is rebuilt, and completed tasks and tasks you added are kept.
- [ ] Delete the plan (with confirmation). You return to the create form.

**Security**
- [ ] Sign in as member A and note a task id from the browser's network tab. Sign in as member B and call `POST /api/planner/tasks/{id}/complete`. The response is 404 and A's task is unchanged.
- [ ] A `POST`, `PUT` or `DELETE` without the `RequestVerificationToken` header is rejected (400).
- [ ] Signed out, `/Planner` redirects to the login page.

## API (all under `/api/planner`, signed-in member only)

| Method | Route | Purpose |
|---|---|---|
| GET | `overview` | Plan, today's tasks, stats, subject progress |
| GET | `chapters` | Chapter catalogue with Question Bank counts |
| POST | `plan` | Create a plan and generate the schedule |
| PUT | `plan/settings` | Update settings or chapters, optionally rebuilding |
| POST | `plan/regenerate` | Rebuild the pending schedule from today |
| DELETE | `plan` | Delete the plan |
| GET | `tasks?from=&to=` | Tasks in a range (max 62 days) |
| GET | `calendar?year=&month=` | Month summary per day |
| POST / PUT / DELETE | `tasks`, `tasks/{id}` | Add, edit or delete a task |
| POST | `tasks/{id}/complete` | Tick or untick a task |
| POST | `tasks/reschedule-overdue` | Move missed tasks forward |
| GET | `progress` | Stats, charts, chapters, activity |
| PUT | `chapters/{id}/status` | Set a chapter's status by hand |
| GET | `report/weekly?weekStart=` | Weekly progress report |
| GET / PUT | `targets` | Weekly targets |

Errors come back as `{ "error": "message" }`: 400 for input problems, 404 when the item is not the member's, 503 when the database is unreachable. All errors are logged through Serilog.
