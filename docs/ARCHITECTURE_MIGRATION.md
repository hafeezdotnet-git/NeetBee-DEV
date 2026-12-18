# NEET BEE: three-tier / microservices migration plan

Based on commit `19143f7`.

| Step | Status (17 Dec 2026) |
|---|---|
| 1. Safety-net tests | Written |
| 2. Mode switch | Written and connected to the web app |
| 6. Services hosted in the web app | Written, done ahead of steps 3 to 5 so that one app can be deployed |
| 3, 4, 5, 7, 8, 9 | Not started |

**None of this has been built or tested yet.** Run the tests in section 6 before deploying.

## Three-tier mode today

With `Y`, the web app runs the authentication, tutorial, notification and payment logic in its own process and answers
`/api/auth`, `/api/tutorial` and `/api/payments` itself. Only the web app and the database are deployed.

How it is put together:

| Layer | Where |
|---|---|
| Presentation | `Web/WebApplication` (pages), API controllers in the service folders |
| Business | `IAuthService`, `IPaymentService`, `IVoiceQuestionService`, `INotificationService`, planner service |
| Data access | `AppDbContext`, `PaymentDbContext`, stores and `PlannerRepository` |

`Modules/iTutor.Modules.*` compile the service folders as libraries. The standalone services and the web app use the same
libraries, so no logic is duplicated. `Web/WebApplication/Architecture` chooses the wiring.

Still to separate: each module is one project, so Business and Data are folders rather than projects, and the web app's own
SQL stores (offers, feedback, messages and others) are still in the web project. Steps 4 and 5 move them.
`N` logs a warning and uses the existing architecture until step 7 is complete.

Settings the web app needs in three-tier mode (environment variables): `Architecture__EnableThreeTier=Y`,
`ConnectionStrings__NeetBee`, `Authentication__Jwt__SigningKey` (32+ characters), `Email__Password`, and optionally
`Messaging__AuthToken`, `Speech__Azure__Key`, `Speech__Azure__Region` and the Google client ID and secret. Not needed:
`Gateway__BaseUrl`, `NotificationService__*`, `AdminApi__Key`.

## 1. What exists today

The solution is a hybrid, not cleanly either architecture.

| Part | How it works today |
|---|---|
| `Web/WebApplication` | MVC site. Calls the gateway for auth and tutorial, calls NotificationService directly for bulk email, and runs SQL directly for everything else (planner, offers, feedback, plans, messages, templates, settings, sidebar, test history, WhatsApp, admin sub users). |
| `Services/*` | Gateway (YARP), Authentication, Payment, Notification, Tutorial. Each has its own Dockerfile. |
| Database | One `NEET_BEE` database shared by the web app and all four services. |
| Root `Controllers`, `Models`, `Views`, `Program.cs`, `iTutor.WebApplication.csproj` | An older copy of the web app. Not in `iTutor.sln`; last changed 30 Nov. |

Boundaries that are broken today:

- Web stores (`*Store.cs`, `PlannerRepository`) are mostly concrete classes that mix SQL, caching and rules, and controllers use them directly.
- `dbo.Users` belongs to Authentication but is also read by PaymentService and by four web stores (`AdminMessageStore`, `EmailRecipientStore`, `FeedbackStore`, `WhatsAppStore`).
- `dbo.EmailTemplates` is used by the web app and NotificationService.
- `dbo.Questions` is read by TutorialService, the web app (through `NeetBee.Common`) and the planner.
- Helpdesk tickets and message attachments are files under the web app's `App_Data`, so a second web instance would not see them.
- `AuthService.cs` is 1,098 lines; `PlannerRepository.cs` is 972.

## 2. Configuration

```json
"Architecture": { "EnableThreeTier": "Y" }
```

