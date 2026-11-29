// Saved Questions page: filters, search, sorting, paging and the question cards.
(function () {
    var store = window.NeetbeeSaved;
    var list = document.getElementById("sq-list");
    if (!store || !list) return;

    var empty = document.getElementById("sq-empty");
    var info = document.getElementById("sq-info");
    var navBox = document.getElementById("sq-pg-nav");
    var jump = document.getElementById("sq-jump");
    var totalLabel = document.getElementById("sq-total");
    var pagerSize = document.getElementById("sq-pager-size");
    var fSubject = document.getElementById("sq-f-subject");
    var fYear = document.getElementById("sq-f-year");
    var fSize = document.getElementById("sq-f-size");
    var fAnswers = document.getElementById("sq-f-answers");
    var applyBtn = document.getElementById("sq-apply");
    var search = document.getElementById("sq-search");
    var sort = document.getElementById("sq-sort");
    var pills = document.querySelectorAll("[data-sq-filter]");
    var counters = document.querySelectorAll("[data-count]");

    // Applied filter state. The top filter card edits the pending controls until Apply Filters is pressed.
    var state = { subject: "All", year: "", answersOnly: false, size: 10, query: "", sort: "recent", page: 1, expanded: {}, starred: {} };

    var ICON = {
        cal: '<svg viewBox="0 0 24 24"><rect x="3" y="4" width="18" height="17" rx="3"/><path d="M3 9h18M8 2v4M16 2v4"/></svg>',
        star: '<svg viewBox="0 0 24 24"><path d="M12 2.5l2.9 6.1 6.6.8-4.9 4.6 1.3 6.6L12 17.3l-5.9 3.3 1.3-6.6-4.9-4.6 6.6-.8z"/></svg>',
        trash: '<svg viewBox="0 0 24 24"><path d="M3 6h18M8 6V4h8v2M6 6l1 14h10l1-14"/></svg>',
        down: '<svg viewBox="0 0 24 24"><path d="M6 9l6 6 6-6"/></svg>',
        up: '<svg viewBox="0 0 24 24"><path d="M6 15l6-6 6 6"/></svg>',
        first: "m11 17-5-5 5-5M18 17l-5-5 5-5",
        prev: "m15 18-6-6 6-6",
        next: "m9 18 6-6-6-6",
        last: "m13 17 5-5-5-5M6 17l5-5-5-5"
    };

    function pathIcon(d) {
        return '<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="' + d + '"/></svg>';
    }

    function el(tag, cls, text) {
        var node = document.createElement(tag);
        if (cls) node.className = cls;
        if (text != null) node.textContent = text;
        return node;
    }

    function subjectOf(q) { return String(q.subject || "").trim(); }

    function matches(q) {
        if (state.subject !== "All" && subjectOf(q).toLowerCase() !== state.subject.toLowerCase()) return false;
        if (state.year && String(q.year) !== state.year) return false;
        if (!state.query) return true;
        var haystack = [q.text, q.topic, q.subject, q.year, q.explanation].join(" ").toLowerCase();
        return haystack.indexOf(state.query) !== -1;
    }

    function ordered(items) {
        return items.slice().sort(function (a, b) {
            if (state.sort === "subject") {
                var s = subjectOf(a).localeCompare(subjectOf(b));
                if (s) return s;
            }
            return (b.savedAt || 0) - (a.savedAt || 0);
        });
    }

    function formatDate(ts) {
        return new Date(ts).toLocaleDateString("en-US", { month: "short", day: "numeric", year: "numeric" });
    }

    function card(q, isFirstOnPage) {
        var id = String(q.id);
        var expanded = Object.prototype.hasOwnProperty.call(state.expanded, id)
            ? state.expanded[id]
            : (state.answersOnly || isFirstOnPage);
        var starred = !!state.starred[id];
        var item = el("li", "sq-card" + (expanded ? " is-open" : ""));

        var head = el("div", "sq-card-head");
        var tags = el("div", "sq-tags");
        if (q.subject) tags.appendChild(el("span", "sq-tag sq-tag-" + subjectOf(q).toLowerCase(), q.subject));
        if (q.year) tags.appendChild(el("span", "sq-tag sq-tag-year", String(q.year)));
        if (q.topic) tags.appendChild(el("span", "sq-tag sq-tag-topic", q.topic));
        head.appendChild(tags);

        var actions = el("div", "sq-actions");
        if (q.savedAt) {
            var date = el("span", "sq-date");
            date.innerHTML = ICON.cal;
            date.appendChild(document.createTextNode("Saved on " + formatDate(q.savedAt)));
            actions.appendChild(date);
        }

        var star = el("button", "sq-icon-btn sq-star" + (starred ? " is-on" : ""));
        star.type = "button";
        star.innerHTML = ICON.star;
        star.setAttribute("aria-label", starred ? "Unstar question" : "Star question");
        star.setAttribute("aria-pressed", String(starred));
        star.addEventListener("click", function () { state.starred[id] = !starred; render(); });

        var remove = el("button", "sq-icon-btn sq-trash");
        remove.type = "button";
        remove.innerHTML = ICON.trash;
        remove.setAttribute("aria-label", "Remove from saved questions");
        remove.addEventListener("click", function () { store.remove(q.id); render(); });

        var toggle = el("button", "sq-icon-btn sq-toggle");
        toggle.type = "button";
        toggle.innerHTML = expanded ? ICON.up : ICON.down;
        toggle.setAttribute("aria-label", expanded ? "Collapse question" : "Expand question");
        toggle.setAttribute("aria-expanded", String(expanded));
        toggle.addEventListener("click", function () { state.expanded[id] = !expanded; render(); });

        actions.appendChild(star);
        actions.appendChild(remove);
        actions.appendChild(toggle);
        head.appendChild(actions);
        item.appendChild(head);

        var question = el("div", "sq-question");
        question.appendChild(el("span", "sq-q-badge", "Q"));
        question.appendChild(el("h2", "", q.text || ""));
        item.appendChild(question);

        if (expanded) {
            var detail = el("div", "sq-detail");
            var options = (q.options || []);
            if (state.answersOnly) {
                var answer = el("div", "sq-options");
                var correctText = options[q.correctIndex];
                if (correctText != null) {
                    var line = el("div", "sq-option is-correct");
                    line.appendChild(el("span", "sq-letter", String.fromCharCode(65 + q.correctIndex)));
                    line.appendChild(el("span", "sq-option-text", correctText));
                    line.appendChild(el("span", "sq-correct", "✓ Correct answer"));
                    answer.appendChild(line);
                }
                detail.appendChild(answer);
            } else {
                var grid = el("ul", "sq-options");
                options.forEach(function (text, i) {
                    var correct = i === q.correctIndex;
                    var row = el("li", "sq-option" + (correct ? " is-correct" : ""));
                    row.appendChild(el("span", "sq-letter", String.fromCharCode(65 + i)));
                    row.appendChild(el("span", "sq-option-text", text));
                    if (correct) row.appendChild(el("span", "sq-correct", "✓ Correct answer"));
                    grid.appendChild(row);
                });
                detail.appendChild(grid);
            }

            if (q.explanation) {
                var explain = el("div", "sq-explain");
                explain.appendChild(el("span", "sq-bulb", "💡"));
                var body = el("div");
                body.appendChild(el("strong", "", "Explanation"));
                body.appendChild(el("p", "", q.explanation));
                explain.appendChild(body);
                detail.appendChild(explain);
            }
            item.appendChild(detail);
        }
        return item;
    }

    function pageNumbers(total, current) {
        function range(a, b) { var r = []; for (var i = a; i <= b; i++) r.push(i); return r; }
        if (total <= 7) return range(1, total);
        if (current <= 4) return range(1, 5).concat(["…", total]);
        if (current >= total - 3) return [1, "…"].concat(range(total - 4, total));
        return [1, "…", current - 1, current, current + 1, "…", total];
    }

    function navButton(cls, d, label, disabled, go) {
        var b = el("button", cls + (disabled ? " is-disabled" : ""));
        b.type = "button";
        b.disabled = disabled;
        b.innerHTML = pathIcon(d);
        b.setAttribute("aria-label", label);
        b.addEventListener("click", go);
        return b;
    }

    function renderPager(pages) {
        navBox.innerHTML = "";
        var cur = state.page;
        function goTo(p) { return function () { state.page = p; render(); }; }
        navBox.appendChild(navButton("qb-pg-btn", ICON.first, "First page", cur <= 1, goTo(1)));
        navBox.appendChild(navButton("qb-pg-btn", ICON.prev, "Previous page", cur <= 1, goTo(cur - 1)));
        pageNumbers(pages, cur).forEach(function (p) {
            if (p === "…") { navBox.appendChild(el("span", "qb-pg-gap", "…")); return; }
            var b = el("button", "qb-pg-num" + (p === cur ? " is-current" : ""), String(p));
            b.type = "button";
            if (p === cur) b.setAttribute("aria-current", "page");
            b.addEventListener("click", goTo(p));
            navBox.appendChild(b);
        });
        navBox.appendChild(navButton("qb-pg-btn", ICON.next, "Next page", cur >= pages, goTo(cur + 1)));
        navBox.appendChild(navButton("qb-pg-btn", ICON.last, "Last page", cur >= pages, goTo(pages)));
        jump.max = String(pages);
        jump.value = String(cur);
        totalLabel.textContent = "/ " + pages;
    }

    function syncControls() {
        fSubject.value = state.subject === "All" ? "" : state.subject;
        fYear.value = state.year;
        fSize.value = String(state.size);
        pagerSize.value = String(state.size);
        fAnswers.checked = state.answersOnly;
        [fSubject, fYear, fSize, pagerSize].forEach(function (s) { if (window.refreshStyledSelect) window.refreshStyledSelect(s); });
    }

    function fillYears(all) {
        var years = [];
        all.forEach(function (q) { if (q.year && years.indexOf(String(q.year)) === -1) years.push(String(q.year)); });
        years.sort(function (a, b) { return b - a; });
        var wanted = ["", ...years];
        var current = Array.prototype.map.call(fYear.options, function (o) { return o.value; });
        if (wanted.join("|") === current.join("|")) return;
        fYear.innerHTML = "";
        wanted.forEach(function (y) {
            var o = el("option", "", y === "" ? "All years" : y);
            o.value = y;
            fYear.appendChild(o);
        });
        fYear.value = state.year;
        if (window.refreshStyledSelect) window.refreshStyledSelect(fYear);
    }

    function render() {
        var all = store.read();

        var counts = { All: all.length, Biology: 0, Chemistry: 0, Physics: 0 };
        all.forEach(function (q) { if (counts.hasOwnProperty(subjectOf(q))) counts[subjectOf(q)]++; });
        counters.forEach(function (n) { n.textContent = String(counts[n.getAttribute("data-count")] || 0); });
        pills.forEach(function (p) {
            var on = p.getAttribute("data-sq-filter") === state.subject;
            p.classList.toggle("is-active", on);
            p.setAttribute("aria-pressed", String(on));
        });

        fillYears(all);

        var filtered = ordered(all.filter(matches));
        var pages = Math.max(1, Math.ceil(filtered.length / state.size));
        if (state.page > pages) state.page = pages;
        if (state.page < 1) state.page = 1;
        var start = (state.page - 1) * state.size;
        var shown = filtered.slice(start, start + state.size);

        list.innerHTML = "";
        list.hidden = all.length === 0;
        shown.forEach(function (q, i) { list.appendChild(card(q, i === 0)); });

        empty.hidden = all.length > 0;
        info.textContent = filtered.length
            ? "Showing " + (start + 1) + " – " + (start + shown.length) + " of " + filtered.length + " questions"
            : (all.length ? "No saved questions match your filters." : "");
        renderPager(pages);
        syncControls();
    }

    // Filters apply as soon as they change, like the Questions & Answers page; Apply Filters does the same.
    function applyFilters() {
        state.subject = fSubject.value || "All";
        state.year = fYear.value;
        state.size = Number(fSize.value) || 10;
        state.answersOnly = fAnswers.checked;
        state.page = 1;
        render();
    }
    applyBtn.addEventListener("click", applyFilters);
    [fSubject, fYear, fSize, fAnswers].forEach(function (control) {
        control.addEventListener("change", applyFilters);
    });

    pagerSize.addEventListener("change", function () {
        state.size = Number(pagerSize.value) || 10;
        state.page = 1;
        render();
    });

    jump.addEventListener("change", function () {
        var n = parseInt(jump.value, 10);
        if (isNaN(n)) n = state.page;
        var max = parseInt(jump.max, 10) || 1;
        state.page = Math.min(Math.max(n, 1), max);
        render();
    });

    pills.forEach(function (p) {
        p.addEventListener("click", function () {
            state.subject = p.getAttribute("data-sq-filter");
            state.page = 1;
            render();
        });
    });
    search.addEventListener("input", function () {
        state.query = search.value.trim().toLowerCase();
        state.page = 1;
        render();
    });
    sort.addEventListener("change", function () {
        state.sort = sort.value;
        state.page = 1;
        render();
    });
    // Keep the page up to date when a question is saved or removed in another tab.
    window.addEventListener("storage", render);

    render();
})();
