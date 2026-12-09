"""Applies the small Study Planner edits to existing NEET BEE files. Safe to re-run (skips edits already made).
Run from the repository root:  python tools/apply_planner_edits.py"""
import io, os, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
WEB = os.path.join(ROOT, "Web", "WebApplication")

def edit(rel, marker, anchor, new_text, before=False):
    path = os.path.join(WEB, rel)
    raw = open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig")
    if marker in text:
        print("already done:", rel, "-", marker[:50]); return
    if anchor not in text:
        sys.exit("ANCHOR NOT FOUND in %s: %r" % (rel, anchor))
    text = text.replace(anchor, (new_text + anchor) if before else (anchor + new_text), 1)
    with io.open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="") as f:
        f.write(text)
    print("edited:", rel)

nl = "\r\n" if b"\r\n" in open(os.path.join(WEB, "Program.cs"), "rb").read() else "\n"

# 1. Program.cs: register the planner services.
edit("Program.cs", "PlannerService",
     "builder.Services.AddScoped<IUserPlanService, UserPlanService>();",
     nl + nl + "// Study Planner (Database\\038_study_planner.sql): plans, schedule generation and progress, per member." + nl +
     "builder.Services.AddSingleton<iTutor.Web.Services.PlannerClock>();" + nl +
     "builder.Services.AddScoped<iTutor.Web.Services.PlannerRepository>();" + nl +
     "builder.Services.AddScoped<iTutor.Web.Services.IPlannerService, iTutor.Web.Services.PlannerService>();")

# 2. Layout: navy sidebar stylesheet (after the theme stylesheets) and Planner in the phone bottom bar.
edit("Views/Shared/_DashboardLayout.cshtml", "neetbee-member-shell.css",
     '<link rel="stylesheet" href="/css/neetbee-nav-progress.css?v=1">',
     nl + '    <link rel="stylesheet" href="/css/neetbee-member-shell.css?v=1">')
edit("Views/Shared/_DashboardLayout.cshtml", 'asp-controller="Planner"',
     '<a class="@(page == "Study/Courses" ? "active" : null)" asp-controller="Study" asp-action="Courses">',
     '<a class="@(controller == "Planner" ? "active" : null)" asp-controller="Planner" asp-action="Index"><span class="nb-icon" style="--nb-icon:url(\'/assets/neetbee/calendar.svg\')" aria-hidden="true"></span>Planner</a>' + nl + '        ',
     before=True)

# 3. Sidebar fallback list (used only when dbo.SidebarLinks is missing): add Planner.
edit("Services/SidebarLinkStore.cs", '"planner"',
     'new("audio-learning", "Learning", "Study", "AudioLearning", "headphones", "Audio Learning", "Listen to lessons on the go", "nb-nav-item", 80),',
     nl + '        new("planner", "Learning", "Planner", "Index", "calendar", "Planner", "Your personal NEET study plan", "nb-nav-item nb-nav-new", 85),')
print("done")
