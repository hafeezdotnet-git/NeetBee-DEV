// Mock test: the test screen, the marks summary after submit, and the review with correct/wrong answers and explanations.
(function () {
    var root = document.getElementById("mt-root");
    var dataEl = document.getElementById("mt-data");
    if (!root || !dataEl) return;

    var questions = JSON.parse(dataEl.textContent || "[]");
    var CORRECT = 4, WRONG = -1;
    var answers = {}, marked = {}, expanded = {};
    var current = 0, phase = "test", paused = false;
    var totalSeconds = Number(root.getAttribute("data-minutes") || 200) * 60;
    var NEET_MAX = 720, NEET_QUALIFYING = 164;
    var timeLeft = totalSeconds;
    var topbar = root.querySelector(".mr-topbar");
    var timer = null;

    var $ = function (id) { return document.getElementById(id); };
    var exam = $("mt-exam"), summary = $("mt-summary"), palette = $("mt-palette"), legend = $("mt-legend");
    var qcount = $("mt-qcount"), qsubject = $("mt-qsubject"), qtopic = $("mt-qtopic"), qyear = $("mt-qyear");
    var qtext = $("mt-qtext"), optionList = $("mt-options"), status = $("mt-status");
    var explain = $("mt-explain"), explainText = $("mt-explain-text");
    var prev = $("mt-prev"), next = $("mt-next"), nextLabel = $("mt-next-label"), clear = $("mt-clear");
    var mark = $("mt-mark"), markLabel = $("mt-mark-label");
    var timerEl = $("mt-timer"), submitBtn = $("mt-submit"), submitLabel = $("mt-submit-label");
    var pauseBtn = $("mt-pause"), pauseLabel = $("mt-pause-label"), reviewBtn = $("mt-review-btn");

    var CHECK = '<svg class="mr-check" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="11" fill="#22c55e"/><path d="M7 12.5l3 3 7-7" fill="none" stroke="#fff" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/></svg>';
    var UP = '<svg class="mr-chev" viewBox="0 0 24 24" fill="none" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6 15l6-6 6 6"/></svg>';
    var DOWN = '<svg class="mr-chev" viewBox="0 0 24 24" fill="none" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6 9l6 6 6-6"/></svg>';

    function pad(n) { return String(n).padStart(2, "0"); }
    function clock(s) { return pad(Math.floor(s / 3600)) + ":" + pad(Math.floor(s % 3600 / 60)) + ":" + pad(s % 60); }
    function el(tag, cls, text) {
        var node = document.createElement(tag);
        if (cls) node.className = cls;
        if (text != null) node.textContent = text;
        return node;
    }
    function subjectSvg(name) {
        if (name === "Physics") return '<svg class="mr-subj" viewBox="0 0 24 24" fill="none" stroke="#7b3fd6" stroke-width="1.8" aria-hidden="true"><ellipse cx="12" cy="12" rx="10" ry="4"/><ellipse cx="12" cy="12" rx="10" ry="4" transform="rotate(60 12 12)"/><ellipse cx="12" cy="12" rx="10" ry="4" transform="rotate(-60 12 12)"/><circle cx="12" cy="12" r="1.8" fill="#7b3fd6"/></svg>';
        if (name === "Chemistry") return '<svg class="mr-subj" viewBox="0 0 24 24" fill="none" stroke="#2a63d6" stroke-width="2" stroke-linejoin="round" aria-hidden="true"><path d="M9 3h6M10 3v6L4.5 19a1.5 1.5 0 0 0 1.3 2h12.4a1.5 1.5 0 0 0 1.3-2L14 9V3"/></svg>';
        if (name === "Biology") return '<svg class="mr-subj" viewBox="0 0 24 24" fill="#2f9e5a" aria-hidden="true"><path d="M5 19C5 9 11 4 20 4c0 9-5 15-15 15zM5 19l8-8"/></svg>';
        return '<svg class="mr-subj" viewBox="0 0 24 24" fill="none" stroke="#5a2fd6" stroke-width="1.8" aria-hidden="true"><path d="M12 3l9 5-9 5-9-5zM3 13l9 5 9-5"/></svg>';
    }

    // "correct", "wrong" or "open" for a question, based on the chosen answer.
    function statusOf(i) {
        var chosen = answers[i];
        if (chosen === undefined) return "open";
        return chosen === questions[i].correctIndex ? "correct" : "wrong";
    }

    function counts() {
        var c = { answered: 0, open: 0, marked: 0, correct: 0, wrong: 0 };
        questions.forEach(function (q, i) {
            var s = statusOf(i);
            if (s === "open") c.open++; else c.answered++;
            if (s === "correct") c.correct++;
            if (s === "wrong") c.wrong++;
            if (marked[i]) c.marked++;
        });
        return c;
    }

    function renderLegend() {
        var c = counts();
        var items = phase === "test"
            ? [["mr-dot-green", "Answered", c.answered], ["mr-dot-white", "Not Answered", c.open], ["mr-dot-purple", "Current", 1], ["mr-dot-yellow", "Marked for Review", c.marked]]
            : [["mr-dot-green", "Correct", c.correct], ["mr-dot-red", "Wrong", c.wrong], ["mr-dot-white", "Not Attempted", c.open], ["mr-dot-purple", "Current", 1]];
        legend.innerHTML = "";
        items.forEach(function (item) {
            var span = el("span");
            span.appendChild(el("i", "mr-dot " + item[0]));
            span.appendChild(document.createTextNode(item[1] + " ("));
            span.appendChild(el("b", "", String(item[2])));
            span.appendChild(document.createTextNode(")"));
            legend.appendChild(span);
        });
    }

    function renderPalette() {
        palette.innerHTML = "";
        var order = [], groups = {};
        questions.forEach(function (q, i) {
            if (!groups[q.subject]) { groups[q.subject] = []; order.push(q.subject); }
            groups[q.subject].push(i);
        });
        order.forEach(function (subject) {
            var indexes = groups[subject];
            if (expanded[subject] === undefined) expanded[subject] = indexes.indexOf(current) !== -1;
            var open = expanded[subject];

            var wrap = el("div", "mr-acc");
            var head = el("button", "mr-acc-head");
            head.type = "button";
            head.setAttribute("aria-expanded", String(open));
            head.innerHTML = subjectSvg(subject);
            head.appendChild(el("span", "", subject + " (" + indexes.length + ")"));
            head.insertAdjacentHTML("beforeend", open ? UP : DOWN);
            head.addEventListener("click", function () { expanded[subject] = !open; renderPalette(); });
            wrap.appendChild(head);

            if (open) {
                var body = el("div", "mr-acc-body");
                indexes.forEach(function (i) {
                    var s = statusOf(i);
                    var cls = "mr-cell";
                    if (phase === "test") {
                        if (s !== "open") cls += " is-answered";
                        if (marked[i]) cls += " is-marked";
                    } else {
                        if (s === "correct") cls += " is-correct";
                        if (s === "wrong") cls += " is-wrong";
                    }
                    if (i === current) cls += " is-current";
                    var b = el("button", cls, String(i + 1));
                    b.type = "button";
                    b.addEventListener("click", function () { goTo(i); });
                    body.appendChild(b);
                });
                wrap.appendChild(body);
            }
            palette.appendChild(wrap);
        });
    }

    function renderOptions(q) {
        optionList.innerHTML = "";
        var chosen = answers[current];
        var reviewing = phase !== "test";
        q.options.forEach(function (text, i) {
            var cls = "mr-option";
            if (reviewing) {
                if (i === q.correctIndex) cls += " is-correct";
                else if (i === chosen) cls += " is-wrong";
            } else if (chosen === i) {
                cls += " is-selected";
            }
            var btn = el("button", cls);
            btn.type = "button";
            btn.disabled = reviewing;
            btn.appendChild(el("span", "mr-letter", String.fromCharCode(65 + i)));
            btn.appendChild(el("span", "mr-text", text));
            if (reviewing && i === q.correctIndex) {
                var check = el("span", "mr-check-wrap");
                check.innerHTML = CHECK;
                btn.appendChild(check);
            }
            if (!reviewing) {
                btn.addEventListener("click", function () {
                    answers[current] = i;
                    renderQuestion();
                });
            }
            var li = el("li");
            li.appendChild(btn);
            optionList.appendChild(li);
        });
    }

    function renderQuestion() {
        var q = questions[current];
        var reviewing = phase !== "test";
        qcount.textContent = "Question " + (current + 1) + " of " + questions.length;
        qsubject.textContent = q.subject;
        qtopic.textContent = q.topic || "";
        qtopic.hidden = !q.topic;
        qyear.textContent = String(q.year);
        qtext.textContent = q.text;

        mark.hidden = reviewing;
        clear.hidden = reviewing;
        mark.classList.toggle("is-on", !!marked[current]);
        markLabel.textContent = marked[current] ? "Marked for Review" : "Mark for Review";

        if (reviewing) {
            var s = statusOf(current);
            status.hidden = false;
            status.className = "mr-status mr-status-" + (s === "open" ? "open" : s);
            status.textContent = s === "correct" ? "Correct +4" : s === "wrong" ? "Wrong −1" : "Not attempted 0";
        } else {
            status.hidden = true;
        }

        renderOptions(q);

        explain.hidden = !(reviewing && q.explanation);
        explainText.textContent = q.explanation || "";

        prev.disabled = current === 0;
        next.disabled = current === questions.length - 1;
        nextLabel.textContent = reviewing ? "Next" : "Save & Next";

        renderPalette();
        renderLegend();
    }

    function goTo(i) {
        current = i;
        expanded[questions[i].subject] = true;
        renderQuestion();
    }

    function showSummary() {
        phase = "summary";
        topbar.hidden = true;
        exam.hidden = true;
        summary.hidden = false;
        submitBtn.hidden = true;
        pauseBtn.hidden = true;
        fillSummary();
        window.scrollTo(0, 0);
    }

    function submit() {
        if (phase !== "test") return;
        if (timer) clearInterval(timer);
        showSummary();
        saveAttempt();
    }

    // Saves this sitting to the member's test history. The server marks the answers itself.
    function saveAttempt() {
        var url = root.getAttribute("data-save-url");
        var tokenEl = root.querySelector('input[name="__RequestVerificationToken"]');
        if (!url || !tokenEl || questions.length === 0) return;

        var note = $("th-saved");
        if (!note) {
            note = el("p", "th-saved");
            note.id = "th-saved";
            var copy = summary.querySelector(".rs-hero-copy");
            (copy || summary).appendChild(note);
        }
        note.className = "th-saved";
        note.textContent = "Saving your result to your test history...";

        fetch(url, {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json", "Accept": "application/json", "RequestVerificationToken": tokenEl.value },
            body: JSON.stringify({
                testType: root.getAttribute("data-test-type") || "Mock",
                scope: root.getAttribute("data-scope") || "Test",
                durationSeconds: Math.max(0, totalSeconds - Math.max(timeLeft, 0)),
                answers: questions.map(function (q, i) {
                    return { questionId: q.id, chosenIndex: answers[i] === undefined ? null : answers[i] };
                })
            })
        }).then(function (res) {
            return res.json().catch(function () { return {}; }).then(function (data) {
                if (!res.ok) throw new Error(data.error || "Your result could not be saved to your test history.");
                return data;
            });
        }).then(function (data) {
            note.textContent = "\u2713 Saved to your test history. ";
            if (data.url) {
                var link = el("a", "", "View saved result");
                link.href = data.url;
                note.appendChild(link);
            }
        }).catch(function (err) {
            note.className = "th-saved is-error";
            note.textContent = err.message;
        });
    }

    function fillSummary() {
        var total = questions.length;
        var maxMarks = total * CORRECT;
        var subjects = [], bySubject = {};
        var t = { attempted: 0, correct: 0, wrong: 0, open: 0, marks: 0 };
        questions.forEach(function (q, i) {
            if (!bySubject[q.subject]) {
                bySubject[q.subject] = { subject: q.subject, attempted: 0, correct: 0, wrong: 0, open: 0, marks: 0 };
                subjects.push(bySubject[q.subject]);
            }
            var s = bySubject[q.subject], st = statusOf(i);
            if (st === "open") { s.open++; }
            else {
                s.attempted++;
                if (st === "correct") { s.correct++; s.marks += CORRECT; }
                else { s.wrong++; s.marks += WRONG; }
            }
        });
        subjects.forEach(function (s) {
            t.attempted += s.attempted; t.correct += s.correct; t.wrong += s.wrong; t.open += s.open; t.marks += s.marks;
        });

        var heading = document.querySelector(".mr-title h1");
        $("rs-subtitle").textContent = heading ? heading.textContent : "";
        $("rs-date").textContent = new Date().toLocaleDateString("en-US", { month: "short", day: "numeric", year: "numeric" });
        $("rs-duration").textContent = clock(totalSeconds - timeLeft);
        $("rs-score-big").textContent = signed(t.marks) + " / " + maxMarks;

        $("rs-s-total").textContent = String(maxMarks);
        $("rs-s-score").textContent = signed(t.marks);
        $("rs-s-acc").textContent = pct(t.correct, t.attempted);
        $("rs-s-correct").textContent = String(t.correct);
        $("rs-s-wrong").textContent = String(t.wrong);
        $("rs-s-open").textContent = String(t.open);

        var rows = $("rs-subject-rows");
        rows.innerHTML = "";
        subjects.forEach(function (s) {
            var tr = el("tr");
            var name = el("td");
            var label = el("span", "rs-subj");
            label.innerHTML = subjectSvg(s.subject);
            label.appendChild(el("span", "", s.subject));
            name.appendChild(label);
            tr.appendChild(name);
            [s.attempted, s.correct, s.wrong, s.open].forEach(function (v) { tr.appendChild(el("td", "", String(v))); });
            var marks = el("td");
            marks.appendChild(pill(s.marks));
            tr.appendChild(marks);
            rows.appendChild(tr);
        });
        $("rs-f-attempted").textContent = String(t.attempted);
        $("rs-f-correct").textContent = String(t.correct);
        $("rs-f-wrong").textContent = String(t.wrong);
        $("rs-f-open").textContent = String(t.open);
        var fm = $("rs-f-marks");
        fm.innerHTML = "";
        fm.appendChild(pill(t.marks));

        var C = 2 * Math.PI * 80, offset = 0;
        var ring = '<circle cx="110" cy="110" r="80" fill="none" stroke="#e5e7eb" stroke-width="26"/>';
        [[t.correct, "#22c55e"], [t.wrong, "#ef4444"]].forEach(function (p) {
            if (!p[0] || !total) return;
            var len = C * p[0] / total;
            ring += '<circle cx="110" cy="110" r="80" fill="none" stroke="' + p[1] + '" stroke-width="26" stroke-dasharray="' + len + ' ' + (C - len) + '" stroke-dashoffset="' + (-offset) + '"/>';
            offset += len;
        });
        $("rs-donut").innerHTML = '<g transform="rotate(-90 110 110)">' + ring + '</g>' +
            '<text x="110" y="112" text-anchor="middle" font-size="38" font-weight="900" fill="#111827">' + total + '</text>' +
            '<text x="110" y="140" text-anchor="middle" font-size="17" font-weight="700" fill="#4b5563">Questions</text>';

        var legend = $("rs-legend");
        legend.innerHTML = "";
        [["Correct", t.correct, "#22c55e"], ["Wrong", t.wrong, "#ef4444"], ["Not Attempted", t.open, "#9ca3af"]].forEach(function (r) {
            var row = el("div");
            var dot = el("i");
            dot.style.background = r[2];
            row.appendChild(dot);
            row.appendChild(el("span", "", r[0]));
            row.appendChild(el("b", "", r[1] + " (" + pct(r[1], total) + ")"));
            legend.appendChild(row);
        });

        var insights = [
            { tone: "pink", icon: '<svg viewBox="0 0 24 24" fill="none" stroke="#e11d48" stroke-width="2"><circle cx="12" cy="12" r="9"/><circle cx="12" cy="12" r="5"/><circle cx="12" cy="12" r="1.5" fill="#e11d48"/></svg>',
              title: "Accuracy is " + pct(t.correct, t.attempted),
              text: t.attempted && t.correct * 2 >= t.attempted ? "Good accuracy. Keep practising with timed tests." : "Focus on concept clarity and regular practice." },
            { tone: "yellow", icon: '<svg viewBox="0 0 24 24" fill="none" stroke="#f59e0b" stroke-width="2.2" stroke-linecap="round"><path d="M6 20V12M12 20V5M18 20v-7"/></svg>',
              title: "Attempted " + t.attempted + " of " + total + " questions",
              text: "Try to attempt more questions in the next test." },
            { tone: "violet", icon: '<svg viewBox="0 0 24 24" fill="#7c3aed"><path d="M13 2L4 14h7l-1 8 9-12h-7z"/></svg>',
              title: t.open * 2 > total ? "Most questions are not attempted" : "Good attempt rate",
              text: t.open * 2 > total ? "Build speed and confidence with daily practice." : "Keep building speed with daily practice." }
        ];
        var box = $("rs-insights");
        box.innerHTML = "";
        insights.forEach(function (it) {
            var row = el("div", "rs-ins " + it.tone);
            var ico = el("span", "rs-ins-ico");
            ico.innerHTML = it.icon;
            row.appendChild(ico);
            var copy = el("div");
            copy.appendChild(el("strong", "", it.title));
            copy.appendChild(el("span", "", it.text));
            row.appendChild(copy);
            box.appendChild(row);
        });

        var bars = $("rs-bars");
        bars.innerHTML = "";
        subjects.forEach(function (s) {
            var row = el("div", "rs-bar-row");
            row.appendChild(el("span", "rs-bar-label", s.subject));
            var track = el("div", "rs-track");
            var fill = el("i", "rs-fill rs-fill-pink");
            fill.style.width = Math.min(100, s.attempted / total * 100) + "%";
            track.appendChild(fill);
            row.appendChild(track);
            row.appendChild(el("span", "rs-bar-val", pct(s.attempted, total)));
            bars.appendChild(row);
        });

        var bench = $("rs-bench");
        bench.innerHTML = "";
        [["Your Score", t.marks > 0 ? Math.min(100, t.marks / NEET_MAX * 100) : 1.5, "rs-fill-red", signed(t.marks) + " / " + NEET_MAX],
         ["NEET Qualifying (General)", Math.min(100, NEET_QUALIFYING / NEET_MAX * 100), "rs-fill-green", NEET_QUALIFYING + " / " + NEET_MAX]
        ].forEach(function (r) {
            var row = el("div", "rs-bench-row");
            row.appendChild(el("span", "rs-bench-label", r[0]));
            var track = el("div", "rs-track");
            var fill = el("i", "rs-fill " + r[2]);
            fill.style.width = r[1] + "%";
            track.appendChild(fill);
            row.appendChild(track);
            row.appendChild(el("span", "rs-bench-val", r[3]));
            bench.appendChild(row);
        });

        var weak = subjects.slice().sort(function (a, b) { return b.wrong - a.wrong; })[0];
        var steps = [
            t.wrong ? "Review all " + t.wrong + " wrong questions." : "No wrong answers to review.",
            weak && weak.wrong ? "Revise key concepts from " + weak.subject + "." : "Keep revising key concepts from every subject.",
            "Attempt a mixed practice test again."
        ];
        var next = $("rs-next");
        next.innerHTML = "";
        steps.forEach(function (text) {
            var li = el("li");
            li.innerHTML = '<svg class="rs-check" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="11" fill="#22c55e"/><path d="M7 12.5l3 3 7-7" fill="none" stroke="#fff" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/></svg>';
            li.appendChild(el("span", "", text));
            next.appendChild(li);
        });
    }

    function startReview() {
        phase = "review";
        topbar.hidden = false;
        summary.hidden = true;
        exam.hidden = false;
        submitBtn.hidden = false;
        submitLabel.textContent = "Back to Summary";
        current = 0;
        renderQuestion();
        window.scrollTo(0, 0);
    }

    function topButton() {
        if (phase === "test") submit();
        else if (phase === "review") showSummary();
    }

    prev.addEventListener("click", function () { if (current > 0) goTo(current - 1); });
    next.addEventListener("click", function () { if (current < questions.length - 1) goTo(current + 1); });
    clear.addEventListener("click", function () { delete answers[current]; renderQuestion(); });
    mark.addEventListener("click", function () { marked[current] = !marked[current]; renderQuestion(); });
    submitBtn.addEventListener("click", topButton);
    reviewBtn.addEventListener("click", startReview);
    pauseBtn.addEventListener("click", function () {
        paused = !paused;
        pauseLabel.textContent = paused ? "Resume Test" : "Pause Test";
    });

    function signed(n) { return (n > 0 ? "+" : n < 0 ? "−" : "") + Math.abs(n); }
    function pct(n, d) { return d ? (Math.round(n / d * 1000) / 10).toFixed(1) + "%" : "0.0%"; }
    function pill(m) { return el("span", "rs-pill " + (m < 0 ? "rs-neg" : m > 0 ? "rs-pos" : "rs-zero"), signed(m)); }

    // Retry Test: the same paper again, from the start.
    function retry() {
        answers = {}; marked = {}; expanded = {};
        current = 0; phase = "test"; paused = false; timeLeft = totalSeconds;
        topbar.hidden = false;
        pauseLabel.textContent = "Pause Test";
        submitLabel.textContent = "Submit Test";
        summary.hidden = true;
        exam.hidden = false;
        submitBtn.hidden = false;
        pauseBtn.hidden = false;
        timerEl.textContent = clock(timeLeft);
        if (timer) clearInterval(timer);
        timer = setInterval(tick, 1000);
        renderQuestion();
    }

    $("rs-retry").addEventListener("click", retry);
    $("rs-solutions").addEventListener("click", startReview);
    $("rs-pdf").addEventListener("click", function () { window.print(); });

    function tick() {
        if (paused || phase !== "test") return;
        timeLeft--;
        timerEl.textContent = clock(Math.max(timeLeft, 0));
        if (timeLeft <= 0) submit();
    }

    if (questions.length === 0) {
        qtext.textContent = "No questions are available for this test.";
        exam.hidden = false;
    } else {
        exam.hidden = false;
        renderQuestion();
        timerEl.textContent = clock(timeLeft);
        timer = setInterval(tick, 1000);
    }
})();
