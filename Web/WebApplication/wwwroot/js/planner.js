// NEET BEE Study Planner page (Views/Planner/Index.cshtml).
// All data comes from /api/planner/* (PlannerApiController); nothing on this page is sample data.
(function () {
    "use strict";

    var root = document.getElementById("planner");
    if (!root) return;

    var tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : "";

    var SUBJECTS = ["Physics", "Chemistry", "Biology"];
    var WEEK_ORDER = [1, 2, 3, 4, 5, 6, 0];   // Monday first
    var DAY_SHORT = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    var TYPE_LABEL = { Study: "Study", Practice: "Practice", Revision: "Revision", MockTest: "Mock test", Audio: "Audio", Custom: "Task" };
    var STATUS_LABEL = { NotStarted: "Not started", InProgress: "In progress", Completed: "Completed" };

    var state = {
        overview: null,
        catalogue: null,
        planChapters: null,
        today: null,
        tab: root.getAttribute("data-tab") || "plan",
        tasks: {},
        cal: { view: "month", anchor: null, selected: null },
        targetWeek: null,
        reportWeek: null,
        chapterFilter: "all",
        progress: null,
        busy: false
    };

    // ------------------------------------------------------------------ helpers

    function $(selector, scope) { return (scope || root).querySelector(selector); }
    function $all(selector, scope) { return Array.prototype.slice.call((scope || root).querySelectorAll(selector)); }

    function esc(value) {
        return String(value == null ? "" : value)
            .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;").replace(/'/g, "&#39;");
    }

    function pad(n) { return n < 10 ? "0" + n : String(n); }
    function toIso(d) { return d.getFullYear() + "-" + pad(d.getMonth() + 1) + "-" + pad(d.getDate()); }
    function parseIso(iso) { var p = iso.split("-"); return new Date(+p[0], +p[1] - 1, +p[2]); }
    function addDays(iso, n) { var d = parseIso(iso); d.setDate(d.getDate() + n); return toIso(d); }
    function dow(iso) { return parseIso(iso).getDay(); }
    function weekStart(iso) { return addDays(iso, -((dow(iso) + 6) % 7)); }
    function firstOfMonth(iso) { return iso.slice(0, 8) + "01"; }
    function addMonths(iso, n) { var d = parseIso(firstOfMonth(iso)); d.setMonth(d.getMonth() + n); return toIso(d); }
    function daysBetween(a, b) { return Math.round((parseIso(b) - parseIso(a)) / 86400000); }

    function fmt(iso, options) { return parseIso(iso).toLocaleDateString("en-IN", options); }
    function fmtShort(iso) { return fmt(iso, { day: "numeric", month: "short" }); }
    function fmtLong(iso) { return fmt(iso, { weekday: "long", day: "numeric", month: "long", year: "numeric" }); }

    function hours(minutes) {
        minutes = Math.round(minutes || 0);
        var h = Math.floor(minutes / 60), m = minutes % 60;
        if (h === 0) return m + " min";
        return m === 0 ? h + " h" : h + " h " + m + " m";
    }

    function pct(part, whole) { return whole > 0 ? Math.min(100, Math.round(100 * part / whole)) : 0; }

    function firstSundayOfMay(year) {
        var d = new Date(year, 4, 1);
        while (d.getDay() !== 0) d.setDate(d.getDate() + 1);
        return toIso(d);
    }

    function subjectClass(subject) { return subject ? "pl-subj-" + subject.toLowerCase() : "pl-subj-none"; }

    // ------------------------------------------------------------------ api

    function errorMessage(data, status) {
        if (data) {
            if (data.error) return data.error;
            if (data.errors) {
                var keys = Object.keys(data.errors);
                for (var i = 0; i < keys.length; i++) {
                    var list = data.errors[keys[i]];
                    if (list && list.length) return list[0];
                }
            }
            if (data.title) return data.title;
        }
        if (status === 400) return "Please check the details and try again.";
        if (status === 401 || status === 403) return "Please sign in again.";
        if (status === 404) return "That item was not found.";
        return "Something went wrong. Please try again.";
    }

    function api(method, url, body) {
        var options = { method: method, credentials: "same-origin", headers: { "Accept": "application/json" } };
        if (method !== "GET") options.headers["RequestVerificationToken"] = token;
        if (body !== undefined) {
            options.headers["Content-Type"] = "application/json";
            options.body = JSON.stringify(body);
        }
        return fetch(url, options).then(function (res) {
            if (res.redirected && /\/Account\/Login/i.test(res.url)) {
                window.location.href = res.url;
                throw new Error("Please sign in again.");
            }
            return res.text().then(function (text) {
                var data = null;
                if (text) { try { data = JSON.parse(text); } catch (e) { data = null; } }
                if (!res.ok) throw new Error(errorMessage(data, res.status));
                return data;
            });
        });
    }

    function toast(message) {
        var el = document.querySelector(".toast");
        if (!el) return;
        el.textContent = message;
        el.classList.add("show");
        clearTimeout(toast.timer);
        toast.timer = setTimeout(function () { el.classList.remove("show"); }, 2800);
    }

    function showError(message) {
        var el = $("#pl-alert");
        el.textContent = message;
        el.hidden = false;
        el.scrollIntoView({ behavior: "smooth", block: "nearest" });
        clearTimeout(showError.timer);
        showError.timer = setTimeout(function () { el.hidden = true; }, 8000);
    }

    function clearError() { $("#pl-alert").hidden = true; }

    function setBusy(button, busy) {
        if (!button) return;
        button.disabled = busy;
        button.classList.toggle("is-busy", busy);
    }

    function confirmBox(title, text, okLabel) {
        var dialog = $("#pl-confirm");
        $("#pl-confirm-title").textContent = title;
        $("#pl-confirm-text").textContent = text;
        $("[data-confirm-ok]", dialog).textContent = okLabel || "Yes, continue";
        return new Promise(function (resolve) {
            if (typeof dialog.showModal !== "function") { resolve(window.confirm(title + "\n\n" + text)); return; }
            function done(result) {
                dialog.close();
                $("[data-confirm-ok]", dialog).removeEventListener("click", ok);
                $("[data-confirm-cancel]", dialog).removeEventListener("click", cancel);
                dialog.removeEventListener("cancel", cancel);
                resolve(result);
            }
            function ok() { done(true); }
            function cancel() { done(false); }
            $("[data-confirm-ok]", dialog).addEventListener("click", ok);
            $("[data-confirm-cancel]", dialog).addEventListener("click", cancel);
            dialog.addEventListener("cancel", cancel);
            dialog.showModal();
        });
    }

    // ------------------------------------------------------------------ shared renderers

    function remember(tasks) { (tasks || []).forEach(function (t) { state.tasks[t.id] = t; }); }

    function taskItem(t, showDate) {
        var meta = [];
        meta.push('<span class="pl-chip pl-chip-' + t.type.toLowerCase() + '">' + esc(TYPE_LABEL[t.type] || t.type) + "</span>");
        if (t.subject) meta.push('<span class="pl-chip pl-chip-subject ' + subjectClass(t.subject) + '">' + esc(t.subject) + "</span>");
        meta.push('<span class="pl-meta-text">' + hours(t.durationMinutes) + "</span>");
        if (showDate) meta.push('<span class="pl-meta-text">' + esc(fmt(t.date, { weekday: "short", day: "numeric", month: "short" })) + "</span>");
        if (t.isOverdue) meta.push('<span class="pl-chip pl-chip-late">Missed</span>');
        if (t.rescheduledFrom) meta.push('<span class="pl-meta-text">Moved from ' + esc(fmtShort(t.rescheduledFrom)) + "</span>");

        return '<li class="pl-task ' + subjectClass(t.subject) + (t.isCompleted ? " is-done" : "") + (t.isOverdue ? " is-late" : "") + '" data-id="' + t.id + '">' +
            '<label class="pl-task-check"><input type="checkbox" data-complete' + (t.isCompleted ? " checked" : "") +
            ' aria-label="Mark ' + esc(t.title) + ' as done"><span aria-hidden="true"></span></label>' +
            '<div class="pl-task-body"><div class="pl-task-title">' + esc(t.title) + "</div>" +
            '<div class="pl-task-meta">' + meta.join("") + "</div>" +
            (t.notes ? '<p class="pl-task-notes">' + esc(t.notes) + "</p>" : "") + "</div>" +
            '<div class="pl-task-actions">' +
            (t.link ? '<a class="pl-link" href="' + esc(t.link) + '">' + esc(t.linkLabel || "Open") + " &rarr;</a>" : "") +
            '<button type="button" class="pl-icon-btn" data-edit aria-label="Edit ' + esc(t.title) + '">&#9998;</button>' +
            "</div></li>";
    }

    function taskList(el, tasks, emptyText, showDate) {
        remember(tasks);
        el.innerHTML = tasks.length
            ? tasks.map(function (t) { return taskItem(t, showDate); }).join("")
            : '<li class="pl-empty">' + esc(emptyText) + "</li>";
    }

    function statCards(stats) {
        var cards = [
            { icon: "target", tone: "purple", value: stats.preparationPercent + "%", label: "Preparation", sub: stats.chaptersCompleted + " of " + stats.chaptersTotal + " chapters done" },
            { icon: "flame", tone: "orange", value: stats.currentStreak + (stats.currentStreak === 1 ? " day" : " days"), label: "Study streak", sub: "Best: " + stats.longestStreak + " days" },
            { icon: "clock", tone: "cyan", value: hours(stats.todayMinutes), label: "Studied today", sub: "of " + hours(stats.todayPlannedMinutes) + " planned" },
            { icon: "chart", tone: "blue", value: hours(stats.weekMinutes), label: "This week", sub: "of " + hours(stats.weekPlannedMinutes) + " planned" },
            { icon: "check", tone: "green", value: stats.tasksCompleted + "/" + stats.tasksTotal, label: "Tasks completed", sub: hours(stats.totalCompletedMinutes) + " in total" }
        ];
        return cards.map(function (c) {
            return '<div class="pl-stat pl-tone-' + c.tone + '"><span class="pl-stat-icon"><span class="nb-icon" style="--nb-icon:url(\'/assets/neetbee/' + c.icon + '.svg\')" aria-hidden="true"></span></span>' +
                '<div><strong>' + esc(c.value) + '</strong><span>' + esc(c.label) + '</span><small>' + esc(c.sub) + "</small></div></div>";
        }).join("");
    }

    function subjectBars(subjects) {
        return subjects.map(function (s) {
            return '<div class="pl-subject ' + subjectClass(s.subject) + '">' +
                '<div class="pl-subject-row"><strong>' + esc(s.subject) + '</strong><span>' + s.percent + "%</span></div>" +
                '<div class="pl-meter"><span style="width:' + s.percent + '%"></span></div>' +
                '<small class="pl-muted">' + s.completedChapters + "/" + s.totalChapters + " chapters completed &middot; " +
                s.inProgressChapters + " in progress &middot; " + hours(s.completedMinutes) + " studied</small></div>";
        }).join("");
    }

    // ------------------------------------------------------------------ tabs

    function setTab(name, skipLoad) {
        var hasPlan = !!(state.overview && state.overview.hasPlan);
        if (!hasPlan && name !== "plan") name = "plan";
        state.tab = name;

        $all('[role="tab"]').forEach(function (btn) {
            var active = btn.getAttribute("data-tab") === name;
            btn.setAttribute("aria-selected", active ? "true" : "false");
            btn.tabIndex = active ? 0 : -1;
            btn.disabled = !hasPlan && btn.hasAttribute("data-needs-plan");
        });
        $all(".pl-panel").forEach(function (panel) { panel.hidden = panel.id !== "pl-tab-" + name; });

        try {
            var url = new URL(window.location.href);
            url.searchParams.set("tab", name);
            window.history.replaceState(null, "", url.toString());
        } catch (e) { /* older browsers: keep the URL */ }

        if (skipLoad) return;
        if (name === "schedule") renderCalendar();
        else if (name === "targets") loadTarget();
        else if (name === "progress") { loadProgress(); loadReport(); }
        else if (name === "settings") fillSettings();
    }

    root.addEventListener("click", function (e) {
        var tabBtn = e.target.closest('[role="tab"]');
        if (tabBtn && !tabBtn.disabled) { clearError(); setTab(tabBtn.getAttribute("data-tab")); return; }
        var go = e.target.closest("[data-goto]");
        if (go) { setTab(go.getAttribute("data-goto")); window.scrollTo({ top: 0, behavior: "smooth" }); }
    });

    $(".pl-tabs").addEventListener("keydown", function (e) {
        if (e.key !== "ArrowRight" && e.key !== "ArrowLeft") return;
        var tabs = $all('[role="tab"]:not([disabled])');
        var index = tabs.indexOf(document.activeElement);
        if (index < 0) return;
        var next = tabs[(index + (e.key === "ArrowRight" ? 1 : tabs.length - 1)) % tabs.length];
        next.focus();
        next.click();
    });

    // ------------------------------------------------------------------ overview (My Plan)

    function renderOverview() {
        var ov = state.overview;
        state.today = ov.today;
        $("#pl-create").hidden = ov.hasPlan;
        $("#pl-overview").hidden = !ov.hasPlan;
        $("#pl-hero-side").hidden = !ov.hasPlan;

        if (!ov.hasPlan) {
            setupCreateForm();
            return;
        }

        $("#pl-days-left").textContent = ov.daysToExam;
        $("#pl-target-label").textContent = ov.plan.title + " · " + fmt(ov.plan.targetDate, { day: "numeric", month: "short", year: "numeric" });

        var warning = $("#pl-warning");
        warning.hidden = !ov.warning;
        warning.textContent = ov.warning || "";

        $("#pl-stats").innerHTML = statCards(ov.stats);
        $("#pl-subjects").innerHTML = subjectBars(ov.subjects);

        var done = ov.todayTasks.filter(function (t) { return t.isCompleted; }).length;
        $("#pl-today-label").textContent = fmtLong(ov.today) + " · " + done + " of " + ov.todayTasks.length + " done";
        $("#pl-today-meter").style.width = pct(done, ov.todayTasks.length) + "%";
        taskList($("#pl-today-tasks"), ov.todayTasks, "No tasks today. Enjoy your rest day, or add a task.");

        var overdue = ov.stats.overdueTasks;
        $("#pl-overdue").hidden = overdue === 0;
        $("#pl-overdue-count").textContent = overdue;

        var mock = $("#pl-next-mock");
        mock.hidden = !ov.nextMockTest;
        if (ov.nextMockTest) {
            var inDays = daysBetween(ov.today, ov.nextMockTest.date);
            $("#pl-next-mock-date").textContent = fmtLong(ov.nextMockTest.date) + (inDays === 0 ? " (today)" : inDays === 1 ? " (tomorrow)" : " (in " + inDays + " days)");
        }
    }

    function reloadOverview() {
        return api("GET", "/api/planner/overview").then(function (ov) {
            var warning = state.overview && state.overview.warning;
            state.overview = ov;
            if (warning && !ov.warning) ov.warning = null;
            renderOverview();
            return ov;
        });
    }

    // Refreshes whatever is on screen after a change.
    function refreshAll() {
        state.planChapters = null;
        return reloadOverview().then(function () {
            if (state.tab === "schedule") return renderCalendar();
            if (state.tab === "targets") return loadTarget();
            if (state.tab === "progress") { loadReport(); return loadProgress(); }
        }).catch(function (err) { showError(err.message); });
    }

    // ------------------------------------------------------------------ create / settings forms

    function ensureCatalogue() {
        if (state.catalogue) return Promise.resolve(state.catalogue);
        return api("GET", "/api/planner/chapters").then(function (list) { state.catalogue = list; return list; });
    }

    function fillYears(select, selected) {
        var year = parseIso(state.today).getFullYear();
        var html = "";
        for (var y = year; y <= year + 3; y++) html += '<option value="' + y + '"' + (y === selected ? " selected" : "") + ">NEET " + y + "</option>";
        select.innerHTML = html;
    }

    function renderDays(container, days) {
        container.innerHTML = WEEK_ORDER.map(function (d) {
            var on = days.indexOf(d) >= 0;
            return '<label class="pl-day"><input type="checkbox" value="' + d + '"' + (on ? " checked" : "") + "><span>" + DAY_SHORT[d] +
                '<svg class="pl-day-check" viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12.5l4.5 4.5L19 7.5"/></svg></span></label>';
        }).join("");
    }

    function readDays(container) {
        return $all("input:checked", container).map(function (i) { return +i.value; });
    }

    var SUBJECT_ICON = {
        Physics: '<svg viewBox="0 0 24 24" aria-hidden="true"><ellipse cx="12" cy="12" rx="10" ry="4"/><ellipse cx="12" cy="12" rx="10" ry="4" transform="rotate(60 12 12)"/><ellipse cx="12" cy="12" rx="10" ry="4" transform="rotate(-60 12 12)"/><circle cx="12" cy="12" r="1.6" fill="currentColor"/></svg>',
        Chemistry: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 3h6M10 3v6L4.5 19a1.5 1.5 0 0 0 1.3 2h12.4a1.5 1.5 0 0 0 1.3-2L14 9V3"/><path d="M7 15h10"/></svg>',
        Biology: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 19C5 9 11 4 20 4c0 9-5 15-15 15z"/><path d="M5 19l8-8"/></svg>'
    };

    function fillHours(select, hours) {
        var html = "";
        for (var h = 1; h <= 16; h += 0.5) html += '<option value="' + h + '"' + (h === hours ? " selected" : "") + ">" + h + "</option>";
        select.innerHTML = html;
        if (!select.value) select.value = "6";
    }

    function renderPicker(container, selectedIds) {
        var selected = {};
        (selectedIds || []).forEach(function (id) { selected[id] = true; });
        var cat = state.catalogue || [];

        var columns = SUBJECTS.map(function (subject) {
            var items = cat.filter(function (c) { return c.subject === subject; });
            var rows = items.map(function (c) {
                var info = [];
                if (c.classLevel) info.push("Class " + c.classLevel);
                info.push(c.estimatedHours + " h");
                if (c.questionCount) info.push(c.questionCount + " Qs in bank");
                return '<li data-name="' + esc(c.name.toLowerCase()) + '"><label><input type="checkbox" value="' + c.id + '"' + (selected[c.id] ? " checked" : "") + ">" +
                    '<span class="pl-chap"><b>' + esc(c.name) + "</b><small>" + esc(info.join(" · ")) + "</small></span></label></li>";
            }).join("");
            return '<div class="pl-picker-col ' + subjectClass(subject) + '">' +
                '<div class="pl-picker-head"><span class="pl-picker-icon">' + SUBJECT_ICON[subject] + "</span>" +
                "<strong>" + subject + ' <small data-subject-count="' + subject + '"></small></strong>' +
                '<label class="pl-check"><input type="checkbox" data-all="' + subject + '"> All</label></div>' +
                "<ul>" + (rows || '<li class="pl-empty">No chapters available.</li>') + "</ul></div>";
        }).join("");

        container.innerHTML =
            '<div class="pl-picker-tools"><span class="pl-search"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="11" cy="11" r="7"/><path d="M20 20l-4-4"/></svg>' +
            '<input type="search" placeholder="Search chapters..." aria-label="Search chapters" data-picker-search></span>' +
            '<span class="pl-muted" data-picker-count></span></div><div class="pl-picker-cols">' + columns + "</div>";
        container.removeAttribute("data-dirty");
        updatePickerCounts(container);
    }

    function updatePickerCounts(container) {
        var total = 0, hoursTotal = 0;
        SUBJECTS.forEach(function (subject) {
            var col = $("." + subjectClass(subject), container);
            if (!col) return;
            var boxes = $all('ul input[type="checkbox"]', col);
            var checked = boxes.filter(function (b) { return b.checked; });
            total += checked.length;
            checked.forEach(function (b) {
                var c = (state.catalogue || []).filter(function (x) { return x.id === +b.value; })[0];
                if (c) hoursTotal += c.estimatedHours;
            });
            $('[data-subject-count="' + subject + '"]', container).textContent = "(" + checked.length + "/" + boxes.length + ")";
            var all = $('[data-all="' + subject + '"]', container);
            all.checked = boxes.length > 0 && checked.length === boxes.length;
            all.indeterminate = checked.length > 0 && checked.length < boxes.length;
        });
        $("[data-picker-count]", container).textContent = total + " chapters selected · about " + Math.round(hoursTotal) + " h of study";
        return total;
    }

    function pickerIds(container) {
        return $all('ul input[type="checkbox"]:checked', container).map(function (b) { return +b.value; });
    }

    root.addEventListener("change", function (e) {
        var picker = e.target.closest("[data-chapter-picker]");
        if (!picker) return;
        var subject = e.target.getAttribute("data-all");
        if (subject) {
            $all('ul input[type="checkbox"]', $("." + subjectClass(subject), picker)).forEach(function (b) {
                if (!b.closest("li").hidden) b.checked = e.target.checked;
            });
        }
        picker.setAttribute("data-dirty", "1");
        updatePickerCounts(picker);
        updateCreateSummary();
    });

    root.addEventListener("input", function (e) {
        if (!e.target.matches("[data-picker-search]")) return;
        var term = e.target.value.trim().toLowerCase();
        var picker = e.target.closest("[data-chapter-picker]");
        $all("li[data-name]", picker).forEach(function (li) { li.hidden = term !== "" && li.getAttribute("data-name").indexOf(term) < 0; });
    });

    function defaultExamYear() {
        var today = parseIso(state.today);
        return today.getMonth() >= 4 ? today.getFullYear() + 1 : today.getFullYear();
    }

    var createReady = false;
    function setupCreateForm() {
        var form = $("#pl-create-form");
        if (createReady) return;
        createReady = true;

        var year = defaultExamYear();
        fillYears($("#pl-c-year"), year);
        var target = $("#pl-c-target");
        target.min = addDays(state.today, 1);
        target.value = firstSundayOfMay(year) > state.today ? firstSundayOfMay(year) : addDays(state.today, 180);
        renderDays($("[data-days]", form), [1, 2, 3, 4, 5, 6]);
        var hoursSelect = form.elements.dailyStudyHours;
        if (hoursSelect.tagName === "SELECT") fillHours(hoursSelect, 6);

        $("#pl-c-year").addEventListener("change", function () {
            if (!target.hasAttribute("data-touched")) {
                var suggested = firstSundayOfMay(+this.value);
                if (suggested > state.today) target.value = suggested;
            }
        });
        target.addEventListener("input", function () { target.setAttribute("data-touched", "1"); });
        form.addEventListener("input", updateCreateSummary);

        var picker = $("[data-chapter-picker]", form);
        picker.innerHTML = '<p class="pl-muted">Loading chapters…</p>';
        ensureCatalogue().then(function (cat) {
            renderPicker(picker, cat.map(function (c) { return c.id; }));   // whole syllabus selected to start
            updateCreateSummary();
        }).catch(function (err) { picker.innerHTML = '<p class="pl-form-error">' + esc(err.message) + "</p>"; });
    }

    function updateCreateSummary() {
        var form = $("#pl-create-form");
        if (!form || $("#pl-create").hidden) return;
        var target = form.elements.targetDate.value;
        var days = readDays($("[data-days]", form));
        var hoursPerDay = parseFloat(form.elements.dailyStudyHours.value) || 0;
        if (!target || target <= state.today || !days.length) { $("[data-summary]", form).textContent = ""; return; }
        var studyDays = 0;
        for (var d = state.today; d < target; d = addDays(d, 1)) if (days.indexOf(dow(d)) >= 0) studyDays++;
        $("[data-summary]", form).textContent = studyDays + " study days · about " + Math.round(studyDays * hoursPerDay) + " h until " + fmtShort(target) + ".";
    }

    function readSettings(form) {
        return {
            examYear: +form.elements.examYear.value,
            targetDate: form.elements.targetDate.value || null,
            dailyStudyHours: parseFloat(form.elements.dailyStudyHours.value) || 0,
            studyDays: readDays($("[data-days]", form)),
            revisionEveryDays: +form.elements.revisionEveryDays.value,
            mockTestEveryDays: +form.elements.mockTestEveryDays.value,
            finalRevisionDays: +form.elements.finalRevisionDays.value,
            title: form.elements.title.value.trim() || null
        };
    }

    function checkSettings(s) {
        if (!s.targetDate) return "Choose your target date.";
        if (s.targetDate <= state.today) return "The target date must be after today.";
        if (s.dailyStudyHours < 0.5 || s.dailyStudyHours > 16) return "Daily study hours must be between 0.5 and 16.";
        if (!s.studyDays.length) return "Choose at least one study day.";
        return null;
    }

    $("#pl-create-form").addEventListener("submit", function (e) {
        e.preventDefault();
        var form = e.currentTarget;
        var body = readSettings(form);
        body.chapterIds = pickerIds($("[data-chapter-picker]", form));
        var problem = checkSettings(body) || (body.chapterIds.length ? null : "Choose at least one chapter.");
        if (problem) { showError(problem); return; }

        var button = $('button[type="submit"]', form);
        setBusy(button, true);
        $("[data-label]", button).textContent = "Building your schedule…";
        api("POST", "/api/planner/plan", body).then(function (ov) {
            state.overview = ov;
            clearError();
            renderOverview();
            setTab("plan");
            toast("Your study plan is ready!");
            window.scrollTo({ top: 0, behavior: "smooth" });
        }).catch(function (err) { showError(err.message); })
            .then(function () { setBusy(button, false); $("[data-label]", button).textContent = "Generate my study plan"; });
    });

    function fillSettings() {
        var plan = state.overview.plan;
        var form = $("#pl-settings-form");
        fillYears($("#pl-s-year"), plan.examYear);
        if (!$("#pl-s-year").querySelector('option[value="' + plan.examYear + '"]')) {
            $("#pl-s-year").insertAdjacentHTML("afterbegin", '<option value="' + plan.examYear + '" selected>NEET ' + plan.examYear + "</option>");
        }
        form.elements.targetDate.value = plan.targetDate;
        form.elements.targetDate.min = addDays(state.today, 1);
        form.elements.title.value = plan.title;
        form.elements.dailyStudyHours.value = Math.round(plan.dailyStudyMinutes / 30) / 2;
        setSelect(form.elements.revisionEveryDays, plan.revisionEveryDays);
        setSelect(form.elements.mockTestEveryDays, plan.mockTestEveryDays);
        setSelect(form.elements.finalRevisionDays, plan.finalRevisionDays);
        renderDays($("[data-days]", form), plan.studyDays);

        var picker = $("[data-chapter-picker]", form);
        picker.innerHTML = '<p class="pl-muted">Loading chapters…</p>';
        ensureCatalogue().then(function () { renderPicker(picker, plan.chapterIds); })
            .catch(function (err) { picker.innerHTML = '<p class="pl-form-error">' + esc(err.message) + "</p>"; });
    }

    function setSelect(select, value) {
        if (!select.querySelector('option[value="' + value + '"]'))
            select.insertAdjacentHTML("beforeend", '<option value="' + value + '">Every ' + value + " days</option>");
        select.value = String(value);
    }

    $("#pl-settings-form").addEventListener("submit", function (e) {
        e.preventDefault();
        var form = e.currentTarget;
        var body = readSettings(form);
        var picker = $("[data-chapter-picker]", form);
        body.chapterIds = picker.hasAttribute("data-dirty") ? pickerIds(picker) : null;
        body.regenerate = form.elements.regenerate.checked;
        var problem = checkSettings(body) || (body.chapterIds && !body.chapterIds.length ? "Choose at least one chapter." : null);
        if (problem) { showError(problem); return; }

        var button = $('button[type="submit"]', form);
        setBusy(button, true);
        api("PUT", "/api/planner/plan/settings", body).then(function (ov) {
            state.overview = ov;
            state.planChapters = null;
            clearError();
            renderOverview();
            fillSettings();
            toast(body.regenerate || body.chapterIds ? "Settings saved and schedule rebuilt" : "Settings saved");
            if (ov.warning) showError(ov.warning);
        }).catch(function (err) { showError(err.message); })
            .then(function () { setBusy(button, false); });
    });

    // ------------------------------------------------------------------ plan actions

    root.addEventListener("click", function (e) {
        var btn = e.target.closest("[data-action]");
        if (!btn) return;
        var action = btn.getAttribute("data-action");

        if (action === "add-task") {
            var date = btn.getAttribute("data-date") === "selected" && state.cal.selected ? state.cal.selected
                : (state.tab === "schedule" && state.cal.selected ? state.cal.selected : state.today);
            openTaskDialog(null, date);
        } else if (action === "reschedule") {
            setBusy(btn, true);
            api("POST", "/api/planner/tasks/reschedule-overdue").then(function (r) {
                toast(r.moved ? "Moved " + r.moved + " missed task(s) to your next study days" : "No missed tasks to move");
                return refreshAll();
            }).catch(function (err) { showError(err.message); }).then(function () { setBusy(btn, false); });
        } else if (action === "regenerate") {
            confirmBox("Rebuild your schedule?", "Pending auto-generated tasks are replaced with a fresh schedule from today. Completed tasks and tasks you added stay.", "Rebuild").then(function (ok) {
                if (!ok) return;
                setBusy(btn, true);
                api("POST", "/api/planner/plan/regenerate").then(function (ov) {
                    state.overview = ov;
                    renderOverview();
                    toast("Schedule rebuilt");
                    if (ov.warning) showError(ov.warning);
                }).catch(function (err) { showError(err.message); }).then(function () { setBusy(btn, false); });
            });
        } else if (action === "delete-plan") {
            confirmBox("Delete your study plan?", "Your schedule, targets and progress history will be removed permanently.", "Delete plan").then(function (ok) {
                if (!ok) return;
                setBusy(btn, true);
                api("DELETE", "/api/planner/plan").then(function () {
                    createReady = false;
                    state.planChapters = null;
                    return reloadOverview();
                }).then(function () { setTab("plan"); toast("Study plan deleted"); })
                    .catch(function (err) { showError(err.message); }).then(function () { setBusy(btn, false); });
            });
        } else if (action === "print-report") {
            document.body.classList.add("pl-printing");
            window.print();
            setTimeout(function () { document.body.classList.remove("pl-printing"); }, 500);
        }
    });

    // ------------------------------------------------------------------ task completion and editing

    root.addEventListener("change", function (e) {
        if (!e.target.matches("[data-complete]")) return;
        var item = e.target.closest("[data-id]");
        var id = +item.getAttribute("data-id");
        var checked = e.target.checked;
        e.target.disabled = true;
        item.classList.toggle("is-done", checked);

        api("POST", "/api/planner/tasks/" + id + "/complete", { isCompleted: checked }).then(function (r) {
            state.tasks[id] = r.task;
            if (state.overview && state.overview.hasPlan) {
                state.overview.stats = r.stats;
                state.overview.subjects = r.subjects;
                state.overview.todayTasks = state.overview.todayTasks.map(function (t) { return t.id === id ? r.task : t; });
                renderOverview();
            }
            if (r.chapterCompleted) toast("Chapter completed: " + r.chapterCompleted + " 🎉");
            else toast(checked ? "Task completed. Keep going!" : "Task marked as not done");
            if (state.tab === "schedule") renderCalendar();
            if (state.tab === "progress") { loadProgress(); loadReport(); }
            if (state.tab === "targets") loadTarget();
        }).catch(function (err) {
            e.target.checked = !checked;
            item.classList.toggle("is-done", !checked);
            showError(err.message);
        }).then(function () { e.target.disabled = false; });
    });

    root.addEventListener("click", function (e) {
        var edit = e.target.closest("[data-edit]");
        if (!edit) return;
        var id = +edit.closest("[data-id]").getAttribute("data-id");
        if (state.tasks[id]) openTaskDialog(state.tasks[id]);
    });

    function ensurePlanChapters() {
        if (state.planChapters) return Promise.resolve(state.planChapters);
        return api("GET", "/api/planner/progress").then(function (p) {
            state.progress = p;
            state.planChapters = p.chapters;
            return p.chapters;
        });
    }

    function fillChapterOptions(select, subject, selectedId) {
        var list = (state.planChapters || []).filter(function (c) { return !subject || c.subject === subject; });
        select.innerHTML = '<option value="">None</option>' + list.map(function (c) {
            return '<option value="' + c.id + '"' + (c.id === selectedId ? " selected" : "") + ">" + esc(c.name) + (subject ? "" : " (" + esc(c.subject) + ")") + "</option>";
        }).join("");
    }

    var dialog = $("#pl-task-dialog");
    var taskForm = $("#pl-task-form");

    function openTaskDialog(task, date) {
        clearError();
        taskForm.reset();
        $("[data-error]", taskForm).hidden = true;
        $("#pl-task-dialog-title").textContent = task ? "Edit task" : "Add task";
        $("[data-delete]", taskForm).hidden = !task;
        taskForm.elements.taskId.value = task ? task.id : "";
        taskForm.elements.title.value = task ? task.title : "";
        taskForm.elements.taskDate.value = task ? task.date : (date || state.today);
        taskForm.elements.taskDate.max = state.overview.plan.targetDate;
        taskForm.elements.durationMinutes.value = task ? task.durationMinutes : 60;
        taskForm.elements.taskType.value = task ? task.type : "Custom";
        taskForm.elements.subject.value = task && task.subject ? task.subject : "";
        taskForm.elements.notes.value = task && task.notes ? task.notes : "";

        fillChapterOptions(taskForm.elements.chapterId, taskForm.elements.subject.value, task ? task.chapterId : null);
        ensurePlanChapters().then(function () {
            fillChapterOptions(taskForm.elements.chapterId, taskForm.elements.subject.value, task ? task.chapterId : null);
        }).catch(function () { /* chapters are optional */ });

        if (typeof dialog.showModal === "function") dialog.showModal(); else dialog.setAttribute("open", "");
        taskForm.elements.title.focus();
    }

    function closeTaskDialog() { if (typeof dialog.close === "function") dialog.close(); else dialog.removeAttribute("open"); }

    taskForm.elements.subject.addEventListener("change", function () {
        fillChapterOptions(taskForm.elements.chapterId, taskForm.elements.subject.value, null);
    });
    $all("[data-close]", taskForm).forEach(function (b) { b.addEventListener("click", closeTaskDialog); });

    taskForm.addEventListener("submit", function (e) {
        e.preventDefault();
        var errorEl = $("[data-error]", taskForm);
        var body = {
            title: taskForm.elements.title.value.trim(),
            taskDate: taskForm.elements.taskDate.value || null,
            durationMinutes: +taskForm.elements.durationMinutes.value,
            taskType: taskForm.elements.taskType.value,
            subject: taskForm.elements.subject.value || null,
            chapterId: taskForm.elements.chapterId.value ? +taskForm.elements.chapterId.value : null,
            notes: taskForm.elements.notes.value.trim() || null
        };
        var problem = body.title.length < 2 ? "Enter a title (at least 2 characters)."
            : !body.taskDate ? "Choose a date."
            : body.taskDate > state.overview.plan.targetDate ? "Tasks cannot be after your target date."
            : !(body.durationMinutes >= 5 && body.durationMinutes <= 600) ? "Duration must be 5 to 600 minutes." : null;
        if (problem) { errorEl.textContent = problem; errorEl.hidden = false; return; }

        var id = taskForm.elements.taskId.value;
        var button = $('button[type="submit"]', taskForm);
        setBusy(button, true);
        api(id ? "PUT" : "POST", "/api/planner/tasks" + (id ? "/" + id : ""), body).then(function (saved) {
            state.tasks[saved.id] = saved;
            state.cal.selected = saved.date;
            closeTaskDialog();
            toast(id ? "Task updated" : "Task added");
            return refreshAll();
        }).catch(function (err) { errorEl.textContent = err.message; errorEl.hidden = false; })
            .then(function () { setBusy(button, false); });
    });

    $("[data-delete]", taskForm).addEventListener("click", function () {
        var id = taskForm.elements.taskId.value;
        if (!id) return;
        closeTaskDialog();
        confirmBox("Delete this task?", "“" + taskForm.elements.title.value + "” will be removed from your plan.", "Delete task").then(function (ok) {
            if (!ok) return;
            api("DELETE", "/api/planner/tasks/" + id).then(function () {
                delete state.tasks[id];
                toast("Task deleted");
                return refreshAll();
            }).catch(function (err) { showError(err.message); });
        });
    });

    // ------------------------------------------------------------------ study schedule (calendar)

    $all("[data-view]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            state.cal.view = btn.getAttribute("data-view");
            $all("[data-view]").forEach(function (b) { b.setAttribute("aria-pressed", b === btn ? "true" : "false"); });
            renderCalendar();
        });
    });

    $all("[data-cal]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var move = btn.getAttribute("data-cal");
            var anchor = state.cal.anchor || state.today;
            if (move === "today") { state.cal.anchor = state.today; state.cal.selected = state.today; }
            else if (state.cal.view === "month") state.cal.anchor = addMonths(anchor, move === "next" ? 1 : -1);
            else state.cal.anchor = addDays(weekStart(anchor), move === "next" ? 7 : -7);
            renderCalendar();
        });
    });

    function renderCalendar() {
        var anchor = state.cal.anchor || state.today;
        state.cal.anchor = anchor;
        if (!state.cal.selected) state.cal.selected = state.today;
        var box = $("#pl-calendar");
        box.setAttribute("aria-busy", "true");

        var load = state.cal.view === "month" ? renderMonth(anchor, box) : renderWeek(anchor, box);
        return load.then(function () { box.removeAttribute("aria-busy"); return renderDay(state.cal.selected); })
            .catch(function (err) { box.removeAttribute("aria-busy"); showError(err.message); });
    }

    function renderMonth(anchor, box) {
        var first = parseIso(firstOfMonth(anchor));
        $("#pl-cal-title").textContent = first.toLocaleDateString("en-IN", { month: "long", year: "numeric" });
        return api("GET", "/api/planner/calendar?year=" + first.getFullYear() + "&month=" + (first.getMonth() + 1)).then(function (days) {
            var lead = (first.getDay() + 6) % 7;
            var html = '<div class="pl-month">' + WEEK_ORDER.map(function (d) { return '<div class="pl-month-head">' + DAY_SHORT[d] + "</div>"; }).join("");
            for (var i = 0; i < lead; i++) html += '<div class="pl-month-cell is-blank"></div>';
            days.forEach(function (d) {
                var classes = ["pl-month-cell"];
                if (d.date === state.today) classes.push("is-today");
                if (d.date === state.cal.selected) classes.push("is-selected");
                if (!d.isStudyDay && d.tasks === 0) classes.push("is-rest");
                if (d.date < state.today) classes.push("is-past");
                if (d.tasks > 0 && d.completed === d.tasks) classes.push("is-complete");
                var dots = d.subjects.map(function (s) { return '<i class="pl-dot pl-dot-' + s.toLowerCase() + '"></i>'; }).join("") +
                    (d.hasMockTest ? '<i class="pl-dot pl-dot-mock"></i>' : "") + (d.hasRevision ? '<i class="pl-dot pl-dot-revision"></i>' : "");
                html += '<button type="button" class="' + classes.join(" ") + '" data-day="' + d.date + '" aria-label="' + esc(fmtLong(d.date)) + ", " + d.tasks + ' tasks">' +
                    '<span class="pl-month-num">' + (+d.date.slice(8)) + "</span>" +
                    (d.tasks ? '<span class="pl-month-dots">' + dots + "</span>" +
                        '<span class="pl-month-info">' + d.completed + "/" + d.tasks + " · " + hours(d.plannedMinutes) + "</span>" +
                        '<span class="pl-mini-meter"><span style="width:' + pct(d.completed, d.tasks) + '%"></span></span>'
                        : (d.isStudyDay ? "" : '<span class="pl-month-info">Rest</span>')) +
                    "</button>";
            });
            box.innerHTML = html + "</div>";
        });
    }

    function renderWeek(anchor, box) {
        var start = weekStart(anchor), end = addDays(start, 6);
        $("#pl-cal-title").textContent = fmtShort(start) + " – " + fmt(end, { day: "numeric", month: "short", year: "numeric" });
        return api("GET", "/api/planner/tasks?from=" + start + "&to=" + end).then(function (tasks) {
            remember(tasks);
            var html = '<div class="pl-week">';
            for (var i = 0; i < 7; i++) {
                var day = addDays(start, i);
                var list = tasks.filter(function (t) { return t.date === day; });
                var minutes = list.reduce(function (sum, t) { return sum + t.durationMinutes; }, 0);
                html += '<div class="pl-week-col' + (day === state.today ? " is-today" : "") + (day === state.cal.selected ? " is-selected" : "") + '">' +
                    '<button type="button" class="pl-week-head" data-day="' + day + '"><span>' + DAY_SHORT[dow(day)] + "</span><strong>" + (+day.slice(8)) + "</strong><small>" + (list.length ? hours(minutes) : "—") + "</small></button>" +
                    '<div class="pl-week-tasks">' + (list.length ? list.map(function (t) {
                        return '<button type="button" class="pl-week-task ' + subjectClass(t.subject) + (t.isCompleted ? " is-done" : "") + " pl-type-" + t.type.toLowerCase() + '" data-id="' + t.id + '" data-edit>' +
                            "<strong>" + esc(t.title) + "</strong><small>" + esc(TYPE_LABEL[t.type]) + " · " + hours(t.durationMinutes) + "</small></button>";
                    }).join("") : '<p class="pl-muted">No tasks</p>') + "</div></div>";
            }
            box.innerHTML = html + "</div>";
        });
    }

    root.addEventListener("click", function (e) {
        var dayBtn = e.target.closest("[data-day]");
        if (!dayBtn) return;
        state.cal.selected = dayBtn.getAttribute("data-day");
        $all("[data-day]").forEach(function (b) {
            var cell = b.classList.contains("pl-week-head") ? b.parentElement : b;
            cell.classList.toggle("is-selected", b.getAttribute("data-day") === state.cal.selected);
        });
        renderDay(state.cal.selected);
        if (window.innerWidth < 900) $("#pl-day-card").scrollIntoView({ behavior: "smooth", block: "start" });
    });

    function renderDay(iso) {
        $("#pl-day-title").textContent = fmtLong(iso);
        return api("GET", "/api/planner/tasks?from=" + iso + "&to=" + iso).then(function (tasks) {
            var done = tasks.filter(function (t) { return t.isCompleted; }).length;
            var minutes = tasks.reduce(function (sum, t) { return sum + t.durationMinutes; }, 0);
            $("#pl-day-sub").textContent = tasks.length ? tasks.length + " tasks · " + hours(minutes) + " planned · " + done + " done" : "Nothing planned";
            taskList($("#pl-day-tasks"), tasks, "No tasks on this day. Use “Add task” to plan something.");
        }).catch(function (err) { showError(err.message); });
    }

    // ------------------------------------------------------------------ targets

    $all("[data-target-week]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var move = btn.getAttribute("data-target-week");
            var current = state.targetWeek || weekStart(state.today);
            state.targetWeek = move === "this" ? weekStart(state.today) : addDays(current, move === "next" ? 7 : -7);
            loadTarget();
        });
    });

    function loadTarget() {
        if (!state.targetWeek) state.targetWeek = weekStart(state.today);
        return api("GET", "/api/planner/targets?weekStart=" + state.targetWeek).then(renderTarget)
            .catch(function (err) { showError(err.message); });
    }

    function renderTarget(t) {
        $("#pl-target-week").textContent = fmtShort(t.weekStart) + " – " + fmt(t.weekEnd, { day: "numeric", month: "short", year: "numeric" });
        var chip = $("#pl-target-state");
        chip.textContent = t.isSaved ? "Your target" : "Suggested from your schedule";
        chip.className = "pl-chip " + (t.isSaved ? "pl-chip-saved" : "pl-chip-suggested");

        var metrics = [
            { label: "Study hours", actual: hours(t.actualMinutes), target: hours(t.targetMinutes), p: pct(t.actualMinutes, t.targetMinutes), tone: "cyan" },
            { label: "Chapters completed", actual: t.actualChapters, target: t.targetChapters, p: pct(t.actualChapters, t.targetChapters), tone: "purple" },
            { label: "Mock tests", actual: t.actualMockTests, target: t.targetMockTests, p: pct(t.actualMockTests, t.targetMockTests), tone: "orange" },
            { label: "Tasks finished", actual: t.actualTasks, target: t.targetTasks, p: pct(t.actualTasks, t.targetTasks), tone: "green" }
        ];
        $("#pl-target-bars").innerHTML = metrics.map(function (m) {
            return '<div class="pl-target pl-tone-' + m.tone + '"><span>' + m.label + "</span><strong>" + esc(m.actual) + " <small>/ " + esc(m.target) + "</small></strong>" +
                '<div class="pl-meter"><span style="width:' + m.p + '%"></span></div><small class="pl-muted">' + m.p + "% of target</small></div>";
        }).join("");

        var form = $("#pl-target-form");
        form.elements.targetHours.value = Math.round(t.targetMinutes / 30) / 2;
        form.elements.targetChapters.value = t.targetChapters;
        form.elements.targetMockTests.value = t.targetMockTests;
        form.elements.targetTasks.value = t.targetTasks;
        form.elements.notes.value = t.notes || "";
    }

    $("#pl-target-form").addEventListener("submit", function (e) {
        e.preventDefault();
        var form = e.currentTarget;
        var body = {
            weekStart: state.targetWeek || weekStart(state.today),
            targetHours: parseFloat(form.elements.targetHours.value) || 0,
            targetChapters: +form.elements.targetChapters.value || 0,
            targetMockTests: +form.elements.targetMockTests.value || 0,
            targetTasks: +form.elements.targetTasks.value || 0,
            notes: form.elements.notes.value.trim() || null
        };
        var button = $('button[type="submit"]', form);
        setBusy(button, true);
        api("PUT", "/api/planner/targets", body).then(function (t) { renderTarget(t); toast("Weekly target saved"); })
            .catch(function (err) { showError(err.message); }).then(function () { setBusy(button, false); });
    });

    // ------------------------------------------------------------------ progress

    function barChart(el, rows) {
        var max = Math.max(60, Math.max.apply(null, rows.map(function (r) { return Math.max(r.planned, r.done); })));
        el.innerHTML = rows.map(function (r) {
            return '<div class="pl-bar" title="' + esc(r.title) + '">' +
                '<div class="pl-bar-track"><span class="pl-bar-plan" style="height:' + pct(r.planned, max) + '%"></span>' +
                '<span class="pl-bar-done" style="height:' + pct(r.done, max) + '%"></span></div>' +
                "<small>" + esc(r.label) + "</small></div>";
        }).join("") + '<div class="pl-bar-legend"><span><i class="pl-key-done"></i>Completed</span><span><i class="pl-key-plan"></i>Planned</span></div>';
    }

    function loadProgress() {
        return api("GET", "/api/planner/progress").then(function (p) {
            state.progress = p;
            state.planChapters = p.chapters;
            $("#pl-progress-stats").innerHTML = statCards(p.stats);
            $("#pl-progress-subjects").innerHTML = subjectBars(p.subjects);

            barChart($("#pl-daily-chart"), p.daily.map(function (d) {
                return { label: fmt(d.date, { day: "numeric" }), planned: d.plannedMinutes, done: d.completedMinutes,
                    title: fmtLong(d.date) + ": " + hours(d.completedMinutes) + " of " + hours(d.plannedMinutes) };
            }));
            barChart($("#pl-weekly-chart"), p.weekly.map(function (w) {
                return { label: fmtShort(w.weekStart), planned: w.plannedMinutes, done: w.completedMinutes,
                    title: "Week of " + fmtShort(w.weekStart) + ": " + hours(w.completedMinutes) + " of " + hours(w.plannedMinutes) };
            }));

            renderChapters();
            $("#pl-activity").innerHTML = p.activity.length ? p.activity.map(function (a) {
                var when = new Date(a.createdAt);
                return '<li class="pl-activity-' + esc(a.activityType.toLowerCase()) + '"><span>' + esc(a.description) + "</span><time>" +
                    esc(when.toLocaleString("en-IN", { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })) + "</time></li>";
            }).join("") : '<li class="pl-empty">No activity yet.</li>';
        }).catch(function (err) { showError(err.message); });
    }

    function renderChapters() {
        var p = state.progress;
        if (!p) return;
        var f = state.chapterFilter;
        var rows = p.chapters.filter(function (c) {
            if (f === "all") return true;
            if (f === "pending") return c.status !== "Completed";
            if (f === "done") return c.status === "Completed";
            return c.subject === f;
        });
        $("#pl-chapter-rows").innerHTML = rows.length ? rows.map(function (c) {
            var options = ["NotStarted", "InProgress", "Completed"].map(function (s) {
                return '<option value="' + s + '"' + (s === c.status ? " selected" : "") + ">" + STATUS_LABEL[s] + "</option>";
            }).join("");
            return '<tr class="' + subjectClass(c.subject) + '"><td><strong>' + esc(c.name) + "</strong></td>" +
                '<td><span class="pl-chip pl-chip-subject ' + subjectClass(c.subject) + '">' + esc(c.subject) + "</span></td>" +
                "<td>" + c.studyTasksDone + "/" + c.studyTasks + "</td>" +
                "<td>" + hours(c.completedMinutes) + ' <small class="pl-muted">/ ' + hours(c.plannedMinutes) + "</small></td>" +
                '<td><select class="pl-status pl-status-' + c.status.toLowerCase() + '" data-chapter-status="' + c.id + '" aria-label="Status of ' + esc(c.name) + '">' + options + "</select></td></tr>";
        }).join("") : '<tr><td colspan="5" class="pl-empty">No chapters match this filter.</td></tr>';
    }

    $all("[data-chapter-filter]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            state.chapterFilter = btn.getAttribute("data-chapter-filter");
            $all("[data-chapter-filter]").forEach(function (b) { b.setAttribute("aria-pressed", b === btn ? "true" : "false"); });
            renderChapters();
        });
    });

    root.addEventListener("change", function (e) {
        var id = e.target.getAttribute("data-chapter-status");
        if (!id) return;
        e.target.disabled = true;
        api("PUT", "/api/planner/chapters/" + id + "/status", { status: e.target.value }).then(function () {
            toast("Chapter status updated");
            return Promise.all([loadProgress(), reloadOverview()]);
        }).catch(function (err) { showError(err.message); }).then(function () { e.target.disabled = false; });
    });

    // ------------------------------------------------------------------ weekly report

    $all("[data-report-week]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var move = btn.getAttribute("data-report-week");
            var current = state.reportWeek || weekStart(state.today);
            state.reportWeek = move === "this" ? weekStart(state.today) : addDays(current, move === "next" ? 7 : -7);
            loadReport();
        });
    });

    function loadReport() {
        if (!state.reportWeek) state.reportWeek = weekStart(state.today);
        return api("GET", "/api/planner/report/weekly?weekStart=" + state.reportWeek).then(renderReport)
            .catch(function (err) { showError(err.message); });
    }

    function renderReport(r) {
        $("#pl-report-range").textContent = fmtLong(r.weekStart) + " – " + fmtLong(r.weekEnd);
        var maxSubject = Math.max(1, Math.max.apply(null, Object.keys(r.subjectMinutes).map(function (k) { return r.subjectMinutes[k]; })));
        var tiles = [
            ["Study time", hours(r.completedMinutes), "of " + hours(r.plannedMinutes) + " planned"],
            ["Tasks", r.tasksCompleted + "/" + r.tasksPlanned, r.completionPercent + "% completed"],
            ["Chapters done", String(r.chaptersCompleted.length), "this week"],
            ["Mock tests", String(r.mockTestsCompleted), "taken"],
            ["Streak", r.currentStreak + " days", "current"]
        ];

        $("#pl-report-body").innerHTML =
            '<div class="pl-report-tiles">' + tiles.map(function (t) {
                return '<div class="pl-report-tile"><span>' + esc(t[0]) + "</span><strong>" + esc(t[1]) + "</strong><small>" + esc(t[2]) + "</small></div>";
            }).join("") + "</div>" +
            '<div class="pl-report-grid">' +
            '<div><h3>Day by day</h3><table class="pl-table pl-table-compact"><thead><tr><th>Day</th><th>Planned</th><th>Studied</th><th>Tasks</th></tr></thead><tbody>' +
            r.days.map(function (d) {
                return "<tr><td>" + esc(fmt(d.date, { weekday: "short", day: "numeric", month: "short" })) + "</td><td>" + hours(d.plannedMinutes) +
                    "</td><td><strong>" + hours(d.completedMinutes) + "</strong></td><td>" + d.tasksCompleted + "/" + d.tasksPlanned + "</td></tr>";
            }).join("") + "</tbody></table></div>" +
            '<div><h3>Time by subject</h3>' + Object.keys(r.subjectMinutes).map(function (k) {
                return '<div class="pl-subject ' + subjectClass(SUBJECTS.indexOf(k) >= 0 ? k : null) + '"><div class="pl-subject-row"><strong>' + esc(k) + "</strong><span>" + hours(r.subjectMinutes[k]) + "</span></div>" +
                    '<div class="pl-meter"><span style="width:' + pct(r.subjectMinutes[k], maxSubject) + '%"></span></div></div>';
            }).join("") +
            '<h3>Against your target</h3><p class="pl-muted">' + hours(r.target.actualMinutes) + " of " + hours(r.target.targetMinutes) + " target · " +
            r.target.actualChapters + "/" + r.target.targetChapters + " chapters · " + r.target.actualMockTests + "/" + r.target.targetMockTests + " mock tests</p></div>" +
            "</div>" +
            '<h3>Highlights</h3><ul class="pl-highlights">' + r.highlights.map(function (h) { return "<li>" + esc(h) + "</li>"; }).join("") + "</ul>" +
            (r.pendingTasks.length ? '<h3>Still pending this week</h3><ul class="pl-tasks pl-tasks-compact">' + r.pendingTasks.map(function (t) { remember([t]); return taskItem(t, true); }).join("") + "</ul>" : "");
    }

    // ------------------------------------------------------------------ start

    api("GET", "/api/planner/overview").then(function (ov) {
        state.overview = ov;
        renderOverview();
        setTab(state.tab);
    }).catch(function (err) {
        showError(err.message);
    }).then(function () {
        $("#pl-loading").hidden = true;
    });
})();