| Value (trimmed, any case) | Mode |
|---|---|
| `Y`, `YES`, `TRUE` | Three-tier |
| `N`, `NO`, `FALSE` | Microservices (not complete: uses the existing wiring for now) |
| missing, empty, anything else | Existing (today's hybrid wiring), with a warning in the log |

Read once at startup; changing it needs a restart. Override per environment with `Architecture__EnableThreeTier`.
The parser is `Common/NeetBee.Common/Architecture/ArchitectureSettings.cs`.

`appsettings.json` holds `EXISTING` so that a push to `dev` does not change the Azure site. Set `Y` on the server that should run three-tier.

**Deployment warning.** A push to `dev` publishes the web app to Azure. If `"Y"` is in
`appsettings.json`, that site changes to three-tier at the next deployment and needs the settings in section 5. Until they are
in place, keep `EXISTING`.

## 3. Target structure

Business logic is written once, in modules. The mode decides where a module is hosted.

```
Web/WebApplication            Presentation: MVC, views, API controllers, composition root
Modules/<Module>/
  <Module>.Contracts          Interfaces and DTOs (all that controllers may use)
  <Module>.Business           Rules, validation, services, repository interfaces. References Contracts only
  <Module>.Data               Entities, repositories, SQL. Implements the repository interfaces
  <Module>.HttpClient         Contracts implemented over HTTP, used in microservices mode
Services/<Module>Service      Thin API host: Business + Data of its own module
Services/ApiGateway           YARP routing
Common/NeetBee.Common         Logging, correlation ID, exception handling, JWT, cache, mode parser
Tests/                        Unit, architecture and integration tests
```

| Module / service | Owns these tables |
|---|---|
| Identity (existing Authentication) | Users, RefreshTokens, EmailOtpCodes, PendingRegistrations, AdminSubUsers |
| Payments (existing) | PaymentTransactions, PaymentPlans, UserPlans |
| Notifications (existing) | EmailTemplates, EmailSettings, MessagingSettings, WhatsAppMessages |
| Learning (existing Tutorial) | Questions, VoiceQaProgress, RevisionLessons, StudyNotes, TestAttempts, TestAttemptAnswers |
| Planner (new) | SyllabusChapters, StudyPlans, StudyPlanSubjects, StudyPlanTasks, StudyPlanProgress, StudyPlanWeeklyTargets, StudyPlanActivityHistory |
| Engagement (new) | AdminMessageBatches, AdminMessageRecipients, AdminMessageAttachments, SidebarLinks, UserFeedback, Offers, OfferHistory, helpdesk tickets |

**Three-tier mode.** Browser -> Web -> Business (in process) -> Data -> SQL Server. No gateway or service process, and no internal HTTP.

**Microservices mode.** Browser -> Web -> Gateway -> service -> its own tables. The web app registers only HTTP clients and has no
connection string. Services call each other through contracts with a service credential, timeouts and the correlation ID.

**How the boundary is enforced.** Architecture tests fail the build if a controller uses a `*.Data` type, a Business project
references SQL, or one module references another module's Data project. A startup test asserts that no SQL type is registered
in the web app in microservices mode.

## 4. Migration steps

Each step must build, pass tests and be releasable alone. Existing mode stays the fallback until step 8.

1. **Safety net.** Build baseline and tests that record current behaviour.
2. **Mode switch.** Parser and tests; not connected to anything yet.
3. **Shared host code.** Move the repeated correlation, JWT, Swagger and exception code from the service `Program.cs` files into Common.
4. **First module: Offers** (part of Engagement). Contracts, Business, Data, HTTP client and service, proving the pattern in every mode.
5. **Remaining web-owned modules**, one at a time: rest of Engagement, Planner, Learning, payment plans, notification settings and templates.
6. **Identity, Payments and Notifications** become modules that can also run inside the web app. Three-tier mode is then complete.
7. **Remove cross-module table access.** Replace reads of Users, EmailTemplates and Questions with contract calls. Microservices mode is then complete on a shared server.
8. **Data split.** One SQL login per service, limited to its own tables; then separate databases when needed.
9. **Deployment files.** A compose file per mode, gateway routes, a CI test step, updated `run-all.ps1` and docs.

### Behaviour that needs care

- **Rate limit.** The gateway allows 50 requests per minute per IP (`CONFIGURATION.md` says 100). Server-side calls from the web app come from one IP, so visitors share that limit. Partition it by user or trusted caller before more traffic moves to the gateway in step 4.
- **User deletion.** SQL foreign keys cascade from Users to plans, payments, attempts, feedback and study plans. With separate databases each service needs an explicit "user deleted" step.
- **Admin pages.** Admins sign in with a cookie, not a JWT, so admin calls to services need a service credential.
- **CAPTCHA and in-memory caches** must move to Redis before those services run more than one instance.
- **Attachments and helpdesk files** need shared storage before the web app or Engagement scales out.

## 5. Deployment requirements

| | Three-tier | Microservices |
|---|---|---|
| Processes | Web app only | Web, gateway, six services |
| SQL Server | One database, web app connects | One server at first, one login per service; web app has no access |
| Redis | Optional | Required when any service has more than one instance |
| Web app secrets | Connection string, JWT signing key, SMTP and messaging credentials, Google client | Gateway URL, service credential, Google client |
| Service secrets | none | Connection string and service credential per service; JWT signing key where tokens are issued or checked |
| Public entry | Web app. It must also serve `/api/*`, because the static login page calls `/api/auth/*` | Web app, and the gateway for `/api/*` |
| Scaling | Whole app | Each service separately |

**Rollback.** Set `Architecture__EnableThreeTier=EXISTING` and restart. This works while the shared database is in place, up to step 8.

## 6. Tests

| Type | Covers | Status |
|---|---|---|
| Unit | Mode parser and wiring, API access rules, access tokens, schedule generator, payments, password policy, question paging, admin IP allow-list | Written, not yet run |
| Architecture | Reference rules in section 3 | From step 4 |
| Integration | The same scenarios in both modes against a SQL Server test database, expecting the same results | From step 4 |

Run them from the repository root:

```powershell
Get-ChildItem Tests -Recurse -Filter *.csproj | ForEach-Object { dotnet test $_.FullName }
```

## 7. Existing issues found during analysis

1. The admin API key (`AdminApi:Key`) is committed in two `appsettings.json` files. The gateway exposes `/api/auth/admin/*` without a sign-in, protected only by that key, which allows password resets and user deletion. Replace the key, supply it as a secret, and stop routing that path publicly.
2. `NEETBEE.bak`, a database backup, is committed. Check it for personal data.
3. No application code writes `dbo.UserPlans`, so a successful payment does not grant premium. Only the `Fake` payment gateway exists.
4. `CONFIGURATION.md` states .NET 8; the projects target .NET 11. `run-all.ps1` does not start TutorialService.
